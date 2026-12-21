// Item.Capabilities.TryGet has no nullability attributes; every out value below is checked by its bool.
#pragma warning disable CS8600
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.CombatAreas;
using GamesByMalcs.Melvor2.Components.CombatFood;
using GamesByMalcs.Melvor2.Components.Equipment;
using GamesByMalcs.Melvor2.Components.ItemUpgrading;
using GamesByMalcs.Melvor2.Components.MagicSpells;
using GamesByMalcs.Melvor2.Components.Prayers;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Entities.Combat;
using MelvorModLoader;

namespace Astrolabe.Chart;

/// <summary>How long and how sure each fight of a scan is.</summary>
public sealed record Accuracy(string Name, double Hours, double Precision, string Tip);

/// <summary>Chart's settings and setups, kept in mods\Chart\settings.json.</summary>
public sealed class ChartSettings
{
    public Setup B { get; set; } = new() { Name = "B" };
    public int Accuracy { get; set; } = 1;
    public int Workers { get; set; } = Pool.DefaultWorkers;
    public bool Spoilers { get; set; }
    public bool LockedToo { get; set; }
    /// <summary>Every enemy a slayer master gives is fought as if on that task: slayer coins and XP for each kill.</summary>
    public bool AsTask { get; set; }
    public Metric Sort { get; set; } = Metric.StyleXp;
    public Metric Goal { get; set; } = Metric.StyleXp;
    /// <summary>Best setup for a drop: the item id ("" = a number goal).</summary>
    public string DropItem { get; set; } = "";
    /// <summary>What a search may try: what you own, or anything you can wear now (and upgrades of what you own).</summary>
    public ItemPool Items { get; set; } = ItemPool.Wearable;
    public bool SafeOnly { get; set; } = true;
    public bool SearchPrayers { get; set; } = true;
    public bool SearchPotions { get; set; } = true;
    public bool SearchSpell { get; set; } = true;
    /// <summary>Best setup also tries the combat-bonus food you have (glowing food for light, and the like).</summary>
    public bool SearchFood { get; set; } = true;
    public List<string> Picked { get; set; } = new();   // target keys ticked for a scan
    /// <summary>Setups compared with A: "B" and names of saved setups.</summary>
    public List<string> Compare { get; set; } = new() { "B" };
    public Dictionary<string, Setup> Saved { get; set; } = new();
}

/// <summary>
/// Everything Chart does, on the game's main thread: takes snapshots, starts runs, collects results, and answers
/// other mods. The window only shows what is here.
/// </summary>
sealed class ChartService
{
    readonly string _folder;
    readonly Action<string> _log;
    public readonly Pool Pool;
    public ChartSettings Settings { get; private set; } = new();

    public static readonly Accuracy[] Accuracies =
    {
        new("快速（1 小时）", 1, 0, "每场战斗模拟 1 小时游戏时间。速度快；掉落金币只是粗略估计。"),
        new("良好（4 小时）", 4, 0, "每场模拟 4 小时游戏时间：掉落平均下来更准确。"),
        new("误差 ±5% 以内", 1, 0.05, "持续战斗（最多 12 小时），直到经验、击杀和金币的误差在 5% 以内（100 次中有 95 次）。"),
        new("误差 ±2% 以内", 2, 0.02, "持续战斗（最多 12 小时），直到经验、击杀和金币的误差在 2% 以内。"),
        new("长时（12 小时）", 12, 0, "每场模拟 12 小时，适合稀有掉落。"),
    };

    public List<Target> Targets { get; private set; } = new();
    public Target? CurrentTarget { get; private set; }
    /// <summary>Results of the last scan by setup name ("A" = as you are) then target key.</summary>
    public Dictionary<string, Dictionary<string, FightResult>> Results { get; } = new();
    public Dictionary<string, FightResult> A => Results.TryGetValue("A", out var a) ? a : (Results["A"] = new());
    /// <summary>The setups of the last scan, in order (A first).</summary>
    public List<Setup> Sides { get; } = new();
    public string Status { get; private set; } = "";
    public SearchAnswer? Answer { get; private set; }
    public SearchRequest? Asked { get; private set; }
    public SearchProgress? Progress { get; private set; }
    public Setup? LiveBest { get; private set; }
    public string SearchStatus { get; private set; } = "";
    /// <summary>The game's numbers (no fighting) for the last stats preview: A, then B.</summary>
    public List<StatLine> Preview { get; private set; } = new();
    public string PreviewNote { get; private set; } = "";
    public event Action? Changed;

    enum Mode { Idle, Scan, Search, Ask, Preview }
    Mode _mode;
    volatile SearchAnswer? _searchDone;
    volatile SearchProgress? _progress;
    volatile Setup? _liveBest;
    readonly Queue<Ask> _asks = new();
    Ask? _asking;

    /// <summary>A question from another mod, answered when the pool is free.</summary>
    sealed class Ask
    {
        public string What = "";
        public Func<Game, (Target? Target, List<Setup> Setups, string Why)> Plan = null!;
        public Action<List<FightResult>?, string> Reply = null!;
        public readonly Dictionary<int, FightResult> Got = new();   // by the setup's place in the plan
        public int Expected;
    }

    public ChartService(string folder, Action<string> log)
    {
        _folder = folder;
        _log = log;
        Pool = new Pool(log);
        Load();
    }

    string SettingsFile => Path.Combine(_folder, "settings.json");
    static readonly JsonSerializerOptions s_json = new() { WriteIndented = true };

    void Load()
    {
        try { if (File.Exists(SettingsFile)) Settings = JsonSerializer.Deserialize<ChartSettings>(File.ReadAllText(SettingsFile)) ?? new(); }
        catch (Exception e) { _log("无法读取设置，已重新开始：" + e.Message); Settings = new(); }
        Settings.Accuracy = Math.Clamp(Settings.Accuracy, 0, Accuracies.Length - 1);
        Settings.B.Prayers ??= new();
        Settings.B.Belt ??= new();
    }

