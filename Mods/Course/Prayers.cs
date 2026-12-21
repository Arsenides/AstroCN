#nullable enable
// Prayers and prayer points for combat steps: the best prayers for a fight, keeping prayer points up by burying bones
// from the bank, and the "Bury for prayer points" step. Read from the game's own prayer and burying components.
using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Characters;
using GamesByMalcs.Melvor2.Components.Inventories;
using GamesByMalcs.Melvor2.Components.ItemBurying;
using GamesByMalcs.Melvor2.Components.Prayers;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Entities.Combat;
using Astrolabe.UI;

namespace Astrolabe.Course;

/// <summary>
/// Prayer for combat steps. A step's prayer setting: "" the loadout's own, <see cref="Best"/> the best for the fight
/// (Chart's answer when Chart is installed, else a rule of thumb), <see cref="None"/> none. While prayers are on,
/// prayer points are kept up by burying bones from the bank, the cheapest per point first, leaving bones a queued step
/// or its recipes need.
/// </summary>
static class PrayerCare
{
    public const string Best = "*best";
    public const string None = "*off";
    /// <summary>The "Bury for prayer points" step's entity, and its "any bones" pick.</summary>
    public const string Entity = "*bury";
    public const string AnyBones = "*bones";

    static CombatEntity? Combat(Game game) => game.Entities.GetAllObjects().OfType<CombatEntity>().FirstOrDefault();
    static BankEntity? Bank(Game game) => game.Entities.GetAllObjects().OfType<BankEntity>().FirstOrDefault();

    /// <summary>The currency prayers cost (prayer points).</summary>
    public static Currency? PointsCurrency(Game game) => Combat(game)?.Prayer.CostCurrencies.FirstOrDefault();

    /// <summary>Prayer points you have.</summary>
    public static long Points(Game game) =>
        Combat(game) is { } ce && PointsCurrency(game) is { } cur ? ce.Prayer.Wallet.GetQuantity(cur) : 0;

    /// <summary>The prayers selected in the combat prayer slots now.</summary>
    public static List<Prayer> Selected(Game game) =>
        Combat(game) is { } ce ? ce.Prayer.ActiveSlots.Values.Select(a => a.Selected?.Data).OfType<Prayer>().ToList() : new();

    /// <summary>
    /// About how many prayer points the selected prayers use an hour: each costs its points once per attack turn (yours
    /// or the enemy's, which are taken as coming as often as yours).
    /// </summary>
    public static double DrainPerHour(Game game)
    {
        if (Combat(game) is not { } ce) return 0;
        double ms = Math.Max(250, ce.Player.Stats.AttackInterval.Value);
        return Selected(game).Sum(p => (p.Cost?.Quantity ?? 0) * 3_600_000 / ms);
    }

    // ---- bones ----

    /// <summary>A bone in the bank: how many you have, the points each gives, and GP of sell value per point.</summary>
    public sealed record Bone(Item Item, long Have, long PointsEach, double GpPerPoint);

    /// <summary>Bones in the bank that give prayer points, the cheapest per point first. Locked stacks and the items in
    /// <paramref name="keep"/> (local ids) are left out.</summary>
    public static List<Bone> Bones(Game game, HashSet<string>? keep = null)
    {
        var list = new List<Bone>();
        BankEntity? bank = Bank(game);
        Currency? cur = PointsCurrency(game);
        if (bank == null || cur == null) return list;
        var seen = new HashSet<Item>();
        foreach (IReadonlyItemStack st in bank.Inventory.Stacks.ToList())
        {
            if (st.Quantity <= 0 || st.IsLocked || !seen.Add(st.Item)) continue;
            if (keep != null && keep.Contains(Catalog.Local(st.Item.Id))) continue;
            if (!st.Item.Capabilities.TryGet<BuryCapability>(out BuryCapability? bury) || bury == null || bury.CurrencyGain.Currency != cur) continue;
            long each = 0;
            ItemBuryingStats? stats = null;
            try { stats = bank.ItemBurying.GetItemStats(st.Item); each = stats.RewardPerBury.Value; }
            catch { }
            finally { stats?.Destroy(); }
            if (each <= 0) continue;
            double gp = st.Item.SellsFor is { } p ? p.Quantity : 0;
            list.Add(new Bone(st.Item, ((IInventory)bank.Inventory).GetQuantity(st.Item), each, gp / each));
        }
        return list.OrderBy(b => b.GpPerPoint).ThenByDescending(b => b.PointsEach).ToList();
    }

    /// <summary>All the points the bones in the bank would give.</summary>
    public static long PointsInBones(Game game, HashSet<string>? keep = null) => Bones(game, keep).Sum(b => b.Have * b.PointsEach);

