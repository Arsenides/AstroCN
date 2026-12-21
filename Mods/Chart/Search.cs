using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Astrolabe.Chart;

public enum ItemPool { Owned, Wearable }

/// <summary>What a search slot changes: an equipment slot, a prayer slot, a toolbelt slot, or the spell.</summary>
public enum SlotKind { Gear, Prayer, Belt, Spell, Food }

/// <summary>
/// One thing a slot can hold: an item (with a stance, for weapons), a prayer, a spell, or nothing. An item you
/// don't own but can make by upgrading one you do carries the upgrade's id and cost.
/// </summary>
public sealed record SlotOption(string ItemId, string Name, string Stance, bool Owned)
{
    public string UpgradeId { get; init; } = "";
    public string UpgradeFrom { get; init; } = "";
    public string Cost { get; init; } = "";
    public bool CanAfford { get; init; }
}

/// <summary>A slot and what may go in it, read from the running game.</summary>
public sealed class SlotChoices
{
    public string SlotId { get; init; } = "";
    public string SlotName { get; init; } = "";
    public SlotKind Kind { get; init; }
    public bool IsWeapon { get; init; }
    public List<SlotOption> Options { get; init; } = new();
}

public sealed class SearchRequest
{
    public Target Target { get; init; } = null!;
    public Setup Base { get; init; } = new();
    public Metric Goal { get; init; } = Metric.StyleXp;
    /// <summary>Deaths an hour allowed; 0 = only setups that never died.</summary>
    public double MaxDeaths { get; init; }
    public List<SlotChoices> Slots { get; init; } = new();
    public string GoalName { get; init; } = "";
}

/// <summary>An item worth getting: wearing it instead of the best you own gains this much of the goal an hour.</summary>
public sealed record Upgrade(string SlotName, string ItemId, string Name, double Gain, double GainLow)
{
    /// <summary>Made by upgrading an item you own: the upgrade's id, the item it starts from, and what it costs.</summary>
    public string UpgradeId { get; init; } = "";
    public string UpgradeFrom { get; init; } = "";
    public string Cost { get; init; } = "";
    public bool CanAfford { get; init; }
}

/// <summary>Where a search is, for the progress bar.</summary>
public sealed record SearchProgress(int Pass, int Slot, int Slots, string SlotName, string Stage, int Round, int Rounds, int Field, string Leader, double LeaderValue)
{
    public const int Passes = 3;
    /// <summary>Rough share of the whole search done, 0 to 1 (a pass that changes nothing ends the search early).</summary>
    public double Fraction => Slots <= 0 ? 0 : Math.Clamp((Pass + (Slot + (Rounds <= 0 ? 0 : (double)Round / Rounds)) / Slots) / Passes, 0, 1);
}

public sealed class SearchAnswer
{
    public Setup Best { get; set; } = new();
    public FightResult? BestResult { get; set; }
    public FightResult? Current { get; set; }
    /// <summary>The best of only what you own, when the best needs something you don't.</summary>
    public Setup? Owned { get; set; }
    public FightResult? OwnedResult { get; set; }
    /// <summary>The best setup that never died and never went under 30% hitpoints, when the best did.</summary>
    public Setup? Safer { get; set; }
    public FightResult? SaferResult { get; set; }
    public List<Upgrade> Upgrades { get; } = new();
    /// <summary>Per slot: how much the best choice adds over what was there at the start (goal per hour).</summary>
    public Dictionary<string, double> SlotGain { get; } = new();
    /// <summary>Slots where two choices could not be told apart (within luck): "Ring: A or B".</summary>
    public List<string> CloseCalls { get; } = new();
    public string Problem { get; set; } = "";
    public int Fights { get; set; }
    public int Screened { get; set; }
    public double Seconds { get; set; }
}

/// <summary>
/// The best setup for one fight, by the game's own combat. Slot by slot (the weapon first, then armour, prayers,
/// potions and the spell): every choice is first measured without fighting (the game's own hit chances, hits and
/// attack speed against this enemy), and anything another choice beats on every number is dropped. What is left
/// races on the same dice, in rounds that get longer as the field gets smaller. A slot only changes when the new
/// choice is better by more than luck. Passes repeat until one changes nothing.
/// </summary>
sealed class Search
{
    readonly Pool _pool;
    readonly SearchRequest _q;
    readonly Action<SearchProgress> _progress;
    readonly Action<Setup> _bestSoFar;
    readonly Dictionary<string, FightResult> _seen = new();
    int _fights, _screened;
    readonly Action<string>? _log;
    bool _full;