    public void Save()
    {
        try { Directory.CreateDirectory(_folder); File.WriteAllText(SettingsFile, JsonSerializer.Serialize(Settings, s_json)); }
        catch (Exception e) { _log("无法保存设置：" + e.Message); }
    }

    public bool Busy => _mode != Mode.Idle || Pool.Running;
    public bool Searching => _mode == Mode.Search;
    public bool Scanning => _mode == Mode.Scan;

    /// <summary>Reads the list of fights from the game (cheap; called when the window opens and after a run).</summary>
    public void Refresh(Game game)
    {
        Targets = Chart.Targets.All(game, Settings.Spoilers);
        CurrentTarget = Chart.Targets.Current(game, Targets);
    }

    /// <summary>A setup by its name in the compare list: "B" or a saved one.</summary>
    public Setup? SetupNamed(string name) => name == "B" ? Settings.B : Settings.Saved.TryGetValue(name, out Setup? s) ? s : null;

    // ---- scans ----

    public bool Scan(Game game, IReadOnlyList<Target> which, bool compare)
    {
        if (Busy) { Status = "海图正忙，请先取消。"; return false; }
        if (GameAccess.IsComputingOffline) { Status = "请等待游戏结算完离线时间。"; return false; }
        if (which.Count == 0) { Status = "请在左侧至少勾选一场战斗。"; return false; }
        Snapshot snap;
        try { snap = Snapshot.Take(game); }
        catch (Exception e) { Status = "无法获取角色快照：" + e.Message; _log(e.ToString()); return false; }
        Results.Clear();
        Sides.Clear();
        Sides.Add(new Setup { Name = "A", Unlimited = Settings.B.Unlimited });
        if (compare)
            foreach (string n in Settings.Compare.Distinct())
                if (SetupNamed(n) is { } s) { Setup c = s.Copy(); c.Name = n; Sides.Add(c); }
        Accuracy acc = Accuracies[Settings.Accuracy];
        var jobs = new List<Job>();
        foreach (Target t in which)
        {
            ulong seed = Pool.SeedFor(t.Key);
            var o = new FightOptions { Hours = acc.Hours, Precision = acc.Precision, AsTask = t.Task || (Settings.AsTask && t.Slayer) };
            foreach (Setup side in Sides)
                jobs.Add(new Job { Setup = side, Target = t, Options = o, Seed = seed, Tag = side.Name });
        }
        if (!Pool.Begin(snap, Settings.Workers)) { Status = "海图正忙。"; return false; }
        _mode = Mode.Scan;
        Pool.Submit(jobs);
        Pool.End();
        Status = $"正在模拟 {which.Count} 场战斗{(Sides.Count > 1 ? $"，每场 {Sides.Count} 个配装" : "")}…";
        Changed?.Invoke();
        return true;
    }

    public void Cancel()
    {
        Pool.Cancel();
        Status = "Cancelling...";
        SearchStatus = "正在取消…";
    }

    /// <summary>Once a frame: collects results and moves runs along.</summary>
    public void Tick(Game? game)
    {
        bool changed = false;
        while (Pool.Finished.TryDequeue(out var f))
        {
            changed = true;
            if (_mode == Mode.Scan)
            {
                string side = f.Job.Tag as string ?? "A";
                if (!Results.TryGetValue(side, out var d)) Results[side] = d = new();
                d[f.Job.Target.Key] = f.Result;
            }
            else if (_mode == Mode.Ask && _asking != null && f.Job.Tag is int at) _asking.Got[at] = f.Result;
            else if (_mode == Mode.Preview) { Preview = f.Result.Stats.ToList(); PreviewNote = f.Result.Stats.FirstOrDefault(x => !x.Ok)?.Note ?? ""; }
        }
        if (_mode == Mode.Scan)
        {
            if (Pool.Running) { if (changed) Status = "Simulating..."; }
            else
            {
                _mode = Mode.Idle;
                Status = Pool.Cancelled ? $"已停止：完成 {Pool.Done}/{Pool.Total} 场战斗。" : $"完成：{Pool.Done} 场战斗，用时 {(DateTime.UtcNow - Pool.Started).TotalSeconds:0.0} 秒。";
                if (Pool.Problem.Length > 0) Status += " 问题：" + Pool.Problem;
                changed = true;
            }
        }
        else if (_mode == Mode.Search)
        {
            if (_progress is { } p && !ReferenceEquals(p, Progress)) { Progress = p; changed = true; }
            if (_liveBest is { } lb && !ReferenceEquals(lb, LiveBest)) { LiveBest = lb; changed = true; }
            if (_searchDone is { } done)
            {
                _searchDone = null;
                Answer = done;
                _mode = Mode.Idle;
                Pool.End();
                Progress = null;
                SearchStatus = done.Problem.Length > 0 ? done.Problem
                    : $"完成，用时 {done.Seconds:0} 秒：{done.Fights} 场战斗，先测量了 {done.Screened} 个选项。";
                changed = true;
            }
        }
        else if (_mode == Mode.Preview && !Pool.Running) { _mode = Mode.Idle; changed = true; }
        else if (_mode == Mode.Ask && _asking is { } ask && !Pool.Running)
        {
            _mode = Mode.Idle;
            _asking = null;
            try { ask.Reply(ask.Got.Count == ask.Expected ? ask.Got.OrderBy(x => x.Key).Select(x => x.Value).ToList() : null, Pool.Cancelled ? "cancelled" : ""); }
            catch (Exception e) { _log($"回答「{ask.What}」失败：{e.Message}"); }
        }
        if (_mode == Mode.Idle && !Pool.Running && _asks.Count > 0 && game != null && !GameAccess.IsComputingOffline) StartAsk(game, _asks.Dequeue());
        // Workers stop a moment after a run ends or is cancelled; the buttons come back then. While busy, the bar's
        // clock moves once a second even when no fight has finished.
        bool busy = Busy;
        if (busy != _wasBusy || (busy && (DateTime.UtcNow - _lastBeat).TotalSeconds >= 1)) { _wasBusy = busy; _lastBeat = DateTime.UtcNow; changed = true; }
        if (changed) Changed?.Invoke();
    }