    /// <summary>Items (local ids) the queue still needs: the items its unfinished steps count, and the ingredients of
    /// their actions in the planner data. Bones among them are never buried.</summary>
    public static HashSet<string> Needed(Game game, IEnumerable<Step> steps)
    {
        var keep = new HashSet<string>(StringComparer.Ordinal);
        PlanData? data = PlanData.Loaded;
        foreach (Step s in steps)
        {
            if (s.Done || s.PassedOver) continue;
            if (s.Item.Length > 0 && !s.IsBury) keep.Add(Catalog.Local(s.Item));
            if (data == null || s.IsSell || s.IsOpen || s.IsBury || s.IsShop) continue;
            if (Starter.RateFor(game, data, s.Effective) is { } r)
                foreach (var (item, _) in r.In) keep.Add(Catalog.Local(item));
        }
        return keep;
    }

    /// <summary>
    /// Buries bones from the bank, the cheapest per point first (or only <paramref name="onlyItem"/>), until
    /// <paramref name="points"/> more prayer points have come in or the bones run out. Says what it buried.
    /// </summary>
    public static string Bury(Game game, long points, HashSet<string>? keep, out long gained, string onlyItem = "")
    {
        gained = 0;
        BankEntity? bank = Bank(game);
        if (bank == null || points <= 0) return "";
        var said = new List<string>();
        foreach (Bone b in Bones(game, keep))
        {
            if (gained >= points) break;
            if (onlyItem.Length > 0 && b.Item.Id != onlyItem) continue;
            long want = (points - gained + b.PointsEach - 1) / b.PointsEach;
            int qty = (int)Math.Min(int.MaxValue, Math.Min(want, b.Have));
            if (qty <= 0) continue;
            ItemBuryingStats? stats = null;
            try
            {
                stats = bank.ItemBurying.GetItemStats(b.Item);
                long each = stats.RewardPerBury.Value;
                bank.ItemBurying.BuryItem(b.Item, stats, qty);
                gained += each * qty;
                said.Add($"{qty:N0} {b.Item.DisplayName}");
            }
            catch { }
            finally { stats?.Destroy(); }
        }
        return said.Count == 0 ? "" : $"buried {string.Join(", ", said)} for {gained:N0} prayer points";
    }

    // ---- choosing prayers ----

    /// <summary>
    /// A rule of thumb for the best prayers when Chart isn't there to try them: in the first free slot the strongest
    /// prayer for your combat style, in the next the strongest that isn't tied to a style (most are defensive).
    /// "Strongest" is taken as the dearest in points, which in the game's data rises with a prayer's level. Prayers that
    /// only light the way or keep items on death are left to their own settings.
    /// </summary>
    public static Dictionary<string, string> RuleBest(Game game)
    {
        var pick = new Dictionary<string, string>();
        if (Combat(game) is not { } ce) return pick;
        string style = "";
        try { style = ce.Equipment.CurrentWeapon.Weapon.Type.Stances[0].CombatStyle.Id; }
        catch { }
        var open = ce.Prayer.ActivePrayers.Values.Where(a => a.UnlockRequirements.AreMet).Select(a => a.Data).ToList();
        bool Utility(Prayer p) => p.Bonuses.Component.Any(v => v.Stat.Name is "NoDeathPenalty" or "FlatLight");
        string? StyleOf(Prayer p) => p.Bonuses.Component
            .Select(v => (v.LocalContext as CharacterModifierContext)?.CombatStyle?.Id)
            .FirstOrDefault(x => x != null);
        var offense = open.Where(p => !Utility(p) && StyleOf(p) == style && style.Length > 0).OrderByDescending(p => p.Cost?.Quantity ?? 0).ToList();
        var general = open.Where(p => !Utility(p) && StyleOf(p) == null).OrderByDescending(p => p.Cost?.Quantity ?? 0).ToList();
        var used = new HashSet<Prayer>();
        foreach (var (slot, active) in ce.Prayer.ActiveSlots)
        {
            if (!active.UnlockRequirements.AreMet) continue;
            Prayer? p = (pick.Count == 0 ? offense.Concat(general) : general.Concat(offense))
                .FirstOrDefault(x => x.FitsInSlot == active.FitsType && !used.Contains(x));
            if (p == null) continue;
            used.Add(p);
            pick[slot.Id] = p.Id;
        }
        return pick;
    }

    /// <summary>Chart's answers, by fight ("e:area/enemy" or "d:dungeon/") and the gear worn when asked.</summary>
    static readonly Dictionary<string, Dictionary<string, string>> s_chart = new();
    static readonly HashSet<string> s_asking = new();
    static readonly HashSet<string> s_failed = new();   // fights Chart couldn't simulate: not asked again

    /// <summary>Chart's key for a step's fight.</summary>
    public static string FightKey(ActionRef r) => r.Area.Length > 0 && r.Area == r.Target ? $"d:{r.Area}/" : $"e:{r.Area}/{r.Target}";

    /// <summary>A prayer by id, from the player's prayers.</summary>
    static Prayer? Find(CombatEntity ce, string id) => ce.Prayer.ActivePrayers.Keys.FirstOrDefault(p => p.Id == id);

    static string GearKey(Game game) =>
        Combat(game) is { } ce ? string.Join(",", ce.Equipment.EquippedItems.Select(i => i.Id).OrderBy(x => x, StringComparer.Ordinal)) : "";