    // Where the time goes, by stage (in the order first seen): fights run, fights reused from earlier on the same
    // dice, game hours fought, worker seconds (the fights' own time, summed) and wall seconds. Logged at the end.
    sealed class StageTime { public int Fights, Reused; public double GameHours, WorkerSeconds, WallSeconds; }
    readonly Dictionary<string, StageTime> _time = new();
    readonly List<string> _timeOrder = new();

    StageTime TimeOf(string stage)
    {
        if (!_time.TryGetValue(stage, out StageTime? t)) { _time[stage] = t = new StageTime(); _timeOrder.Add(stage); }
        return t;
    }

    // Rounds of a race: how long each choice fights, and how many go on to the next round.
    static readonly (double Hours, int Keep)[] s_rounds = { (0.05, 8), (0.25, 3), (1.5, 3) };
    const int MaxPasses = SearchProgress.Passes;
    /// <summary>Fields bigger than this are screened by the game's numbers before any fighting.</summary>
    const int ScreenAbove = 6;
    const int KeepAfterScreen = 14;
    /// <summary>How many of a slot's earlier front-runners race again in later passes.</summary>
    const int LaterField = 4;

    public Search(Pool pool, SearchRequest q, Action<SearchProgress> progress, Action<Setup> bestSoFar, Action<string>? log = null)
    {
        _log = log;
        _pool = pool;
        _q = q;
        _progress = progress;
        _bestSoFar = bestSoFar;
    }

    double Score(FightResult r)
    {
        if (r.Failed || r.SetupIncomplete || r.Hours <= 0) return double.NegativeInfinity;
        double goal = r.RateOf(_q.Goal).Value;
        double deaths = r.RateOf(Metric.Deaths).Value;
        if (deaths > _q.MaxDeaths + 1e-9) return -1e9 + goal - deaths * 1e6;
        return goal;
    }

    public SearchAnswer Run() => Run(true);