    bool _wasBusy;
    DateTime _lastBeat;

    /// <summary>Fast mode and speed, in words.</summary>
    public string SpeedNote()
    {
        string reuse = Pool.ReuseWorks switch
        {
            true => "快速模式：复用副本。",
            false => "慢速模式：每场战斗使用全新副本" + (Pool.ReuseNote.Length > 0 ? $"（{Pool.ReuseNote}）。" : "。"),
            _ => "",
        };
        string speed = Pool.SecondsPerGameHour > 0 ? $" 模拟 1 小时战斗耗时 {Pool.SecondsPerGameHour:0.00} 秒。" : "";
        return (reuse + speed).Trim();
    }

    // ---- setups ----

    /// <summary>
    /// What the character has now, every slot named: gear, stance, spell, prayers and toolbelt. A search starts from
    /// this so "nothing" and "as it is" never mix.
    /// </summary>
    public static Setup Explicit(Game game, Setup? over = null)
    {
        var s = new Setup { Name = "保持现状" };
        if (Chart.Targets.Combat(game) is not { } c) return s;
        EquipmentComponent eq = c.Equipment;
        foreach (EquipmentSlot slot in eq.Config.EquipmentSlots)
            if (eq.TryGetActiveSlot(slot, out IActiveEquipmentSlot? a) && !a.IsOccupied)
                s.Gear[slot.Id] = a.IsEmpty ? "" : a.Equipped.Item.Id;
        try { s.Stance = c.Player.GetSelectedStance(eq.CurrentWeapon.Weapon.Type).Id; } catch { }
        s.Spell = c.MagicSpells.SelectedSpell?.Data.Id ?? "";
        foreach (var (slot, active) in c.Prayer.ActiveSlots) s.Prayers[slot.Id] = active.Selected?.Data.Id ?? "";
        foreach (ToolbeltSlot slot in c.Toolbelt.Config.ToolbeltSlots)
            if (c.Toolbelt.TryGetActiveSlot(slot, out IActiveToolbeltSlot? b)) s.Belt[slot.Id] = b.Equipped?.Item.Id ?? "";
        if (over != null)
        {
            foreach (var (k, v) in over.Gear) s.Gear[k] = v;
            foreach (var (k, v) in over.Prayers) s.Prayers[k] = v;
            foreach (var (k, v) in over.Belt) s.Belt[k] = v;
            if (over.Stance.Length > 0) s.Stance = over.Stance;
            if (over.Spell.Length > 0) s.Spell = over.Spell;
            s.Food = over.Food;
            s.Levels = new(over.Levels);
            s.Unlimited = over.Unlimited;
        }
        return s;
    }