    /// <summary>
    /// The best prayers for a fight: Chart's answer if it has one for this fight and gear; else the rule of thumb, and
    /// Chart is asked (when installed) so <paramref name="later"/> gets its answer when it comes.
    /// </summary>
    public static (Dictionary<string, string> Pick, string From) BestFor(Game game, ActionRef r, Action<Dictionary<string, string>, string> later)
    {
        string key = FightKey(r) + "|" + GearKey(game);
        if (s_chart.TryGetValue(key, out var known)) return (known, "Chart");
        if (Messages.HasListener("chart.prayers") && !s_failed.Contains(key) && s_asking.Add(key))
            Messages.Publish("chart.prayers", (FightKey(r), (Action<string, string>)((text, why) =>
            {
                s_asking.Remove(key);
                // An empty answer is only an answer when Chart found no prayer that helps; else it couldn't simulate,
                // so the rule of thumb stays (and isn't asked again for this fight and gear).
                if (text.Length == 0 && !why.StartsWith("no prayer is clearly", StringComparison.Ordinal))
                {
                    s_failed.Add(key);
                    return;
                }
                var pick = new Dictionary<string, string>();
                foreach (string part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
                    if (part.Split('=') is [var slot, var prayer]) pick[slot] = prayer;
                s_chart[key] = pick;
                later(pick, why);
            })));
        return (RuleBest(game), "rule of thumb");
    }

    /// <summary>
    /// Puts these prayers in their slots (slot id to prayer id; "" empties a slot), remembering what each slot held so
    /// <see cref="Restore"/> can put it back. Light prayers Course put on stay where <paramref name="want"/> says
    /// nothing of their slot, unless <paramref name="keepLight"/> is false. Says what changed.
    /// </summary>
    public static string Set(Game game, QueueState state, Dictionary<string, string> want, bool clearOthers, bool keepLight = true)
    {
        if (Combat(game) is not { } ce) return "";
        var said = new List<string>();
        foreach (var (slot, active) in ce.Prayer.ActiveSlots)
        {
            if (!active.UnlockRequirements.AreMet) continue;
            string target = want.TryGetValue(slot.Id, out string? w) ? w : clearOthers ? "" : active.Selected?.Data.Id ?? "";
            string now = active.Selected?.Data.Id ?? "";
            if (target == now) continue;
            if (keepLight && !want.ContainsKey(slot.Id) && state.LightPrayers.Contains(now)) continue;
            if (!keepLight) state.LightPrayers.Remove(now);
            state.PrayerRestore.TryAdd(slot.Id, now);
            if (active.Selected != null) active.DeselectPrayer();
            if (target.Length > 0 && Find(ce, target) is { } p)
            {
                ce.Prayer.SelectPrayerInSlot(p, slot);
                if (active.Selected?.Data == p) said.Add(p.DisplayName.ToString());
            }
        }
        return said.Count > 0 ? "praying " + string.Join(", ", said) : want.Count == 0 && clearOthers ? "no prayers" : "";
    }

    /// <summary>Puts back the prayers a step changed. Says what it did.</summary>
    public static string Restore(Game game, QueueState state)
    {
        if (state.PrayerRestore.Count == 0 || Combat(game) is not { } ce) return "";
        var back = new Dictionary<string, string>(state.PrayerRestore);
        state.PrayerRestore.Clear();
        foreach (var (slot, active) in ce.Prayer.ActiveSlots)
        {
            if (!back.TryGetValue(slot.Id, out string? id) || (active.Selected?.Data.Id ?? "") == id) continue;
            if (active.Selected != null) active.DeselectPrayer();
            if (id.Length > 0 && Find(ce, id) is { } p) ce.Prayer.SelectPrayerInSlot(p, slot);
        }
        return "prayers back as they were";
    }

    // ---- points ----

    /// <summary>
    /// Keeps prayer points up while prayers are on: with fewer than a quarter of an hour's use left, buries bones up to
    /// half an hour's worth (at least 50). <paramref name="warning"/> says when the points and bones left won't last an
    /// hour, or when they have run out. Says what it buried.
    /// </summary>
    public static string KeepPoints(Game game, HashSet<string> keep, out string? warning)
    {
        warning = null;
        if (Selected(game).Count == 0) return "";
        double drain = DrainPerHour(game);
        if (drain <= 0) return "";
        long have = Points(game);
        long target = (long)Math.Max(50, drain / 2);
        string buried = "";
        if (have < drain / 4)
        {
            buried = Bury(game, target - have, keep, out long gained);
            have += gained;
        }
        long left = have + PointsInBones(game, keep);
        if (have <= 0)
            warning = "out of prayer points and bones, so its prayers do nothing. Bury bones or fight something that drops them";
        else if (left < drain)
            warning = $"its prayers use about {drain:N0} points an hour; your points and bones last about {left / drain * 60:0} minutes";
        return buried;
    }

    /// <summary>What a step's prayer setting says, for the step list.</summary>
    public static string Text(string setting) => setting switch
    {
        Best => ", best prayers",
        None => ", no prayers",
        _ => "",
    };
}