    SearchAnswer Run(bool full)
    {
        var started = DateTime.UtcNow;
        _full = full;
        var answer = new SearchAnswer();
        var race = new Dictionary<string, List<(SlotOption Option, Setup Setup, FightResult Result)>>();
        try
        {
            Setup best = _q.Base.Copy();
            best.Name = "Best";
            if (full)
            {
                _progress(new SearchProgress(0, 0, _q.Slots.Count, "your setup now", "fighting", 0, 1, 1, "", 0));
                answer.Current = Fight(new[] { _q.Base }, s_rounds[^1].Hours, "current", "your setup now")?.FirstOrDefault();
                if (answer.Current == null) { answer.Problem = "Cancelled"; return answer; }
            }
            FightResult? bestResult = answer.Current;
            // Each slot's last race and what the best was when it was decided. A slot whose race already had the best
            // as it is now can't change anything by racing again, so later passes skip it; the search ends once every
            // slot has raced the best as it is.
            var racedWith = new Dictionary<string, string>();
            var closeBySlot = new Dictionary<string, string>();

            for (int pass = 0; pass < MaxPasses; pass++)
            {
                bool changed = false;
                for (int si = 0; si < _q.Slots.Count; si++)
                {
                    SlotChoices slot = _q.Slots[si];
                    if (racedWith.TryGetValue(slot.SlotId, out string? racedKey) && racedKey == best.Key) continue;
                    var field = new List<(SlotOption Option, Setup Setup)>();
                    // After the first pass only the slot's earlier front-runners can win: race those again, not everything.
                    IEnumerable<SlotOption> options = pass > 0 && race.TryGetValue(slot.SlotId, out var before)
                        ? before.Take(LaterField).Concat(before.Where(x => x.Option.Owned).Take(1)).Select(x => x.Option)
                        : slot.Options;
                    foreach (SlotOption o in options)
                    {
                        Setup s = With(best, slot, o);
                        if (field.All(f => f.Setup.Key != s.Key)) field.Add((o, s));
                    }
                    // The current choice always races, so a switch is always against what is there now.
                    if (field.All(f => f.Setup.Key != best.Key)) field.Add((Current(best, slot), best));
                    if (field.Count <= 1) continue;
                    if (field.Count > ScreenAbove)
                    {
                        _progress(new SearchProgress(pass, si, _q.Slots.Count, slot.SlotName, "measuring", 0, s_rounds.Length, field.Count, Name(bestResult, best), Value(bestResult)));
                        var screened = Screen(field, best.Key);
                        if (screened == null) { answer.Problem = "Cancelled"; return answer; }
                        field = screened;
                    }
                    // One set of dice per pass, not per slot: the best is fought once a round and reused by every slot's
                    // race in the pass (each race still compares its choices on the same dice).
                    var ranked = Race(field, $"{(full ? "" : "own")}{pass}", pass, si, slot.SlotName);
                    if (ranked == null) { answer.Problem = "Cancelled"; return answer; }
                    race[slot.SlotId] = ranked;
                    var leader = ranked[0];
                    var holder = ranked.FirstOrDefault(x => x.Setup.Key == best.Key);
                    bool better = holder.Result == null || Score(holder.Result) == double.NegativeInfinity
                        || (Score(leader.Result) > Score(holder.Result) && Clear(holder.Result, leader.Result));
                    if (leader.Setup.Key != best.Key && better)
                    {
                        best = leader.Setup;
                        bestResult = leader.Result;
                        changed = true;
                        _bestSoFar(best.Copy());
                    }
                    else if (holder.Result != null) bestResult = holder.Result;
                    racedWith[slot.SlotId] = best.Key;
                    if (!full) continue;
                    var winner = ranked.First(x => x.Setup.Key == best.Key);
                    var close = ranked.Where(y => y.Setup.Key != best.Key && y.Result.Hours >= winner.Result.Hours && Score(y.Result) > double.NegativeInfinity && !Clear(y.Result, winner.Result))
                        .Select(y => y.Option.ItemId.Length == 0 ? "nothing" : y.Option.Name).Distinct().ToList();
                    if (close.Count > 0)
                        closeBySlot[slot.SlotId] = $"{slot.SlotName}: {winner.Option.Name}, or as good: {string.Join(", ", close.Take(4))}{(close.Count > 4 ? $" and {close.Count - 4} more" : "")}";
                    else closeBySlot.Remove(slot.SlotId);
                }
                if (!changed) break;
            }
            // Each slot's close call from its last race, in slot order.
            void ListCloseCalls()
            {
                foreach (SlotChoices slotChoice in _q.Slots)
                    if (closeBySlot.TryGetValue(slotChoice.SlotId, out string? callText)) answer.CloseCalls.Add(callText);
            }

            answer.Best = best;
            answer.BestResult = bestResult ?? Fight(new[] { best }, s_rounds[^1].Hours, "final", "final")?.FirstOrDefault();
            if (!full) { ListCloseCalls(); return answer; }

            // What each changed slot adds: the best, and the best with that slot put back as it was, on the same dice.
            var changedSlots = _q.Slots.Where(sl => SlotValue(best, sl) != SlotValue(_q.Base, sl) || (sl.IsWeapon && best.Stance != _q.Base.Stance)).ToList();
            if (changedSlots.Count > 0)
            {
                _progress(new SearchProgress(MaxPasses - 1, _q.Slots.Count - 1, _q.Slots.Count, "what each change adds", "fighting", 0, 1, changedSlots.Count + 1, "", 0));
                var gains = GainFights(best, changedSlots, "gain", "what each change adds");
                if (gains == null) { answer.Problem = "Cancelled"; return answer; }

                // A change has to be clearly better than what you had. Once a slot switched, the old item had to win
                // clearly to come back, so a switch made on a lucky race could stay even when the gain fight says the
                // old one does better. Those go back (unless the change is what keeps you alive), and the best is
                // fought again as it ends up.
                var putBack = new List<SlotChoices>();
                for (int i = 0; i < changedSlots.Count; i++)
                {
                    FightResult withChange = gains[0], without = gains[i + 1];
                    if (withChange.Failed || without.Failed) continue;
                    bool keepsAlive = Score(without) < -1e8 && Score(withChange) > -1e8;
                    Difference d = Difference.Of(without, withChange, _q.Goal);
                    if (!keepsAlive && !(d.Clear && d.Value > 0)) putBack.Add(changedSlots[i]);
                }
                if (putBack.Count > 0)
                {
                    foreach (SlotChoices sl in putBack)
                    {
                        SlotOption chosen = Current(best, sl);
                        SlotOption back = Current(_q.Base, sl);
                        best = With(best, sl, back);
                        string chosenName = chosen.ItemId.Length == 0 ? "nothing" : chosen.Name;
                        closeBySlot[sl.SlotId] = $"{sl.SlotName}: {back.Name}, or as good: {chosenName} (not clearly better, so kept as it was)";
                    }
                    _bestSoFar(best.Copy());
                    changedSlots = changedSlots.Except(putBack).ToList();
                    _progress(new SearchProgress(MaxPasses - 1, _q.Slots.Count - 1, _q.Slots.Count, "putting back what didn't clearly help", "fighting", 0, 1, changedSlots.Count + 1, "", 0));
                    gains = GainFights(best, changedSlots, "kept", "putting back what didn't clearly help");
                    if (gains == null) { answer.Problem = "Cancelled"; return answer; }
                    answer.Best = best;
                    // Everything went back: the best is what you have, and its numbers are yours (the same fight on
                    // other dice would only show luck as a gain or a loss).
                    answer.BestResult = changedSlots.Count == 0 && answer.Current != null ? answer.Current : gains[0];
                }
                for (int i = 0; i < changedSlots.Count; i++)
                    if (!gains[i + 1].Failed && !gains[0].Failed)
                        answer.SlotGain[changedSlots[i].SlotId] = gains[0].RateOf(_q.Goal).Value - gains[i + 1].RateOf(_q.Goal).Value;
            }
            ListCloseCalls();

            // Upgrades: each slot's last race had the rest at their best (a slot is raced again until it has), so it says what
            // an item you don't own would add over the best one you do.
            foreach (SlotChoices slot in _q.Slots.Where(x => x.Kind == SlotKind.Gear || x.Kind == SlotKind.Belt))
            {
                if (!race.TryGetValue(slot.SlotId, out var ranked)) continue;
                var ownedBest = ranked.Where(x => x.Option.Owned && Score(x.Result) > double.NegativeInfinity).OrderByDescending(x => Score(x.Result)).FirstOrDefault();
                if (ownedBest.Result == null) continue;
                foreach (var x in ranked.Where(y => !y.Option.Owned && y.Option.ItemId.Length > 0 && y.Result.Hours >= ownedBest.Result.Hours))
                {
                    Difference d = Difference.Of(ownedBest.Result, x.Result, _q.Goal);
                    if (d.Value > 0 && d.Low > 0 && Score(x.Result) > -1e8 && answer.Upgrades.All(u => u.ItemId != x.Option.ItemId))
                        answer.Upgrades.Add(new Upgrade(slot.SlotName, x.Option.ItemId, x.Option.Name, d.Value, d.Low)
                        { UpgradeId = x.Option.UpgradeId, UpgradeFrom = x.Option.UpgradeFrom, Cost = x.Option.Cost, CanAfford = x.Option.CanAfford });
                }
            }
            answer.Upgrades.Sort((a, b) => b.Gain.CompareTo(a.Gain));

            // The best of what you own, when the best needs more.
            bool needsMore = _q.Slots.Any(sl => SlotValue(best, sl) is { Length: > 0 } id && sl.Options.Any(o => o.ItemId == id && !o.Owned));
            if (needsMore)
            {
                var ownedOnly = new SearchRequest
                {
                    Target = _q.Target, Base = best.Copy(), Goal = _q.Goal, MaxDeaths = _q.MaxDeaths, GoalName = _q.GoalName,
                    Slots = _q.Slots.Select(sl => new SlotChoices { SlotId = sl.SlotId, SlotName = "Owned: " + sl.SlotName, Kind = sl.Kind, IsWeapon = sl.IsWeapon, Options = sl.Options.Where(o => o.Owned || o.ItemId.Length == 0).ToList() }).ToList(),
                };
                // Start from the best with what you don't own swapped back to what you had.
                foreach (SlotChoices sl in _q.Slots)
                    if (SlotValue(best, sl) is { Length: > 0 } id && sl.Options.Any(o => o.ItemId == id && !o.Owned))
                    {
                        // The search's starting setup names every slot (the service fills it in), so this is what was there.
                        SlotOption back = Current(_q.Base, sl);
                        Setup reset = With(ownedOnly.Base, sl, back);
                        ownedOnly.Base.Gear = reset.Gear; ownedOnly.Base.Prayers = reset.Prayers; ownedOnly.Base.Belt = reset.Belt; ownedOnly.Base.Spell = reset.Spell; ownedOnly.Base.Stance = reset.Stance;
                    }
                var subSearch = new Search(_pool, ownedOnly, _progress, _ => { });
                SearchAnswer sub = subSearch.Run(false);
                foreach (string stage in subSearch._timeOrder)
                {
                    StageTime src = subSearch._time[stage], dst = TimeOf(stage);
                    dst.Fights += src.Fights; dst.Reused += src.Reused; dst.GameHours += src.GameHours;
                    dst.WorkerSeconds += src.WorkerSeconds; dst.WallSeconds += src.WallSeconds;
                }
                if (sub.Problem.Length == 0) { answer.Owned = sub.Best; answer.Owned.Name = "Best you own"; answer.OwnedResult = sub.BestResult; }
                else if (sub.Problem == "Cancelled") { answer.Problem = "Cancelled"; return answer; }
                _fights += sub.Fights;
                _screened += sub.Screened;
            }

            // Safer: when the best died or got low, the best of the final races that did neither.
            if (answer.BestResult != null && (answer.BestResult.Total.Deaths > 0 || answer.BestResult.LowestHp < 0.3))
            {
                var safe = race.Values.SelectMany(r => r)
                    .Where(x => x.Result.Hours >= s_rounds[^1].Hours * 0.99 && x.Result.Total.Deaths == 0 && x.Result.LowestHp >= 0.3 && !x.Result.SetupIncomplete && !x.Result.Failed)
                    .OrderByDescending(x => x.Result.RateOf(_q.Goal).Value).FirstOrDefault();
                if (safe.Result != null) { answer.Safer = safe.Setup.Copy(); answer.Safer.Name = "Safer"; answer.SaferResult = safe.Result; }
            }
        }
        catch (Exception e) { answer.Problem = e.Message; }
        finally
        {
            answer.Fights = _fights;
            answer.Screened = _screened;
            answer.Seconds = (DateTime.UtcNow - started).TotalSeconds;
            if (full) LogTimes(answer);
        }
        return answer;
    }