    /// <summary>What each slot can hold, for a search: from the running game, owned or wearable (and upgrades).</summary>
    public List<SlotChoices> Choices(Game game, ItemPool pool)
    {
        var list = new List<SlotChoices>();
        CombatEntity? combat = Chart.Targets.Combat(game);
        BankEntity? bank = game.Entities.GetAllObjects().OfType<BankEntity>().FirstOrDefault();
        if (combat == null || bank == null) return list;
        EquipmentComponent eq = combat.Equipment;
        var owned = new HashSet<string>(StringComparer.Ordinal);
        foreach (var st in bank.Inventory.Stacks) if (st.Quantity > 0) owned.Add(st.Item.Id);
        foreach (Item it in eq.EquippedItems) owned.Add(it.Id);
        // What's in the toolbelt is yours too: a potion or charm with none left in the bank is still a choice, and the
        // one in the slot now is named in the results instead of shown by its id.
        try
        {
            foreach (ToolbeltSlot slot in combat.Toolbelt.Config.ToolbeltSlots)
                if (combat.Toolbelt.TryGetActiveSlot(slot, out IActiveToolbeltSlot? b) && b.Equipped != null) owned.Add(b.Equipped.Item.Id);
        }
        catch { }
        List<Item> all;
        try { all = game.Data.GetDataRegistryOutput<Item>().GetAllObjects().ToList(); }
        catch { all = new(); }
        // Upgrades of what you own: the upgraded item, the upgrade, and whether the bank pays for it now.
        var upgrades = new Dictionary<string, (ItemUpgrade Up, Item From)>();
        if (pool == ItemPool.Wearable)
            foreach (Item it in all.Where(i => owned.Contains(i.Id)))
                try
                {
                    foreach (ItemUpgrade u in bank.ItemUpgrading.GetUpgradesForItem(it))
                        if (Met(u.Requirements) && !owned.Contains(u.UpgradedItem.Id)) upgrades.TryAdd(u.UpgradedItem.Id, (u, it));
                }
                catch { }
        SlotOption Opt(Item it, string name, string stance)
        {
            bool own = owned.Contains(it.Id);
            if (!own && upgrades.TryGetValue(it.Id, out var up))
            {
                bool afford;
                try { afford = bank.ItemUpgrading.CanAfford(up.Up, 1); } catch { afford = false; }
                return new SlotOption(it.Id, name + "（升级）", stance, false) { UpgradeId = up.Up.Id, UpgradeFrom = up.From.DisplayName.ToString(), Cost = CostText(up.Up), CanAfford = afford };
            }
            return new SlotOption(it.Id, name, stance, own);
        }

        var gear = new List<(Item Item, EquipmentCapability Eq)>();
        foreach (Item it in all)
            if (it.Capabilities.TryGet<EquipmentCapability>(out EquipmentCapability cap)) gear.Add((it, cap));
        foreach (EquipmentSlot slot in eq.Config.EquipmentSlots)
        {
            if (!eq.TryGetActiveSlot(slot, out _)) continue;   // a slot not unlocked yet
            var options = new List<SlotOption> { new("", "无", "", true) };
            bool weapon = false;
            foreach (var (it, cap) in gear)
            {
                if (cap.Type != slot.FitsType || !Met(cap.Requirements)) continue;
                bool own = owned.Contains(it.Id);
                if (!own && pool == ItemPool.Owned) continue;
                if (it.Capabilities.TryGet<WeaponCapability>(out WeaponCapability w))
                {
                    weapon = true;
                    foreach (var stance in w.Type.Stances) options.Add(Opt(it, $"{it.DisplayName} ({stance.DisplayName})", stance.Id));
                }
                else options.Add(Opt(it, it.DisplayName.ToString(), ""));
            }
            if (options.Count > 1) list.Add(new SlotChoices { SlotId = slot.Id, SlotName = slot.DisplayName.ToString(), Kind = SlotKind.Gear, IsWeapon = weapon, Options = options });
        }
        // The weapon first: it decides the style, and with it which armour and ammo are best.
        list = list.OrderByDescending(x => x.IsWeapon).ToList();

        if (Settings.SearchPrayers)
        {
            List<Prayer> prayers;
            try { prayers = game.Data.GetDataRegistryOutput<Prayer>().GetAllObjects().Where(p => Met(p.UnlockRequirements)).ToList(); }
            catch { prayers = new(); }
            foreach (var (slot, active) in combat.Prayer.ActiveSlots)
            {
                if (!Met(active.UnlockRequirements)) continue;
                var options = new List<SlotOption> { new("", "无祝祭", "", true) };
                foreach (Prayer p in prayers.Where(q => q.FitsInSlot == active.FitsType))
                    options.Add(new SlotOption(p.Id, p.DisplayName.ToString(), "", true));
                if (options.Count > 1) list.Add(new SlotChoices { SlotId = slot.Id, SlotName = "祝祭 " + (list.Count(x => x.Kind == SlotKind.Prayer) + 1), Kind = SlotKind.Prayer, Options = options });
            }
        }
        if (Settings.SearchPotions)
        {
            var beltItems = new List<(Item Item, ToolbeltCapability Cap)>();
            foreach (Item it in all)
                if (it.Capabilities.TryGet<ToolbeltCapability>(out ToolbeltCapability tc) && Met(tc.Requirements)) beltItems.Add((it, tc));
            foreach (ToolbeltSlot slot in combat.Toolbelt.Config.ToolbeltSlots)
            {
                if (!combat.Toolbelt.TryGetActiveSlot(slot, out _)) continue;
                var options = new List<SlotOption> { new("", "无", "", true) };
                // Potions and the like are bought or brewed, so only what you have counts here.
                foreach (var (it, tc) in beltItems)
                    if (tc.FitsInSlot == slot.FitsType && owned.Contains(it.Id)) options.Add(new SlotOption(it.Id, it.DisplayName.ToString(), "", true));
                if (options.Count > 1) list.Add(new SlotChoices { SlotId = slot.Id, SlotName = slot.DisplayName.ToString(), Kind = SlotKind.Belt, Options = options });
            }
        }
        if (Settings.SearchFood)
        {
            // Food you have that gives a bonus in this fight (glowing food's light in dark areas, and the like), against
            // the food you eat now. Plain food only heals, which the fight's own food choice already covers.
            var options = new List<SlotOption> { new("", "食物保持现状", "", true) };
            foreach (Item it in all)
                if (owned.Contains(it.Id) && it.Capabilities.TryGet<FoodCapability>(out FoodCapability fc) && fc?.Bonuses != null
                    && fc.Bonuses.Component == combat.Food && it != combat.Food.SelectedFood?.Item)
                    options.Add(new SlotOption(it.Id, it.DisplayName.ToString(), "", true));
            if (options.Count > 1) list.Add(new SlotChoices { SlotId = "food", SlotName = "食物", Kind = SlotKind.Food, Options = options });
        }
        if (Settings.SearchSpell)
        {
            var options = new List<SlotOption>();
            try
            {
                foreach (MagicSpell sp in game.Data.GetDataRegistryOutput<MagicSpell>().GetAllObjects())
                    if (Met(sp.UnlockRequirements)) options.Add(new SlotOption(sp.Id, sp.DisplayName.ToString(), "", true));
            }
            catch { }
            if (options.Count > 1) list.Add(new SlotChoices { SlotId = "spell", SlotName = "Spell", Kind = SlotKind.Spell, Options = options });
        }
        return list;
    }

    static bool Met(GamesByMalcs.Melvor2.Conditions.ConditionGroup? g)
    {
        if (g == null) return true;
        try { return g.AreMet; } catch { return false; }
    }

    static string CostText(ItemUpgrade u)
    {
        var parts = new List<string>();
        foreach (ItemQuantity q in u.Costs.Items) parts.Add($"{q.Quantity:N0} {q.Item.DisplayName}");
        foreach (CurrencyQuantity q in u.Costs.Currencies) parts.Add($"{Num(q.Quantity)} {q.Currency.DisplayName}");
        return string.Join(", ", parts);
    }

