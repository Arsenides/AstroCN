using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.Equipment;
using GamesByMalcs.Melvor2.Components.Equipment.Triggers;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Components.Statistics;
using GamesByMalcs.Melvor2.Data;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Combat;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Entities.Hunting;
using GamesByMalcs.Melvor2.Entities.Hunting.Goals;
using GamesByMalcs.Melvor2.Entities.Hunting.Statistics;
using Astrolabe.UI;

namespace Astrolabe.Course;

/// <summary>
/// Mastery Guild steps: "do Fishing's guild tasks until Skilled Angler". Each skill's guild has tasks in tiers (Novice 1
/// point, Easy 2, Adept 3 and up), some unlocked by the one before; a rank needs a share of all the skill's points.
/// The step works on the open task that gives points quickest (a tier's points over the hours left at your speed),
/// switching as tasks finish, and stops at the rank. Tasks it can't work on by running an action are listed for the
/// player.
/// </summary>
static class Mastery
{
    /// <summary>Target of the pseudo action "work on this skill's Mastery Guild tasks".</summary>
    public const string Target = "*mastery";

    static readonly FieldInfo? s_ranks = typeof(MasteryGuildComponent).GetField("_orderedRanks", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>The skill's guild, or null when it has none.</summary>
    public static MasteryGuildComponent? Guild(Game game, string entityId) =>
        game.Entities.GetAllObjects().FirstOrDefault(e => e.Id == entityId)?.Components.Values.OfType<MasteryGuildComponent>().FirstOrDefault();

    /// <summary>The guild's ranks, lowest first.</summary>
    public static List<MasteryGuildRank> Ranks(MasteryGuildComponent guild) =>
        s_ranks?.GetValue(guild) is IEnumerable<MasteryGuildRank> r ? r.ToList() : new();

    /// <summary>Whether the guild has reached the rank (by id).</summary>
    public static bool Reached(Game game, string entityId, string rankId) =>
        Guild(game, entityId) is { } g && Ranks(g).FirstOrDefault(r => r.Id == rankId) is { } rank && g.CurrentPoints >= g.GetPointsForRank(rank);

    /// <summary>"340 / 681 points (Journeyman Angler); on: Fish Gusty Cliffside 51 / 100", or "".</summary>
    public static string Progress(Game game, string entityId, string rankId, ActionRef? on = null)
    {
        if (Guild(game, entityId) is not { } g || Ranks(g).FirstOrDefault(r => r.Id == rankId) is not { } rank) return "";
        string text = $"{g.CurrentPoints:N0} / {g.GetPointsForRank(rank):N0} points ({g.CurrentRank.DisplayName})";
        return On(game, entityId, on) is { } task ? $"{text}; on: {Describe(task.Task)}" : text;
    }

    /// <summary>
    /// One open task and what Course would do for it. Hours: what's left at the action's speed (NaN where that isn't
    /// known). A rare drop's hours are the average wait. Gather: hours of gathering its ingredients on top, for a step
    /// that gathers them (<see cref="Plan"/> fills it in).
    /// </summary>
    public sealed record Pick(ActiveMasteryGuildTask Task, ActionRef? Action, int Points, double Hours, Item? Wear = null, string Need = "", double Gather = 0)
    {
        /// <summary>Points an hour; tasks with no known time rank after every timed one.</summary>
        public double Rate => double.IsNaN(Hours) ? -1 : Hours + Gather <= 0 ? double.MaxValue : Points / (Hours + Gather);

        /// <summary>The bank feeds nothing that works on it: only a step that gathers its ingredients can.</summary>
        public bool Unfed { get; init; }
    }

    // Open is asked for by the summary, the State column, the time estimate and the running step: work it out once a
    // couple of seconds per skill (it walks every task and the actions that could do it).
    static readonly Dictionary<string, (long At, List<Pick> Picks)> s_open = new();
    static readonly Dictionary<string, (long At, double? Hours, double Short, double Gather)> s_hoursTo = new();
    const long CacheMs = 2000;

    /// <summary>Drops the tasks, rates and rankings of the character open before.</summary>
    public static void Forget()
    {
        s_open.Clear();
        s_hoursTo.Clear();
        s_users.Clear();
        s_best.Clear();
        s_gold.Clear();
    }

    /// <summary>Course's options for Mastery steps (set by the queue): pick the priority fish and bait for the task.</summary>
    public static bool Tune = true;

    /// <summary>
    /// The guild's open tasks: not done, and not waiting on the task before them. Action is null where Course has no
    /// action that works on it (equipping an item, a ranching condition, a pet, unlocking astrology nodes).
    /// </summary>
    public static List<Pick> Open(Game game, string entityId)
    {
        long now = Environment.TickCount64;
        // A task finishing changes what's open: don't wait for the cache.
        if (s_open.TryGetValue(entityId, out var hit) && now - hit.At < CacheMs && !hit.Picks.Any(p => p.Task.IsComplete)) return hit.Picks;
        var list = new List<Pick>();
        if (Guild(game, entityId) is { } guild)
        {
            var skills = Catalog.Skills(game);
            foreach (ActiveMasteryGuildTask t in guild.ActiveTasks.Values)
            {
                if (t.IsComplete) continue;
                if (t.Task.LinkedTask is { } before && guild.ActiveTasks.TryGetValue(before, out var b) && !b.IsComplete) continue;
                list.Add(Estimate(game, skills, entityId, t));
            }
        }
        s_open[entityId] = (now, list);
        return list;
    }

    /// <summary>
    /// For a step: the tasks to work on, quickest points first (points over the hours left, gathering its ingredients included; tasks with no known time
    /// after, lowest tier first). One per action, and only actions open now that fit the step's funding.
    /// </summary>
    public static List<Pick> Plan(Game game, string entityId, Funding funding)
    {
        // What the skill can run now at this funding (Fastest XP's own filter: unlocked, and the bank feeds it).
        var allowed = new HashSet<string>(Starter.BestFor(game, entityId, funding).Select(Key));
        bool any = allowed.Count == 0;
        var gathering = Starter.Gathering(game, funding);
        return Open(game, entityId)
            .Where(p => p.Action != null && (!p.Unfed || Gathers(funding)) && (any ? !Catalog.IsLocked(Catalog.DataOf(game, p.Action) ?? p.Action) : allowed.Contains(Key(p.Action))))
            .Select(p => p with { Gather = gathering(p.Action!, p.Hours) })
            .OrderByDescending(p => p.Rate)
            .ThenBy(p => p.Points)
            .GroupBy(p => Key(p.Action!)).Select(g => g.First())
            .ToList();
    }

    static bool Gathers(Funding funding) => funding is Funding.Self or Funding.BankThenSelf;

    /// <summary>Open tasks a step with this funding leaves because the bank has no ingredients for them.</summary>
    public static int UnfedCount(Game game, string entityId, Funding funding) =>
        Gathers(funding) ? 0 : Open(game, entityId).Count(p => p.Action != null && p.Unfed);

    /// <summary>The actions for a step, in <see cref="Plan"/>'s order.</summary>
    public static List<ActionRef> For(Game game, string entityId, Funding funding) =>
        Plan(game, entityId, funding).Select(p => p.Action!).ToList();

    /// <summary>Open tasks Course can't work on: the player's to do.</summary>
    public static List<Pick> Yours(Game game, string entityId) =>
        Open(game, entityId).Where(p => p.Action == null && !(p.Wear != null && CanWear(game, p.Wear))).OrderBy(p => p.Points).ToList();

    /// <summary>A task in the player's list: its words, and what it's waiting on when Course knows ("needs Seed Bait in the bank").</summary>
    public static string YoursText(Pick p) => p.Need.Length > 0 ? $"{Describe(p.Task)} ({p.Need})" : Describe(p.Task);

    /// <summary>The task counts only catches made using bait (Hunting).</summary>
    public static bool NeedsBait(Pick? p) => p?.Task.Task.Goal is TrapAnimalGoal { UsingBait: true };

    /// <summary>Open "equip this item" tasks Course can do now: the item is in the bank (or worn) and you can wear it.</summary>
    public static List<Pick> Wearable(Game game, string entityId) =>
        Open(game, entityId).Where(p => p.Wear != null && CanWear(game, p.Wear)).ToList();

    /// <summary>The open task a step's current action works on.</summary>
    public static Pick? On(Game game, string entityId, ActionRef? action) =>
        action == null ? null : Open(game, entityId).Where(p => p.Action != null && Key(p.Action) == Key(action))
            .OrderByDescending(p => p.Rate).FirstOrDefault();

    /// <summary>The task a step is on with this action: <paramref name="was"/> while it is open, else the quickest one.</summary>
    public static Pick? Current(Game game, string entityId, ActionRef action, Pick? was) =>
        (was == null ? null : Open(game, entityId).FirstOrDefault(p => p.Task == was.Task && p.Action != null && Key(p.Action) == Key(action)))
        ?? On(game, entityId, action);

    /// <summary>A task's time in words, gathering said on its own; "" when it isn't known.</summary>
    public static string TimeText(Pick p) => double.IsNaN(p.Hours) ? ""
        : QueueWindow.Duration(p.Hours) + (double.IsInfinity(p.Gather) ? ", more than the bank lasts for"
            : p.Gather * 60 >= 1 ? $" and {QueueWindow.Duration(p.Gather)} gathering" : "");

    /// <summary>
    /// About how long until the rank: the quickest points first, a task's next tier counted once the one before is
    /// done (they share progress, so only the extra part counts). Null when the tasks Course can time don't reach it.
    /// For a step that gathers its ingredients the gathering counts (<see cref="GatherTo"/> says how much of it that is).
    /// </summary>
    public static double? HoursTo(Game game, string entityId, string rankId, Funding funding = Funding.Bank)
    {
        string key = entityId + "|" + rankId + "|" + funding;
        long now = Environment.TickCount64;
        if (s_hoursTo.TryGetValue(key, out var hit) && now - hit.At < CacheMs) return hit.Hours;
        (double? Hours, double Short, double Gather) result = (null, 0, 0);
        try { result = WorkOutHoursTo(game, entityId, rankId, funding); } catch { }
        s_hoursTo[key] = (now, result.Hours, result.Short, result.Gather);
        return result.Hours;
    }

    /// <summary>When <see cref="HoursTo"/> is null: how many of the rank's points are in tasks Course can't time or do.</summary>
    public static double ShortOf(Game game, string entityId, string rankId, Funding funding = Funding.Bank)
    {
        HoursTo(game, entityId, rankId, funding);
        return s_hoursTo.TryGetValue(entityId + "|" + rankId + "|" + funding, out var hit) ? hit.Short : 0;
    }

    /// <summary>How many of <see cref="HoursTo"/>'s hours are gathering ingredients.</summary>
    public static double GatherTo(Game game, string entityId, string rankId, Funding funding)
    {
        HoursTo(game, entityId, rankId, funding);
        return s_hoursTo.TryGetValue(entityId + "|" + rankId + "|" + funding, out var hit) ? hit.Gather : 0;
    }

    static (double? Hours, double Short, double Gather) WorkOutHoursTo(Game game, string entityId, string rankId, Funding funding)
    {
        if (Guild(game, entityId) is not { } guild || Ranks(guild).FirstOrDefault(r => r.Id == rankId) is not { } rank) return (null, 0, 0);
        double need = guild.GetPointsForRank(rank) - guild.CurrentPoints;
        if (need <= 0) return (0, 0, 0);
        var gathering = Starter.Gathering(game, funding);
        var skills = Catalog.Skills(game);
        // The task that each task opens (its next tier).
        var next = new Dictionary<MasteryGuildTask, ActiveMasteryGuildTask>();
        foreach (ActiveMasteryGuildTask t in guild.ActiveTasks.Values)
            if (t.Task.LinkedTask is { } prev) next[prev] = t;
        // Each open task and the tiers after it, as extra hours per tier.
        var chains = new List<List<(int Points, double Hours, double Gather)>>();
        foreach (Pick p in Open(game, entityId))
        {
            // Equip tasks Course can do take no time.
            if (p.Wear != null && CanWear(game, p.Wear)) { chains.Add(new() { (p.Points, 0, 0) }); continue; }
            var chain = new List<(int, double, double)>();
            Pick cur = p;
            double before = 0, gathered = 0;
            while (cur.Action != null && !double.IsNaN(cur.Hours) && (!cur.Unfed || Gathers(funding)))
            {
                // What the bank can't feed to the end and can't be gathered has no time.
                double gather = gathering(cur.Action, cur.Hours);
                if (double.IsInfinity(gather)) break;
                double extra = Math.Max(0, gather - gathered);
                chain.Add((cur.Points, Math.Max(0, cur.Hours - before) + extra, extra));
                before = Math.Max(before, cur.Hours);
                gathered = Math.Max(gathered, gather);
                if (!next.TryGetValue(cur.Task.Task, out var n) || n.IsComplete) break;
                Pick np = Estimate(game, skills, entityId, n);
                // A next tier on another action doesn't share the progress.
                if (np.Action == null || Key(np.Action) != Key(cur.Action)) before = gathered = 0;
                cur = np;
            }
            if (chain.Count > 0) chains.Add(chain);
        }
        var at = new int[chains.Count];
        double hours = 0, got = 0, inGathering = 0;
        while (got < need)
        {
            int best = -1;
            double bestRate = -1;
            for (int i = 0; i < chains.Count; i++)
            {
                if (at[i] >= chains[i].Count) continue;
                var (pts, h, _) = chains[i][at[i]];
                double rate = h <= 0 ? double.MaxValue : pts / h;
                if (rate > bestRate) { bestRate = rate; best = i; }
            }
            if (best < 0) return (null, need - got, 0);
            var (bp, bh, bg) = chains[best][at[best]++];
            got += bp;
            hours += bh;
            inGathering += bg;
        }
        return (hours, 0, inGathering);
    }

    /// <summary>What a task asks for, in the game's words, as plain text ("Fish Gusty Cliffside 51 / 100").</summary>
    public static string Describe(ActiveMasteryGuildTask t)
    {
        string text = "";
        try
        {
            if (t.ActiveGoal is { } g) text = g.GetBaseDescription();
            else if (t.Task.ConditionGoal is { } c) text = Catalog.Describe(c);
            else if (t.TriggerGoal is { } tr) text = tr.GetDescription();
        }
        catch { }
        if (text.Length == 0) text = t.Task.CustomDescription?.ToString() ?? t.Task.Id;
        // The game's descriptions carry rich text ([b], [color=...], [img]path[/img]); Course's text is plain.
        text = Regex.Replace(text, @"\[img[^\]]*\].*?\[/img\]", "");
        return Regex.Replace(Regex.Replace(text, @"\[[^\]]*\]", ""), @"\s+", " ").Trim();
    }

    static string Key(ActionRef r) => r.Target + "@" + r.Area;

    // Set by Work when a task waits on something the player has to get ("needs Seed Bait in the bank").
    static string s_need = "";
    // Set by Best and Gold when the bank feeds none of the skill's actions, so theirs has to be gathered for.
    static bool s_unfed;

    static Pick Estimate(Game game, List<SkillChoice> skills, string entityId, ActiveMasteryGuildTask t)
    {
        ActionChoice? a = null;
        double hours = double.NaN;
        s_need = "";
        s_unfed = false;
        try { (a, hours) = Work(game, skills, entityId, t); } catch { }
        Item? wear = t.Task.TriggerGoal is ItemEquippedTrigger eq ? eq.Item : null;
        return new Pick(t, a?.Ref, t.Task.Category.BasePoints, hours, wear, s_need) { Unfed = s_unfed };
    }

    /// <summary>
    /// The action that works on a task, and the hours left at its speed. Reach a level: the skill's Fastest XP. Gain
    /// items, or items worth an amount: the action that makes the item fastest (Most GP when any item counts). Do
    /// something N times: the action whose target (a tree, rock, spot, recipe, monster, area) the task names.
    /// Equipping and other triggers are the player's.
    /// </summary>
    static (ActionChoice? Action, double Hours) Work(Game game, List<SkillChoice> skills, string entityId, ActiveMasteryGuildTask t)
    {
        const double None = double.NaN;
        if (t.Task.TriggerGoal != null) return (null, None);
        PlanData? data = PlanData.Loaded;
        var own = skills.FirstOrDefault(s => s.Id == entityId);
        var actions = skills.Where(s => s.Id == entityId).Concat(skills.Where(s => s.Id != entityId)).SelectMany(s => s.Actions).ToList();
        ActionChoice Choice(ActionRef r) => actions.FirstOrDefault(x => Key(x.Ref) == Key(r)) ?? new ActionChoice(r, r.Label, false);

        switch (t.Task.ConditionGoal)
        {
            case LevelCondition lc:
                {
                    // "Reach Fishing 40": train that skill the fastest way open now.
                    string skill = lc.Component?.Entity.Id ?? entityId;
                    var best = Best(game, skill);
                    if (best.Count == 0) return (null, None);
                    var (top, xph) = best[0];
                    double left = lc.Component == null ? None : lc.Component.Table.GetXpForLevel(lc.Level) - lc.Component.Xp;
                    return (Choice(top), xph > 0 && !double.IsNaN(left) ? Math.Max(0, left) / xph : None);
                }
            case ItemStatisticCondition ic:
                {
                    // "Find 1 Lost Fishing Ring while fishing": only items the skill gains count.
                    if (!ic.Statistic.Id.EndsWith("ItemGained", StringComparison.Ordinal)) return (null, None);
                    var (act, perHour) = Maker(game, data, own, ic.Item);
                    double left = ic.Value * Math.Max(0, 1 - ic.ProgressPercent);
                    return (act, act != null && perHour > 0 ? left / perHour : None);
                }
            case HuntingAnimalSpeciesStatisticCondition hs:
                {
                    // "Trap 1 Tame Elk (a rare species)": hunt the animal it turns up on.
                    var hunt = Hunts(game, own).FirstOrDefault(x => x.Animal.Animal.RareSpecies.Items.Any(w => w.Species == hs.Species));
                    if (hunt.Action == null) return (null, None);
                    double per = Hunting.CatchesPerHour(game, hunt.Animal) * Hunting.SpeciesChance(hunt.Animal, hs.Species);
                    double left = hs.Value * Math.Max(0, 1 - hs.ProgressPercent);
                    return (hunt.Action, per > 0 ? left / per : None);
                }
            case HuntingUniqueRareSpeciesFoundCondition ur:
                {
                    // "Find 10 rare species": the animal most likely to turn up one not found yet.
                    if (Hunting.Journal(game) is not { } journal) return (null, None);
                    double left = Math.Max(0, ur.Count - journal.UniqueRareSpeciesFound);
                    var best = Hunts(game, own).Select(x => (x.Action, Per: Hunting.CatchesPerHour(game, x.Animal) * NewSpecies(journal, x.Animal)))
                        .OrderByDescending(x => x.Per).FirstOrDefault();
                    return best.Action == null || best.Per <= 0 ? (null, None) : (best.Action, left / best.Per);
                }
            case HuntingUniqueCollectablesFoundCondition uc:
                {
                    // "Find 5 collectables": they drop from rare species; the animal with the best odds of a new one.
                    if (Hunting.Journal(game) is not { } journal) return (null, None);
                    double left = Math.Max(0, uc.Count - journal.UniqueCollectablesFound);
                    var best = Hunts(game, own).Select(x => (x.Action, Per: Hunting.CatchesPerHour(game, x.Animal) * NewCollectable(journal, x.Animal)))
                        .OrderByDescending(x => x.Per).FirstOrDefault();
                    return best.Action == null || best.Per <= 0 ? (null, None) : (best.Action, left / best.Per);
                }
            case HuntingMaxLevelAnimalsCondition ml:
                {
                    // "5 animals at journal level 20": the animals closest to it, one after another.
                    if (Hunting.Journal(game) is not { } journal) return (null, None);
                    int have = journal.AnimalEntries.Values.Count(j => j.Experience.Level >= ml.Level);
                    int need = Math.Max(0, ml.Count - have);
                    var close = Hunts(game, own).Where(x => x.Animal.JournalEntry.Experience.Level < ml.Level)
                        .Select(x =>
                        {
                            var xp = x.Animal.JournalEntry.Experience;
                            double xpRate = Hunting.JournalXpPerHour(game, x.Animal);
                            double gap = xp.Table.GetXpForLevel(Math.Min(ml.Level, xp.LevelCap)) - xp.Xp;
                            return (x.Action, Hours: xpRate > 0 ? Math.Max(0, gap) / xpRate : double.PositiveInfinity);
                        })
                        .Where(x => !double.IsInfinity(x.Hours)).OrderBy(x => x.Hours).ToList();
                    if (close.Count == 0) return (null, None);
                    return (close[0].Action, close.Count >= need ? close.Take(need).Sum(x => x.Hours) : None);
                }
            case null:
                break;
            case { } other:
                {
                    // "Complete the Simple Course 10 times": the action the condition names. Node unlocks, pets and
                    // ranching are the player's.
                    string type = other.GetType().Name;
                    if (type.Contains("Node") || type.Contains("Pet") || type.Contains("Ranching")) return (null, None);
                    var cids = new HashSet<string>(Named(other).Select(n => n.Id));
                    ActionChoice? chit = actions.FirstOrDefault(a => cids.Contains(a.Ref.Target) || (a.Ref.Area.Length > 0 && cids.Contains(a.Ref.Area)));
                    return (chit, None);
                }
        }

        if (t.Task.Goal is not { } goal || t.ActiveGoal is not { } active) return (null, None);
        double rest = Math.Max(0, active.MaxProgress - active.CurrentProgress);
        switch (goal)
        {
            case TrapAnimalGoal tg:
                {
                    // "Trap 300 Wild Chicken while using Bait" / "without failing": only those catches count.
                    var hunt = Hunts(game, own, includeLocked: true).FirstOrDefault(x => x.Animal.Animal == tg.Animal);
                    if (hunt.Action == null) return (null, None);
                    if (tg.UsingBait && tg.Animal.PreferredBait is { } bait && Queue.BankCount(game, bait.Id) <= 0)
                    {
                        s_need = $"needs {bait.DisplayName} in the bank";
                        return (null, None);
                    }
                    double per = Hunting.CatchesPerHour(game, hunt.Animal);
                    if (tg.WithoutFail) per *= Hunting.Best(game, hunt.Animal)?.Chance ?? 0;
                    if (tg.Species != null) per *= Hunting.SpeciesChance(hunt.Animal, tg.Species);
                    return (hunt.Action, per > 0 ? rest / per : None);
                }
            case TrapAnimalLocationGoal tl:
                {
                    // "Trap 500 animals in Bushlands": the quickest animal there.
                    var best = Hunts(game, own).Where(x => x.Animal.Animal.Location == tl.Location)
                        .Select(x => (x.Action, Per: Hunting.CatchesPerHour(game, x.Animal))).OrderByDescending(x => x.Per).FirstOrDefault();
                    return best.Action == null || best.Per <= 0 ? (null, None) : (best.Action, rest / best.Per);
                }
            case FishRecipeGoal fg:
                {
                    // "Catch a Fish in Gusty Cliffside 100 times": junk doesn't count, so the time is catches at the
                    // spot's own speed and fish chance (a priority fish adds catches once it's unlocked).
                    ActionChoice? spotAct = actions.FirstOrDefault(a => a.Ref.Target == fg.Recipe.Id);
                    if (spotAct == null) return (null, None);
                    double per = FishSpot(game, spotAct.Ref) is { } spot ? CatchesPerHour(spot, PriorityOpen(spot) && (Tune || spot.PriorityProduct != null)) : 0;   // your own priority fish counts with Tune off too
                    return (spotAct, per > 0 ? rest / per : None);
                }
            case GainItemGoal gi:
                {
                    var (act, perHour) = Maker(game, data, own, gi.Item);
                    return (act, act != null && perHour > 0 ? rest / perHour : None);
                }
            case GainItemValueGoal gv:
                {
                    // "Gain 175,000 GP worth of items from Fishing": its item's best maker, else Most GP.
                    if (gv.Item is { } item)
                    {
                        var (act, perHour) = Maker(game, data, own, item);
                        double price = item.SellsFor?.Quantity ?? 0;
                        return (act, act != null && perHour * price > 0 ? rest / (perHour * price) : None);
                    }
                    var gold = Gold(game, entityId);
                    if (gold.Count == 0) return (null, None);
                    return (Choice(gold[0].Ref), gold[0].Gp > 0 ? rest / gold[0].Gp : None);
                }
        }
        // "Preserve 60 Dawnsteel Bars", "Spend 500 Iron Ore": an action that uses the item, not one that makes it.
        (Item? Item, bool Preserved)? uses = goal switch
        {
            GamesByMalcs.Melvor2.Components.ArtisanAction.PreserveItemGoal p => (p.Item, true),
            GamesByMalcs.Melvor2.Entities.Cooking.Goals.PreserveCookingItemGoal p => (p.Item, true),
            GamesByMalcs.Melvor2.Entities.Herblore.Goals.PreserveHerbloreItemGoal p => (p.Item, true),
            GamesByMalcs.Melvor2.Entities.Firemaking.PreserveFiremakingItemGoal p => (p.Item, true),
            SpendItemGoal p => (p.Item, false),
            _ => null,
        };
        if (uses is { } use)
        {
            var (act, perHour) = User(game, own, use.Item, use.Preserved);
            if (act == null && use.Preserved) s_need = "nothing you can do preserves it yet";
            return (act, act != null ? rest / perHour : None);
        }
        // Gear and toolbelt items used up, and items lost: the player's to arrange.
        if (goal is LoseItemValueGoal or GamesByMalcs.Melvor2.Components.Equipment.Goals.ConsumeItemGoal
            or GamesByMalcs.Melvor2.Components.Toolbelt.Goals.ConsumeToolbeltItemGoal) return (null, None);
        // "Fish Gusty Cliffside 100 times": the action the goal names, one count per action (per felled tree, broken
        // rock or finished target for the goals that count those).
        var named = Named(goal);
        if (named.Count == 0) return (null, None);
        var ids = new HashSet<string>(named.Select(n => n.Id));
        ActionChoice? hit = actions.FirstOrDefault(a => ids.Contains(a.Ref.Target) || (a.Ref.Area.Length > 0 && ids.Contains(a.Ref.Area)));
        if (hit == null)
        {
            // "Cook 50 of anything that makes a Shrimp": an action of the skill that gives the item.
            var items = named.OfType<Item>().ToList();
            if (items.Count == 0) return (null, None);
            hit = own?.Actions.FirstOrDefault(a => Catalog.Outputs(game, a.Ref).Any(items.Contains));
            if (hit == null) return (null, None);
        }
        double h = data != null && Starter.RateFor(game, data, hit.Ref) is { } rate
            && Queue.TimesHours(CountsDone(goal.GetType()) ? rate : rate with { Done = 1 }, rest) is double timed ? timed : None;
        return (hit, h);
    }

    static readonly Dictionary<string, (long At, ActionChoice? Action, double PerHour)> s_users = new();

    /// <summary>
    /// The skill's action that uses the most of an item (null: of anything) an hour, or preserves the most of it. One
    /// that's open beats one that's locked, then one the bank has the ingredients for. Null when none does. Kept for 10
    /// seconds, as every recipe that takes the item is rated.
    /// </summary>
    static (ActionChoice? Action, double PerHour) User(Game game, SkillChoice? own, Item? item, bool preserved)
    {
        if (own == null) return (null, 0);
        string key = $"{own.Id}|{item?.Id}|{preserved}";
        long now = Environment.TickCount64;
        if (s_users.TryGetValue(key, out var hit) && now - hit.At < 10_000) return (hit.Action, hit.PerHour);
        ActionChoice? best = null;
        (bool Open, bool Fed, double Per) top = default;
        foreach (ActionChoice a in own.Actions)
        {
            var inputs = Catalog.Inputs(game, a.Ref);
            if (inputs.Count == 0 || (item != null && inputs.All(x => x.Item != item))) continue;
            if (LiveRates.Making(game, a.Ref) is not { Seconds: > 0 } live) continue;
            double per = live.Used.Where(p => p.Item != null && !p.Supply && (item == null || p.Item == item))
                .Sum(p => preserved ? Math.Max(0, p.ToStart - p.PerAction) : p.PerAction) * 3600 / live.Seconds;
            if (per <= 0) continue;
            (bool Open, bool Fed, double Per) score = (!Catalog.IsLocked(Catalog.DataOf(game, a.Ref) ?? a.Ref),
                inputs.All(x => Queue.BankCount(game, x.Item.Id) >= x.Quantity), per);
            if (best == null || score.CompareTo(top) > 0) (best, top) = (a, score);
        }
        s_users[key] = (now, best, top.Per);
        return (best, top.Per);
    }

    /// <summary>The skill's action that makes the item fastest, with how many an hour (0 where the plan doesn't say).</summary>
    static (ActionChoice? Action, double PerHour) Maker(Game game, PlanData? data, SkillChoice? own, Item? item)
    {
        if (own == null || item == null) return (null, 0);
        string local = Catalog.Local(item.Id);
        ActionChoice? best = null;
        double bestPer = 0;
        bool bestOpen = false;
        foreach (ActionChoice a in own.Actions)
        {
            if (!Catalog.Outputs(game, a.Ref).Contains(item)) continue;
            double per = data != null && Starter.RateFor(game, data, a.Ref) is { } r ? r.Out.Where(o => Catalog.Local(o.Item) == local).Sum(o => o.PerHour) : 0;
            // One you can do now beats a faster one that's still locked.
            bool open = !Catalog.IsLocked(Catalog.DataOf(game, a.Ref) ?? a.Ref);
            if (best == null || (open && !bestOpen) || (open == bestOpen && per > bestPer)) { best = a; bestPer = per; bestOpen = open; }
        }
        return (best, bestPer);
    }

    // Fastest XP and Most GP rankings, asked for by every level and GP task of a skill: once a couple of seconds.
    static readonly Dictionary<string, (long At, List<(ActionRef Ref, double Xp)> List, bool Unfed)> s_best = new();
    static readonly Dictionary<string, (long At, List<(ActionRef Ref, double Gp)> List, bool Unfed)> s_gold = new();

    static List<(ActionRef Ref, double Xp)> Best(Game game, string skill)
    {
        long now = Environment.TickCount64;
        if (!s_best.TryGetValue(skill, out var hit) || now - hit.At >= CacheMs)
        {
            var list = Starter.BestScored(game, skill);
            bool unfed = false;
            // Nothing the bank feeds: what gathering for it would pick, at its own speed (the gathering is counted
            // apart, by Starter.Gathering).
            if (list.Count == 0 && PlanData.Loaded is { } data)
            {
                foreach (var (r, _) in Starter.BestScored(game, skill, Funding.BankThenSelf))
                    if (Starter.RateFor(game, data, r) is { Xp: > 0 } rate) list.Add((r, rate.Xp));
                unfed = list.Count > 0;
            }
            s_best[skill] = hit = (now, list, unfed);
        }
        s_unfed = hit.Unfed;
        return hit.List;
    }

    static List<(ActionRef Ref, double Gp)> Gold(Game game, string skill)
    {
        long now = Environment.TickCount64;
        if (!s_gold.TryGetValue(skill, out var hit) || now - hit.At >= CacheMs)
        {
            var list = Starter.GoldScored(game, skill);
            bool unfed = false;
            // As in Best, valued as the tasks count it: the items' base price.
            if (list.Count == 0 && PlanData.Loaded is { } data)
            {
                foreach (var (r, _) in Starter.GoldScored(game, skill, Funding.BankThenSelf))
                {
                    if (Starter.RateFor(game, data, r) is not { } rate) continue;
                    double value = Catalog.Outputs(game, r).DistinctBy(i => Catalog.Local(i.Id))
                        .Sum(i => (i.SellsFor?.Quantity ?? 0) * rate.Out.Where(o => o.Item == Catalog.Local(i.Id)).Sum(o => o.PerHour));
                    if (value > 0) list.Add((r, value));
                }
                unfed = list.Count > 0;
            }
            s_gold[skill] = hit = (now, list, unfed);
        }
        s_unfed = hit.Unfed;
        return hit.List;
    }

    // ---- hunting ----

    /// <summary>The skill's hunting actions you can do now (or all of them), with their animals.</summary>
    static List<(ActionChoice Action, ActiveHuntingAnimal Animal)> Hunts(Game game, SkillChoice? own, bool includeLocked = false)
    {
        var list = new List<(ActionChoice, ActiveHuntingAnimal)>();
        if (own == null) return list;
        foreach (ActionChoice a in own.Actions)
            if (Hunting.Animal(game, a.Ref) is { } animal && (includeLocked || !Catalog.IsLocked(Catalog.DataOf(game, a.Ref) ?? a.Ref)))
                list.Add((a, animal));
        return list;
    }

    /// <summary>Chance a hunt of this animal turns up a rare species not found yet.</summary>
    static double NewSpecies(HuntingJournalComponent journal, ActiveHuntingAnimal a)
    {
        double rare = Math.Clamp(a.Stats.RareSpeciesChance.Value, 0, 1), share = 0;
        var table = a.Animal.RareSpecies;
        foreach (var w in table.Items)
            if ((journal.SpeciesTrapped?.GetValue(w.Species) ?? 0) <= 0) share += table.GetItemChance(w);
        return rare * share;
    }

    /// <summary>Chance a hunt of this animal drops a collectable not found yet (they come from its rare species).</summary>
    static double NewCollectable(HuntingJournalComponent journal, ActiveHuntingAnimal a)
    {
        double rare = Math.Clamp(a.Stats.RareSpeciesChance.Value, 0, 1), chance = 0;
        var table = a.Animal.RareSpecies;
        foreach (var w in table.Items)
        {
            double fresh = w.Species.ExtraProducts.Where(p => p.IsCollectable && !(journal.CollectablesFound.TryGetValue(p.Item, out bool found) && found)).Sum(p => p.Chance);
            chance += table.GetItemChance(w) * Math.Min(1, fresh);
        }
        return rare * chance;
    }

    // ---- fishing: priority fish and bait ----

    /// <summary>The fishing spot an action fishes, or null when it isn't fishing.</summary>
    public static ActiveFishingRecipe? FishSpot(Game game, ActionRef r)
    {
        if (!game.Entities.TryGetObjectById(r.Entity, out GameEntity? e) || e == null) return null;
        return e.Components.Values.OfType<FishingActionComponent>().FirstOrDefault()?.Recipes.FirstOrDefault(kv => kv.Key.Id == r.Target).Value;
    }

    /// <summary>The spot lets you pick a priority fish (the game opens it at a Fishing guild rank).</summary>
    static bool PriorityOpen(ActiveFishingRecipe spot)
    {
        try { return spot.Location.PriorityRequirements is { } req && req.AreMet; }
        catch { return false; }
    }

    /// <summary>
    /// Fish caught an hour (junk doesn't count). With a priority fish the game first tries for it, then makes a normal
    /// catch attempt if that misses, so the most common fish as priority adds catches.
    /// </summary>
    static double CatchesPerHour(ActiveFishingRecipe spot, bool priority)
    {
        var (min, max) = spot.Stats.Interval.Value;
        double ms = (min + max) / 2;
        if (ms <= 0) return 0;
        double fc = spot.Stats.FishChance.Value, reroll = spot.Stats.JunkRerollChance.Total.Value;
        double normal = fc + (1 - fc) * reroll;
        double p = normal;
        if (priority)
        {
            Item? pick = spot.PriorityProduct ?? MostCommon(spot);
            double first = pick == null ? 0 : fc * Share(spot, pick);
            p = first + (1 - first) * normal;
        }
        return 3_600_000 / ms * Math.Clamp(p, 0, 1);
    }

    static double Share(ActiveFishingRecipe spot, Item fish)
    {
        var table = spot.Recipe.RandomProducts;
        FishingProduct? prod = table.Items.FirstOrDefault(x => x.Item == fish);
        return prod == null ? 0 : table.GetItemChance(prod);
    }

    static Item? MostCommon(ActiveFishingRecipe spot)
    {
        var table = spot.Recipe.RandomProducts;
        return table.Items.OrderByDescending(x => table.GetItemChance(x)).FirstOrDefault()?.Item;
    }

    /// <summary>What a fishing bait adds to one of Fishing's stats (FlatFishChance, DoublingChance and the like).</summary>
    static double Bonus(Item? bait, string stat)
    {
        if (bait == null || !bait.Capabilities.TryGet<FishingBaitCapability>(out FishingBaitCapability? c) || c == null) return 0;
        return c.Bonuses.Component.Where(m => m.Stat.Name == stat).Sum(m => m.Value);
    }

    /// <summary>
    /// A Mastery step fishing for a task: the priority fish and bait that help it most. Catching fish: the most common
    /// fish as priority and the bait with the best fish chance. A fish to gain: that fish as priority, and the bait
    /// with the most of it (fish chance and doubling). A special item (a ring, a glowstone): the bait with the best
    /// special item chance. Only bait in the bank, and only when it beats what's on. What was set before is kept to
    /// put back when the step ends. Returns what it changed, for History.
    /// </summary>
    public static string TuneFishing(Game game, QueueState state, ActionRef action, Pick? task)
    {
        if (task == null || FishSpot(game, action) is not { } spot) return "";
        var said = new List<string>();
        try
        {
            MasteryGuildTask def = task.Task.Task;
            Item? want = def.ConditionGoal is ItemStatisticCondition ic ? ic.Item : def.Goal is GainItemGoal gi ? gi.Item : null;
            bool catches = def.Goal is FishRecipeGoal;
            bool fish = want != null && spot.Recipe.RandomProducts.Items.Any(x => x.Item == want);
            bool special = want != null && !fish && spot.Stats.SpecialProductChances.Values.Any(v => v.Value.Item == want);
            if (!catches && !fish && !special) return "";

            // Priority fish.
            Item? prio = fish ? want : catches ? MostCommon(spot) : null;
            if (prio != null && spot.PriorityProduct != prio && PriorityOpen(spot)
                && !(catches && spot.PriorityProduct is { } had && Share(spot, had) >= Share(spot, prio)))
            {
                string key = "prio|" + spot.Recipe.Id;
                if (!state.FishRestore.ContainsKey(key)) state.FishRestore[key] = spot.PriorityProduct?.Id ?? "";
                spot.SetPriorityProduct(prio);
                if (spot.PriorityProduct == prio) said.Add($"priority fish {prio.DisplayName}");
            }

            // Bait.
            if (!game.Entities.TryGetObjectById(action.Entity, out GameEntity? e) || e == null) return string.Join(", ", said);
            FishingBaitComponent? bc = e.Components.Values.OfType<FishingBaitComponent>().FirstOrDefault();
            if (bc == null) return string.Join(", ", said);
            Item? cur = bc.SelectedBait is { } sb && Queue.BankCount(game, sb.Id) > 0 ? sb : null;
            double fc0 = spot.Stats.FishChance.Value - Bonus(cur, "FlatFishChance");
            double d0 = spot.Stats.DoublingChance.Total.Value - Bonus(cur, "DoublingChance");
            double Score(Item? bait)
            {
                double catchChance = Math.Clamp((fc0 + Bonus(bait, "FlatFishChance")) * (1 + Bonus(bait, "IncreasedFishChance")), 0, 1);
                if (special) return Bonus(bait, "IncreasedSpecialProductChance");
                if (fish) return catchChance * (1 + d0 + Bonus(bait, "DoublingChance"));
                return catchChance;
            }
            Item? bestBait = cur;
            double bestScore = Score(cur);
            foreach (Item b in bc.BaitItems)
            {
                if (Queue.BankCount(game, b.Id) <= 0) continue;
                double sc = Score(b);
                if (sc > bestScore + 1e-9) { bestBait = b; bestScore = sc; }
            }
            if (bestBait != null && bestBait != bc.SelectedBait)
            {
                if (!state.FishRestore.ContainsKey("bait")) state.FishRestore["bait"] = bc.SelectedBait?.Id ?? "";
                bc.SelectBait(bestBait);
                if (bc.SelectedBait == bestBait) said.Add($"bait {bestBait.DisplayName}");
            }
        }
        catch { }
        return string.Join(", ", said);
    }

    /// <summary>Puts back the priority fish and bait a Mastery step changed. Returns what it put back.</summary>
    public static string RestoreFishing(Game game, QueueState state)
    {
        if (state.FishRestore.Count == 0) return "";
        var said = new List<string>();
        try
        {
            var items = game.Data.GetDataRegistryOutput<Item>();
            Item? Find(string id) => id.Length == 0 ? null : items.GetAllObjects().FirstOrDefault(i => i.Id == id);
            foreach (GameEntity e in game.Entities.GetAllObjects())
            {
                if (e.Components.Values.OfType<FishingActionComponent>().FirstOrDefault() is not { } fc) continue;
                foreach (var (key, was) in state.FishRestore)
                {
                    if (key == "bait")
                    {
                        if (e.Components.Values.OfType<FishingBaitComponent>().FirstOrDefault() is { } bc && bc.SelectedBait?.Id != (was.Length == 0 ? null : was))
                        {
                            bc.SelectBait(Find(was));
                            said.Add(was.Length == 0 ? "no bait" : $"bait {Find(was)?.DisplayName}");
                        }
                    }
                    else if (key.StartsWith("prio|", StringComparison.Ordinal)
                             && fc.Recipes.FirstOrDefault(kv => kv.Key.Id == key[5..]).Value is { } spot
                             && (spot.PriorityProduct?.Id ?? "") != was)
                    {
                        spot.SetPriorityProduct(Find(was));
                        said.Add($"{spot.Recipe.DisplayName}: " + (was.Length == 0 ? "no priority fish" : $"priority {Find(was)?.DisplayName}"));
                    }
                }
            }
        }
        catch { }
        state.FishRestore.Clear();
        return string.Join(", ", said);
    }

    // ---- equip tasks ----

    static CombatEntity? Fighter(Game game) => game.Entities.GetAllObjects().OfType<CombatEntity>().FirstOrDefault();

    /// <summary>Course can put the item on now: you can wear it, and it is in the bank or already worn.</summary>
    public static bool CanWear(Game game, Item item)
    {
        if (!item.Capabilities.TryGet<EquipmentCapability>(out EquipmentCapability? cap) || cap == null || !cap.Requirements.AreMet) return false;
        EquipmentComponent? eq = Fighter(game)?.Equipment;
        return eq != null && (eq.IsItemEquipped(item) || Queue.BankCount(game, item.Id) > 0);
    }

    /// <summary>
    /// Every open "equip this item" task Course can do, in every guild (or one guild): it puts the item on and puts
    /// back what was there, which counts as equipping it. Returns what it did, for History.
    /// </summary>
    /// <param name="keep">When set and Chart is installed: Chart is asked whether each item is an upgrade for the
    /// fight you're in; an upgrade goes back on, and keep gets a line for History.</param>
    public static string WearTasks(Game game, string? entityId = null, Action<string>? keep = null)
    {
        var done = new List<string>();
        foreach (GameEntity e in game.Entities.GetAllObjects())
        {
            if (entityId != null && e.Id != entityId) continue;
            if (e.Components.Values.OfType<MasteryGuildComponent>().FirstOrDefault() is not { } guild) continue;
            // Only "equip this item" tasks matter here: read them straight off the guild instead of Open(), which
            // works out an action and its hours for every open task in every skill (about 70 ms every 30 seconds).
            foreach (ActiveMasteryGuildTask t in guild.ActiveTasks.Values)
            {
                if (t.IsComplete || t.Task.TriggerGoal is not ItemEquippedTrigger { Item: { } wear } || !CanWear(game, wear)) continue;
                if (t.Task.LinkedTask is { } before && guild.ActiveTasks.TryGetValue(before, out var b) && !b.IsComplete) continue;
                var p = new Pick(t, null, t.Task.Category.BasePoints, double.NaN, wear);
                if (TryOn(game, p.Wear!))
                {
                    done.Add($"{e.DisplayName}: equipped {p.Wear!.DisplayName} (+{p.Points} point{(p.Points == 1 ? "" : "s")})");
                    if (keep != null) AskKeep(p.Wear!.Id, keep);
                }
            }
        }
        if (done.Count > 0) s_open.Clear();
        return string.Join("; ", done);
    }

    /// <summary>
    /// Asks Chart whether wearing the item is better for the fight you're in (Chart simulates both on the same dice).
    /// When it is, the item goes back on, in the slot Chart found best. Nothing happens without Chart, or when you
    /// aren't fighting.
    /// </summary>
    static void AskKeep(string itemId, Action<string> note)
    {
        if (!Messages.HasListener("chart.upgrade")) return;
        Messages.Publish("chart.upgrade", (itemId, "", (Action<bool, string, string>)((yes, slotId, why) =>
        {
            if (!yes) return;
            Game? g = KitGame.Current;
            if (g == null || !g.Data.TryGetObject<Item>(itemId, out Item? item) || !CanWear(g, item)) return;
            CombatEntity? ce = Fighter(g);
            if (ce == null || ce.Equipment.IsItemEquipped(item)) return;
            try
            {
                AvailableEquipmentSlot? at = ce.Equipment.GetAvailableSlotsForItem(item).FirstOrDefault(a => a.Slot.Slot.Id == slotId)
                    ?? ce.Equipment.GetAvailableSlotsForItem(item).FirstOrDefault();
                if (at == null) return;
                ce.ItemEquipping.EquipItem(item, 1, at.Slot.Slot);
                if (ce.Equipment.IsItemEquipped(item)) note($"Kept {item.DisplayName} on: {why} (Chart)");
            }
            catch { }
        })));
    }

    /// <summary>Puts an item on for a moment and puts back what it replaced (a two-handed weapon's offhand too).</summary>
    static bool TryOn(Game game, Item item)
    {
        CombatEntity? ce = Fighter(game);
        if (ce == null) return false;
        EquipmentComponent eq = ce.Equipment;
        try
        {
            if (eq.IsItemEquipped(item))
            {
                // Already worn: off and on again counts.
                IActiveEquipmentSlot? worn = eq.GetAvailableSlotsForItem(item).Select(a => a.Slot).FirstOrDefault(sl => sl.Equipped?.Item == item);
                if (worn == null) return false;
                int n = Math.Max(1, eq.GetEquippedQuantity(item));
                ce.ItemEquipping.UnequipSlot(worn.Slot);
                if (eq.IsItemEquipped(item)) return false;
                ce.ItemEquipping.EquipItem(item, n, worn.Slot);
                return eq.IsItemEquipped(item);
            }
            AvailableEquipmentSlot? at = eq.GetAvailableSlotsForItem(item).FirstOrDefault();
            if (at == null) return false;
            EquipmentSlot slot = at.Slot.Slot;
            var back = eq.GetSlotsBlockingEquip(item, slot).Where(b => b.Equipped != null)
                .Select(b => (Slot: b.Slot, Item: b.Equipped!.Item, Count: Math.Max(1, b.Quantity))).ToList();
            ce.ItemEquipping.EquipItem(item, 1, slot);
            if (!eq.IsItemEquipped(item)) return false;
            ce.ItemEquipping.UnequipSlot(slot);
            foreach (var b in back)
                if (!eq.IsItemEquipped(b.Item)) ce.ItemEquipping.EquipItem(b.Item, b.Count, b.Slot);
            return true;
        }
        catch { return false; }
    }

    /// <summary>Whether a task's goal counts what a live rate calls done (<see cref="PlanData.Rate.Done"/>): a felled
    /// tree, a broken rock, a thieving target got through its last stage. Other goals count each action.</summary>
    internal static bool CountsDone(Type goal) =>
        typeof(GamesByMalcs.Melvor2.Entities.Woodcutting.Goals.CutTreeGoal).IsAssignableFrom(goal)
        || typeof(GamesByMalcs.Melvor2.Entities.Mining.Goals.MineRockGoal).IsAssignableFrom(goal)
        || typeof(GamesByMalcs.Melvor2.Entities.Thieving.Goals.PickpocketTargetGoal).IsAssignableFrom(goal)
        || typeof(GamesByMalcs.Melvor2.Entities.Thieving.Goals.PickpocketTargetTypeGoal).IsAssignableFrom(goal);

    /// <summary>The game objects a task's goal or condition names (public properties, and lists of them).</summary>
    static List<INamespacedObject> Named(object spec)
    {
        var found = new List<INamespacedObject>();
        foreach (PropertyInfo p in spec.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (p.GetIndexParameters().Length > 0 || p.PropertyType == typeof(string)) continue;
            object? v;
            try { v = p.GetValue(spec); } catch { continue; }
            if (v is INamespacedObject n) found.Add(n);
            else if (v is IEnumerable e && v is not string)
                foreach (object? x in e)
                    if (x is INamespacedObject xn) found.Add(xn);
        }
        return found;
    }
}