    /// <summary>One log line per stage: where a search's time went (for making the search faster).</summary>
    void LogTimes(SearchAnswer answer)
    {
        if (_log == null) return;
        try
        {
            double wall = _time.Values.Sum(x => x.WallSeconds);
            var lines = new List<string>
            {
                $"Search timing: {_q.Target.Name}, goal {_q.GoalName}, {answer.Seconds:0} s in all ({wall:0} s fighting), {_pool.Workers} workers, " +
                $"{answer.Fights} fights, {answer.Screened} choices measured, {_q.Slots.Count} slots, {_q.Slots.Sum(s => s.Options.Count)} choices." +
                (answer.Problem.Length > 0 ? $" Ended: {answer.Problem}." : ""),
            };
            foreach (string stage in _timeOrder)
            {
                StageTime t = _time[stage];
                lines.Add($"  {stage}: {t.WallSeconds:0.0} s ({(wall > 0 ? t.WallSeconds / wall : 0):P0}), {t.Fights} fights" +
                    (t.Reused > 0 ? $" (+{t.Reused} reused)" : "") + $", {t.GameHours:0.##} game h, {t.WorkerSeconds:0} worker s" +
                    (t.GameHours > 0 ? $", {t.WorkerSeconds / t.GameHours:0.0} s per game h" : ""));
            }
            _log(string.Join(Environment.NewLine, lines));
        }
        catch { }
    }