    public bool StartSearch(Game game, Target target, Setup start)
    {
        if (Busy) { SearchStatus = "海图正忙，请先取消。"; return false; }
        if (GameAccess.IsComputingOffline) { SearchStatus = "请等待游戏结算完离线时间。"; return false; }
        var slots = Choices(game, Settings.Items);
        if (slots.Count == 0) { SearchStatus = "没有可尝试的装备。"; return false; }
        Snapshot snap;
        try { snap = Snapshot.Take(game); }
        catch (Exception e) { SearchStatus = "无法获取角色快照：" + e.Message; return false; }
        Metric goal = Settings.Goal;
        string goalName = MetricName(goal);
        if (Settings.DropItem.Length > 0)
        {
            // A drop comes with each kill (or each run of a dungeon) at the same odds whatever you wear: most kills wins.
            goal = target.Kind == TargetKind.Dungeon ? Metric.Runs : Metric.Kills;
            goalName = $"{goalName}（针对 {ItemName(game, Settings.DropItem)}）";
        }
        var q = new SearchRequest
        {
            Target = target, Base = Explicit(game, start), Goal = goal, MaxDeaths = Settings.SafeOnly ? 0 : 1e9,
            Slots = slots, GoalName = goalName,
        };
        q.Base.Name = start.IsBlank ? "保持现状" : start.Name;
        if (!Pool.Begin(snap, Settings.Workers)) { SearchStatus = "海图正忙。"; return false; }
        Asked = q;
        Answer = null;
        LiveBest = null;
        _liveBest = null;
        Progress = null;
        _progress = null;
        _mode = Mode.Search;
        SearchStatus = $"正在 {slots.Count} 个栏位的 {slots.Sum(s => s.Options.Count)} 个选项中搜索…";
        var thread = new Thread(() =>
        {
            SearchAnswer a;
            try { a = new Search(Pool, q, p => _progress = p, b => _liveBest = b, _log).Run(); }
            catch (Exception e) { a = new SearchAnswer { Problem = e.Message }; _log("搜索失败：" + e); }
            _searchDone = a;
        })
        { IsBackground = true, Name = "Chart search" };
        thread.Start();
        Changed?.Invoke();
        return true;
    }

    /// <summary>The game's numbers (no fighting) for A and B against a fight. One worker; a second or so.</summary>
    public bool StartPreview(Game game, Target target)
    {
        if (Busy || GameAccess.IsComputingOffline) return false;
        Snapshot snap;
        try { snap = Snapshot.Take(game); }
        catch { return false; }
        if (!Pool.Begin(snap, 1)) return false;
        _mode = Mode.Preview;
        var setups = new List<Setup> { new() { Name = "A" }, Settings.B };
        Pool.Submit(new[] { new Job { Setup = setups[0], Target = target, Probe = setups } });
        Pool.End();
        PreviewNote = "Measuring...";
        Changed?.Invoke();
        return true;
    }

    // ---- doing it in the game (only what you could click yourself) ----

    /// <summary>
    /// Puts on a setup's gear, stance and prayers from your bank, the way the equipment screen does. Items you don't
    /// have are skipped. Returns what happened.
    /// </summary>
    public static string Equip(Game game, Setup s)
    {
        if (GameAccess.IsComputingOffline) return "请等待游戏结算完离线时间。";
        if (Chart.Targets.Combat(game) is not { } c) return "无法战斗。";
        var done = new List<string>();
        var skipped = new List<string>();
        EquipmentComponent eq = c.Equipment;
        foreach (var (slotId, itemId) in s.Gear)
        {
            if (itemId.Length == 0) continue;
            EquipmentSlot? slot = eq.Config.EquipmentSlots.FirstOrDefault(x => x.Id == slotId);
            if (slot == null || !game.Data.TryGetObject<Item>(itemId, out Item? item)) continue;
            if (eq.IsItemEquipped(item)) continue;
            BankEntity? bank = game.Entities.GetAllObjects().OfType<BankEntity>().FirstOrDefault();
            int have = bank?.Inventory.GetQuantity(item) ?? 0;
            if (have <= 0) { skipped.Add(item.DisplayName.ToString()); continue; }
            try
            {
                bool stack = item.Capabilities.TryGet<EquipmentCapability>(out EquipmentCapability cap) && cap.CanEquipQuantity;
                c.ItemEquipping.EquipItem(item, stack ? have : 1, slot);
                if (eq.IsItemEquipped(item)) done.Add(item.DisplayName.ToString()); else skipped.Add(item.DisplayName.ToString());
            }
            catch { skipped.Add(item.DisplayName.ToString()); }
        }
        if (s.Stance.Length > 0)
            try
            {
                WeaponType type = eq.CurrentWeapon.Weapon.Type;
                if (type.Stances.FirstOrDefault(x => x.Id == s.Stance) is AttackStance st) { c.Player.SetSelectedStance(type, st); done.Add("姿态 " + st.DisplayName); }
            }
            catch { }
        foreach (var (slotId, prayerId) in s.Prayers)
        {
            var slot = c.Prayer.ActiveSlots.Keys.FirstOrDefault(x => x.Id == slotId);
            if (slot == null || !c.Prayer.ActiveSlots.TryGetValue(slot, out var active) || active.Selected?.Data.Id == prayerId) continue;
            try
            {
                if (active.Selected != null) active.DeselectPrayer();
                if (prayerId.Length > 0 && game.Data.TryGetObject<Prayer>(prayerId, out Prayer? pr)) { c.Prayer.SelectPrayerInSlot(pr, slot); done.Add(pr.DisplayName.ToString()); }
            }
            catch { }
        }
        if (s.Spell.Length > 0 && game.Data.TryGetObject<MagicSpell>(s.Spell, out MagicSpell? spell) && c.MagicSpells.SelectedSpell?.Data != spell)
            try { c.MagicSpells.SelectSpell(spell); done.Add(spell.DisplayName.ToString()); } catch { }
        string text = done.Count > 0 ? "已穿上：" + string.Join("、", done) + "。" : "无需更换。";
        if (skipped.Count > 0) text += " 不在仓库中：" + string.Join("、", skipped) + "。";
        return text;
    }

    /// <summary>Upgrades one item, as the bank's Upgrade Item button does. Returns what happened.</summary>
    public static string UpgradeNow(Game game, string upgradeId)
    {
        if (GameAccess.IsComputingOffline) return "请等待游戏结算完离线时间。";
        BankEntity? bank = game.Entities.GetAllObjects().OfType<BankEntity>().FirstOrDefault();
        if (bank == null || !game.Data.TryGetObject<ItemUpgrade>(upgradeId, out ItemUpgrade? up)) return "找不到该升级。";
        if (!Met(up.Requirements)) return "你还不能进行此升级。";
        if (!bank.ItemUpgrading.CanAfford(up, 1)) return $"材料不足，无法制作{up.UpgradedItem.DisplayName}：{CostText(up)}。";
        return bank.ItemUpgrading.ExecuteUpgrade(up, 1) ? $"已制作 {up.UpgradedItem.DisplayName}。" : "游戏拒绝了此次升级。";
    }

    // ---- drops ----

    /// <summary>What a fight can drop and the chance per kill (or per run), rarest first.</summary>
    public static List<(string Id, string Name, double Chance)> Drops(Game game, Target t)
    {
        object? what = null;
        if (Chart.Targets.Combat(game) is { } c && c.Areas.ActiveAreas.Keys.FirstOrDefault(a => a.Id == t.Area) is { } area)
            what = t.Kind == TargetKind.Dungeon ? area : (area as CombatArea)?.Enemies.FirstOrDefault(e => e.Id == t.Enemy);
        if (what == null) return new();
        return Odds.Of(what).Select(x => (x.Key, Odds.NameOf(x.Key), x.Value.P)).OrderBy(x => x.P).ToList();
    }

    // ---- other mods ----

    /// <summary>Queues a question from another mod; it runs when Chart is free, and replies on the main thread.</summary>
    void Enqueue(Ask a)
    {
        if (_asks.Count > 20) { a.Reply(null, "等待中的问题过多"); return; }
        _asks.Enqueue(a);
    }

    void StartAsk(Game game, Ask a)
    {
        (Target? Target, List<Setup> Setups, string Why) plan;
        try { plan = a.Plan(game); }
        catch (Exception e) { a.Reply(null, e.Message); return; }
        if (plan.Target == null || plan.Setups.Count == 0) { a.Reply(null, plan.Why.Length > 0 ? plan.Why : "没有可模拟的内容"); return; }
        Snapshot snap;
        try { snap = Snapshot.Take(game); }
        catch (Exception e) { a.Reply(null, e.Message); return; }
        if (!Pool.Begin(snap, Settings.Workers)) { _asks.Enqueue(a); return; }
        ulong seed = Pool.SeedFor(plan.Target.Key, "ask");
        a.Expected = plan.Setups.Count;
        _asking = a;
        _mode = Mode.Ask;
        // Two hours each: enough to tell a real upgrade from luck for most gear.
        var o = new FightOptions { Hours = 2, AsTask = plan.Target.Task };
        Pool.Submit(plan.Setups.Select((s, i) => new Job { Setup = s, Target = plan.Target, Options = o, Seed = seed, Tag = i }));
        Pool.End();
    }

    /// <summary>
    /// "chart.upgrade": is wearing this item better than what you wear now, for the fight you are in (or the target
    /// given)? Replies (yes, the slot it is best in, words for the player). An item that fits more than one slot
    /// (rings) is tried in each.
    /// </summary>
    public void AskUpgrade(string itemId, string targetKey, Action<bool, string, string> reply)
    {
        Enqueue(new Ask
        {
            What = "upgrade " + itemId,
            Plan = game =>
            {
                Refresh(game);
                Target? t = targetKey.Length > 0 ? Targets.FirstOrDefault(x => x.Key == targetKey) : CurrentTarget;
                if (t == null) return (null, new List<Setup>(), "当前没有战斗可供对比");
                var setups = new List<Setup> { new() { Name = "now" } };
                CombatEntity? combat = Chart.Targets.Combat(game);
                if (combat == null || !game.Data.TryGetObject<Item>(itemId, out Item? item) || !item.Capabilities.TryGet<EquipmentCapability>(out EquipmentCapability cap))
                    return (null, setups, "不是可穿戴的物品");
                foreach (EquipmentSlot slot in combat.Equipment.Config.EquipmentSlots)
                    if (slot.FitsType == cap.Type && combat.Equipment.TryGetActiveSlot(slot, out _))
                    {
                        var s = new Setup { Name = slot.Id };
                        s.Gear[slot.Id] = itemId;
                        setups.Add(s);
                    }
                return (t, setups, setups.Count > 1 ? "" : "没有对应的栏位");
            },
            Reply = (results, why) =>
            {
                if (results == null || results.Count < 2) { reply(false, "", why.Length > 0 ? why : "无法模拟"); return; }
                FightResult now = results[0];
                Metric goal = Settings.Goal;
                FightResult? best = null;
                foreach (FightResult r in results.Skip(1))
                {
                    if (r.Failed || r.SetupIncomplete) continue;
                    if (r.Total.Deaths > now.Total.Deaths) continue;
                    Difference d = Difference.Of(now, r, goal);
                    if (d.Clear && d.Value > 0 && (best == null || r.RateOf(goal).Value > best.RateOf(goal).Value)) best = r;
                }
                if (best == null) reply(false, "", $"不是 {now.Target.Name} 的升级（{MetricName(goal)} {Num(now.RateOf(goal).Value)}/时）");
                else reply(true, best.SetupName, $"{now.Target.Name} 的升级：{MetricName(goal)} 每小时 {Num(now.RateOf(goal).Value)} 提升至 {Num(best.RateOf(goal).Value)}");
            },
        });
    }