    static string Name(FightResult? r, Setup s) => r == null ? "" : s.Name;
    double Value(FightResult? r) => r == null ? 0 : r.RateOf(_q.Goal).Value;

    bool Clear(FightResult a, FightResult b) => Difference.Of(a, b, _q.Goal).Clear || Score(a) < -1e8 != Score(b) < -1e8;

    /// <summary>What a setup has in a slot ("" for nothing or as it is).</summary>
    static string SlotValue(Setup s, SlotChoices slot) => slot.Kind switch
    {
        SlotKind.Gear => s.Gear.TryGetValue(slot.SlotId, out string? g) ? g : "",
        SlotKind.Prayer => s.Prayers.TryGetValue(slot.SlotId, out string? p) ? p : "",
        SlotKind.Belt => s.Belt.TryGetValue(slot.SlotId, out string? b) ? b : "",
        SlotKind.Spell => s.Spell,
        SlotKind.Food => s.Food,
        _ => "",
    };

    static SlotOption Current(Setup s, SlotChoices slot)
    {
        string id = SlotValue(s, slot);
        SlotOption? o = slot.Options.FirstOrDefault(x => x.ItemId == id && (!slot.IsWeapon || x.Stance == s.Stance));
        // Not among the slot's choices: its id without the namespace, rather than "MelvorBase:ThornedBuckle".
        return o ?? new SlotOption(id, id.Length == 0 ? "as it is" : id[(id.LastIndexOf(':') + 1)..], s.Stance, true);
    }