    /// <summary>
    /// "chart.prayers": the best prayers for a fight with the gear worn now. Each prayer you have unlocked is tried in
    /// each free prayer slot on its own (prayer points never run out here: Course keeps them up by burying bones), and
    /// the best that is clearly better than none is kept, the best first, one per slot. Replies ("slot=prayer;..." for
    /// the slots it fills, words).
    /// </summary>
    public void AskPrayers(string targetKey, Action<string, string> reply)
    {
        var tried = new List<(string Slot, string Prayer)>();
        Enqueue(new Ask
        {
            What = "prayers " + targetKey,
            Plan = game =>
            {
                Refresh(game);
                Target? t = targetKey.Length > 0 ? Targets.FirstOrDefault(x => x.Key == targetKey) : CurrentTarget;
                if (t == null) return (null, new List<Setup>(), "没有这样的战斗");
                CombatEntity? combat = Chart.Targets.Combat(game);
                if (combat == null) return (null, new List<Setup>(), "没有可用的战斗");
                List<Prayer> prayers;
                try { prayers = game.Data.GetDataRegistryOutput<Prayer>().GetAllObjects().Where(p => Met(p.UnlockRequirements)).ToList(); }
                catch { prayers = new(); }
                var empty = new Setup { Name = "none", Unlimited = true };
                foreach (var (slot, active) in combat.Prayer.ActiveSlots)
                    if (Met(active.UnlockRequirements)) empty.Prayers[slot.Id] = "";
                var setups = new List<Setup> { empty };
                foreach (var (slot, active) in combat.Prayer.ActiveSlots)
                {
                    if (!Met(active.UnlockRequirements)) continue;
                    foreach (Prayer p in prayers.Where(q => q.FitsInSlot == active.FitsType))
                    {
                        Setup s = empty.Copy();
                        s.Name = p.Id;
                        s.Prayers[slot.Id] = p.Id;
                        setups.Add(s);
                        tried.Add((slot.Id, p.Id));
                    }
                }
                return (t, setups, setups.Count > 1 ? "" : "没有已解锁的祝祭");
            },
            Reply = (results, why) =>
            {
                if (results == null || results.Count < 2 || results[0].Failed) { reply("", why.Length > 0 ? why : "无法模拟"); return; }
                FightResult none = results[0];
                Metric goal = Settings.Goal;
                var good = new List<(string Slot, string Prayer, double Value)>();
                for (int i = 1; i < results.Count && i - 1 < tried.Count; i++)
                {
                    FightResult r = results[i];
                    if (r.Failed || r.SetupIncomplete || r.Total.Deaths > none.Total.Deaths) continue;
                    Difference d = Difference.Of(none, r, goal);
                    if (d.Clear && d.Value > 0) good.Add((tried[i - 1].Slot, tried[i - 1].Prayer, r.RateOf(goal).Value));
                }
                var pick = new Dictionary<string, string>();
                foreach (var g in good.OrderByDescending(x => x.Value))
                    if (!pick.ContainsKey(g.Slot) && !pick.ContainsValue(g.Prayer)) pick[g.Slot] = g.Prayer;
                string text = string.Join(";", pick.Select(x => x.Key + "=" + x.Value));
                reply(text, pick.Count == 0
                    ? $"在{none.Target.Name}上没有祝祭明显优于不带祝祭"
                    : $"在{none.Target.Name}上针对{MetricName(goal)}最佳：" + string.Join("，", pick.Values.Select(v => ItemName(null, v))));
            },
        });
    }

    /// <summary>
    /// "chart.food": food for a fight with the gear worn now. With <paramref name="choose"/> off, only how much the food
    /// selected now gets eaten an hour. With it on, also each food you have that heals in a fight (combat bonus foods,
    /// and the three biggest plain heals), keeping the one that is clearly better on the goal with no more deaths, else
    /// the food as it is. Replies (food id or "" for as it is, eaten an hour with that food, words).
    /// </summary>
    public void AskFood(string targetKey, bool choose, Action<string, double, string> reply)
    {
        var tried = new List<string>();
        Enqueue(new Ask
        {
            What = "food " + targetKey,
            Plan = game =>
            {
                Refresh(game);
                Target? t = targetKey.Length > 0 ? Targets.FirstOrDefault(x => x.Key == targetKey) : CurrentTarget;
                if (t == null) return (null, new List<Setup>(), "没有这样的战斗");
                CombatEntity? combat = Chart.Targets.Combat(game);
                BankEntity? bank = game.Entities.GetAllObjects().OfType<BankEntity>().FirstOrDefault();
                if (combat == null || bank == null) return (null, new List<Setup>(), "没有可用的战斗");
                var setups = new List<Setup> { new Setup { Name = "保持现状", Unlimited = true } };
                if (choose)
                {
                    Item? now = combat.Food.SelectedFood?.Item;
                    var foods = new List<(Item Item, FoodCapability Food)>();
                    var seen = new HashSet<Item>();
                    foreach (var st in bank.Inventory.Stacks)
                        if (st.Quantity > 0 && st.Item != now && seen.Add(st.Item) && st.Item.Capabilities.TryGet<FoodCapability>(out FoodCapability? fc) && fc != null)
                            foods.Add((st.Item, fc));
                    var pick = foods.Where(f => f.Food.Bonuses != null && f.Food.Bonuses.Component == combat.Food)
                        .Concat(foods.Where(f => f.Food.Bonuses == null).OrderByDescending(f => f.Food.BaseHealing).Take(3));
                    foreach (var (item, _) in pick)
                    {
                        setups.Add(new Setup { Name = item.Id, Food = item.Id, Unlimited = true });
                        tried.Add(item.Id);
                    }
                }
                return (t, setups, "");
            },
            Reply = (results, why) =>
            {
                if (results == null || results.Count < 1 || results[0].Failed) { reply("", double.NaN, why.Length > 0 ? why : "无法模拟"); return; }
                FightResult asIs = results[0];
                Metric goal = Settings.Goal;
                string best = "";
                FightResult chosen = asIs;
                for (int i = 1; i < results.Count && i - 1 < tried.Count; i++)
                {
                    FightResult r = results[i];
                    if (r.Failed || r.SetupIncomplete || r.Total.Deaths > chosen.Total.Deaths) continue;
                    bool fewerDeaths = r.Total.Deaths < chosen.Total.Deaths;
                    Difference d = Difference.Of(chosen, r, goal);
                    if (fewerDeaths || d.Clear && d.Value > 0) { best = tried[i - 1]; chosen = r; }
                }
                double eaten = chosen.RateOf(Metric.Eaten).Value;
                reply(best, eaten, best.Length == 0
                    ? $"在{asIs.Target.Name}上每小时约吃 {eaten:N0} 个食物" + (tried.Count > 0 ? "，你拥有的其他食物没有明显更好的" : "")
                    : $"在{asIs.Target.Name}上针对{MetricName(goal)}最佳的是 {ItemName(null, best)}，每小时约吃 {eaten:N0} 个");
            },
        });
    }