    static Setup With(Setup s, SlotChoices slot, SlotOption o)
    {
        Setup c = s.Copy();
        switch (slot.Kind)
        {
            case SlotKind.Gear:
                c.Gear[slot.SlotId] = o.ItemId;
                if (slot.IsWeapon) c.Stance = o.Stance;
                break;
            case SlotKind.Prayer: c.Prayers[slot.SlotId] = o.ItemId; break;
            case SlotKind.Belt: c.Belt[slot.SlotId] = o.ItemId; break;
            case SlotKind.Spell: c.Spell = o.ItemId; break;
            case SlotKind.Food: c.Food = o.ItemId; break;
        }
        return c;
    }

    /// <summary>
    /// Measures every choice with the game's own numbers (no fighting) and drops the ones another choice beats on
    /// all of them: damage a second, the enemy's chance to hit you, hitpoints, armour and lifesteal. A choice that
    /// changes none of those numbers (a passive effect they don't show) is kept for the race. Returns null when
    /// cancelled.
    /// </summary>
    List<(SlotOption Option, Setup Setup)>? Screen(List<(SlotOption Option, Setup Setup)> field, string keep)
    {
        int parts = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);
        var chunks = field.Select((f, i) => (f, i)).GroupBy(x => x.i % parts).Select(g => g.Select(x => x.f.Setup).ToList()).ToList();
        var jobs = chunks.Select(c => new Job { Setup = c[0], Target = _q.Target, Probe = c }).ToList();
        var watch = Stopwatch.StartNew();
        var got = _pool.RunAndWait(jobs);
        if (got == null) return null;
        StageTime st = TimeOf((_full ? "" : "best you own, ") + "measuring (no fights)");
        st.WallSeconds += watch.Elapsed.TotalSeconds;
        st.WorkerSeconds += got.Sum(fr => fr.RealSeconds);
        var stats = new Dictionary<string, StatLine>();
        foreach (FightResult r in got) foreach (StatLine l in r.Stats) stats[l.SetupKey] = l;
        _screened += field.Count;

        static double[] Vec(StatLine l) => new[] { l.Dps, -l.Taken, l.MaxHp, l.Armour, l.Lifesteal, l.Evasion };
        var measured = field.Where(f => stats.TryGetValue(f.Setup.Key, out StatLine? l) && l.Ok).ToList();
        if (measured.Count == 0) return field;   // the numbers could not be read: race everything
        var vecs = measured.ToDictionary(f => f.Setup.Key, f => Vec(stats[f.Setup.Key]));
        double[]? empty = field.FirstOrDefault(f => f.Option.ItemId.Length == 0) is { Setup: not null } e && vecs.TryGetValue(e.Setup.Key, out var ev) ? ev : null;

        bool Dominates(double[] a, double[] b)
        {
            bool strictly = false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] < b[i] - 1e-9) return false;
                if (a[i] > b[i] + 1e-9) strictly = true;
            }
            return strictly;
        }
        var kept = new List<(SlotOption Option, Setup Setup)>();
        foreach (var f in measured)
        {
            double[] v = vecs[f.Setup.Key];
            bool hidden = empty != null && f.Option.ItemId.Length > 0 && v.SequenceEqual(empty);
            if (f.Setup.Key == keep || hidden || !measured.Any(o => o.Setup.Key != f.Setup.Key && Dominates(vecs[o.Setup.Key], v)))
                kept.Add(f);
        }
        if (kept.Count > KeepAfterScreen)
        {
            // Still many: the most damage, plus the safest few, plus whatever is there now.
            var byDps = kept.OrderByDescending(f => vecs[f.Setup.Key][0]).Take(KeepAfterScreen - 4);
            var bySafety = kept.OrderByDescending(f => vecs[f.Setup.Key][1]).Take(4);
            kept = byDps.Concat(bySafety).Concat(kept.Where(f => f.Setup.Key == keep)).DistinctBy(f => f.Setup.Key).ToList();
        }
        if (kept.All(f => f.Setup.Key != keep) && field.FirstOrDefault(f => f.Setup.Key == keep) is { Setup: not null } cur) kept.Add(cur);
        return kept;
    }

    /// <summary>
    /// Races a field of setups: every round fights all that are left on the same dice, ranks them, and keeps the
    /// best few for a longer round. Returns the field ranked by the last round each reached (best first), or null
    /// when cancelled.
    /// </summary>
    List<(SlotOption Option, Setup Setup, FightResult Result)>? Race(List<(SlotOption Option, Setup Setup)> field, string salt, int pass, int si, string slotName)
    {
        var left = field.ToList();
        var last = new Dictionary<string, FightResult>();
        for (int round = 0; round < s_rounds.Length; round++)
        {
            var (hours, keep) = s_rounds[round];
            FightResult? lead = last.Count > 0 ? last.Values.OrderByDescending(Score).First() : null;
            string leadName = lead == null ? "" : field.FirstOrDefault(f => f.Setup.Key == lead.SetupKey).Option?.Name ?? "";
            _progress(new SearchProgress(pass, si, _q.Slots.Count, slotName, "racing", round, s_rounds.Length, left.Count, leadName, lead == null ? 0 : lead.RateOf(_q.Goal).Value));
            var results = Fight(left.Select(x => x.Setup).ToList(), hours, $"{salt}/r{round}",
                $"{(_full ? "" : "best you own, ")}pass {pass + 1} round {round + 1} ({hours:0.##} h each)");
            if (results == null) return null;
            for (int i = 0; i < left.Count; i++) last[left[i].Setup.Key] = results[i];
            if (round == s_rounds.Length - 1) break;
            var order = left.Select((x, i) => (x, r: results[i])).OrderByDescending(p => Score(p.r)).ToList();
            // Keep the leaders, plus at most two more the leader can't be told apart from yet.
            var top = order[0].r;
            left = order.Where((p, i) => i < keep || (Score(p.r) > double.NegativeInfinity && !Clear(p.r, top))).Select(p => p.x).Take(keep + 2).ToList();
            if (left.Count <= 1) break;
        }
        return field.Where(x => last.ContainsKey(x.Setup.Key))
            .Select(x => (x.Option, x.Setup, Result: last[x.Setup.Key]))
            .OrderByDescending(x => x.Result.Hours)
            .ThenByDescending(x => Score(x.Result))
            .ToList();
    }

    /// <summary>The best, then the best with each of these slots put back as it was at the start, on one set of dice.</summary>
    List<FightResult>? GainFights(Setup best, List<SlotChoices> slots, string salt, string stage)
    {
        var setups = new List<Setup> { best };
        setups.AddRange(slots.Select(sl => With(best, sl, Current(_q.Base, sl))));
        return Fight(setups, s_rounds[^1].Hours, salt, stage);
    }

    /// <summary>Fights setups against the target for <paramref name="hours"/>, all on one set of dice.</summary>
    List<FightResult>? Fight(IReadOnlyList<Setup> setups, double hours, string salt, string stage)
    {
        ulong seed = Pool.SeedFor(_q.Target.Key, salt);
        var jobs = new List<Job>();
        var map = new int[setups.Count];
        var results = new FightResult?[setups.Count];
        var asTask = new FightOptions { Hours = hours, AsTask = _q.Target.Task };
        for (int i = 0; i < setups.Count; i++)
        {
            string key = setups[i].Key + "@" + hours + "#" + salt;
            if (_seen.TryGetValue(key, out FightResult? had)) { results[i] = had; map[i] = -1; continue; }
            map[i] = jobs.Count;
            jobs.Add(new Job { Setup = setups[i], Target = _q.Target, Options = asTask, Seed = seed });
        }
        var watch = Stopwatch.StartNew();
        List<FightResult>? got = _pool.RunAndWait(jobs);
        if (got == null) return null;
        StageTime time = TimeOf(stage);
        time.WallSeconds += watch.Elapsed.TotalSeconds;
        time.Fights += jobs.Count;
        time.Reused += setups.Count - jobs.Count;
        time.GameHours += jobs.Count * hours;
        time.WorkerSeconds += got.Sum(fr => fr.RealSeconds);
        _fights += jobs.Count;
        for (int i = 0; i < setups.Count; i++)
            if (map[i] >= 0)
            {
                results[i] = got[map[i]];
                _seen[setups[i].Key + "@" + hours + "#" + salt] = got[map[i]];
            }
        return results.Select(r => r!).ToList();
    }
}