    /// <summary>
    /// A dark area's light: how much it needs and how much you have now, or "" in a lit area. Each point short takes
    /// 5% off accuracy and evasion (all of it at 20 short).
    /// </summary>
    public static string DarknessText(Game game, Target t)
    {
        CombatEntity? combat = Chart.Targets.Combat(game);
        BaseCombatArea? area = combat?.Areas.ActiveAreas.Keys.FirstOrDefault(a => a.Id == t.Area);
        if (combat == null || area == null || area.Darkness <= 0) return "";
        var st = combat.Player.Stats;
        int need = Math.Max(0, (int)(area.Darkness * (1 + st.PercentDarkness.Total.Value) + st.FlatDarkness.Total.Value));
        int have = (int)st.FlatLight.Total.Value;
        return have >= need ? $"黑暗区域：需要 {need} 点光照，你有 {have} 点。"
            : $"黑暗区域：需要 {need} 点光照，你有 {have} 点：命中和闪避降低 {Math.Min(20, need - have) * 5}%。这里的战斗会受其影响；提灯、发光食物（最佳配装：食物）、光照类工具带物品和光辉祝祭都有帮助。";
    }

    /// <summary>
    /// "chart.rates": kills, XP and deaths an hour for a fight with the gear worn now. Target key "e:area/enemy" or
    /// "d:dungeon/"; "" = the current fight. Replies (kills/h, style XP/h, deaths/h, words) or NaNs and why.
    /// </summary>
    public void AskRates(string targetKey, Action<double, double, double, string> reply)
    {
        Enqueue(new Ask
        {
            What = "rates " + targetKey,
            Plan = game =>
            {
                Refresh(game);
                Target? t = targetKey.Length > 0 ? Targets.FirstOrDefault(x => x.Key == targetKey) : CurrentTarget;
                return t == null ? (null, new List<Setup>(), "没有这场战斗") : (t, new List<Setup> { new() }, "");
            },
            Reply = (results, why) =>
            {
                if (results is not { Count: 1 } || results[0].Failed) { reply(double.NaN, double.NaN, double.NaN, why.Length > 0 ? why : results?.FirstOrDefault()?.Note ?? "无法模拟"); return; }
                FightResult r = results[0];
                reply(r.RateOf(Metric.Kills).Value, r.RateOf(Metric.StyleXp).Value, r.RateOf(Metric.Deaths).Value, r.Safe ? "safe" : "risky");
            },
        });
    }

    // ---- words ----

    public static string ItemName(Game? g, string id) =>
        g != null && g.Data.TryGetObject<Item>(id, out Item? it) ? it.DisplayName.ToString() : (id.Contains(':') ? id[(id.IndexOf(':') + 1)..] : id);

    public static string MetricName(Metric m) => m switch
    {
        Metric.StyleXp => "风格经验",
        Metric.CombatXp => "战斗经验",
        Metric.Xp => "全部经验",
        Metric.Kills => "击杀",
        Metric.Gold => "金币",
        Metric.Profit => "利润",
        Metric.SlayerCoins => "屠杀者硬币",
        Metric.Deaths => "死亡",
        Metric.Runs => "通关",
        Metric.Eaten => "食物消耗",
        Metric.DamageTaken => "承受伤害",
        _ => m.ToString(),
    };

    /// <summary>Short column titles.</summary>
    public static string MetricShort(Metric m) => m switch
    {
        Metric.StyleXp => "风格经验/时",
        Metric.CombatXp => "战斗经验/时",
        Metric.Xp => "全部经验/时",
        Metric.Kills => "击杀/时",
        Metric.Gold => "金币/时",
        Metric.Profit => "利润/时",
        Metric.SlayerCoins => "屠杀者/时",
        Metric.Deaths => "死亡/时",
        Metric.Runs => "通关/时",
        Metric.Eaten => "食物/时",
        Metric.DamageTaken => "承伤/时",
        _ => m.ToString(),
    };

    public static string Num(double v)
    {
        double a = Math.Abs(v);
        if (a >= 1e8) return (v / 1e8).ToString("0.##") + "亿";
        if (a >= 1e4) return (v / 1e4).ToString("0.##") + "万";
        if (a >= 100) return v.ToString("N0");
        if (a >= 10) return v.ToString("0.#");
        return v.ToString("0.##");
    }

    public static string Duration(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds)) return "?";
        if (seconds < 60) return $"{seconds:0} 秒";
        if (seconds < 3600) return $"{seconds / 60:0} 分钟";
        if (seconds < 86400 * 2) return $"{seconds / 3600:0.#} 小时";
        return $"{seconds / 86400:0.#} 天";
    }
}
