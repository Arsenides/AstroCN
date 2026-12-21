using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.CombatFood;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Combat;
using GamesByMalcs.Melvor2.EventBus;
using MelvorModLoader;

namespace Astrolabe.Beacon;

public enum Kind { LevelUp, Pet, NewItem, LowFood, NoFood, BankFull, Idle, ShopBought, ShopUnlocked, Farming, Queue, RareDrop, MasteryRank, Away }

/// <summary>How one kind of alert is delivered.</summary>
public sealed class Rule
{
    public bool Show { get; set; } = true;      // a note on screen
    /// <summary>Sound to play: null = this alert's default, "" = none, "*skill" = the skill's own level-up sound,
    /// "res://..." = a game sound, "file:name.ogg" = one from mods\Beacon\sounds.</summary>
    public string? Chime { get; set; }
    public bool Flash { get; set; } = true;     // flash the taskbar when the game is in the background
    public double Volume { get; set; } = 1.0;   // share of the Beacon volume, 0 to 1
    public bool Discord { get; set; }           // post to the webhook
}

public sealed class Options
{
    public Dictionary<Kind, Rule> Rules { get; set; } = new();
    public int LowFood { get; set; } = 20;      // warn at this many of the selected food
    public int BankSlots { get; set; } = 5;     // warn when this many bank slots are left
    public int IdleSeconds { get; set; } = 60;  // warn after this long with nothing running
    public string Webhook { get; set; } = "";
    public double Volume { get; set; } = 0.8;   // Beacon's own volume, apart from the game's
    public bool EvenWhenMuted { get; set; } = true;   // heard even while the game mutes itself in the background

    public Rule Of(Kind k)
    {
        if (!Rules.TryGetValue(k, out Rule? r))
            // Course plays its own sound for queue alerts, so Beacon only shows them unless asked.
            Rules[k] = r = k == Kind.Queue ? new Rule { Chime = "", Flash = false } : new Rule { Discord = k is Kind.LevelUp or Kind.MasteryRank or Kind.Pet or Kind.Away };
        return r;
    }
}

public sealed record Alert(DateTime Time, Kind Kind, string Text, string Skill = "", bool Test = false);

/// <summary>Checks the game once a second and raises alerts. Each alert fires once until its condition clears.</summary>
public sealed class Watcher
{
    static readonly HttpClient s_http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public static readonly Dictionary<Kind, string> Names = new()
    {
        [Kind.LevelUp] = "技能升级",
        [Kind.Pet] = "发现宠物",
        [Kind.NewItem] = "物品首次进入你的仓库",
        [Kind.LowFood] = "战斗食物即将耗尽",
        [Kind.NoFood] = "战斗食物耗尽",
        [Kind.BankFull] = "仓库即将装满",
        [Kind.Idle] = "没有任何进行中的活动",
        [Kind.ShopBought] = "货舱按你的商店规则完成购买",
        [Kind.ShopUnlocked] = "有规则的商店购买已解锁",
        [Kind.Farming] = "农务或畜牧需要你（来自水手：无法支付自动化或修理费、收获时仓库已满、没有堆肥）",
        [Kind.Queue] = "航线完成队列、跳过步骤或暂停（适合离开时发送到 Discord）",
        [Kind.RareDrop] = "获得稀有掉落（来自航海日志：正在做的事每 40 次动作至多一次）",
        [Kind.MasteryRank] = "技能的精通等级达到新等级",
        [Kind.Away] = "离线归来：用一条提示汇总期间获得的等级、精通等级、宠物和新物品（而不是各发一条提醒）",
    };

    readonly string _folder;
    readonly Action<string> _log;
    readonly Dictionary<string, int> _levels = new();
    readonly Dictionary<string, string> _ranks = new();
    readonly HashSet<Kind> _active = new();     // conditions currently true (fire once until they clear)
    readonly System.Collections.Concurrent.ConcurrentQueue<string> _pets = new();
    HashSet<string> _seen = new();
    string _character = "";
    Game? _hooked;
    double _next, _idleSince = -1;
    bool _seenDirty, _away;

    public Options Options { get; private set; }
    public List<Alert> Recent { get; } = new();
    public event Action<Alert, Rule>? Raised;

    public Watcher(string folder, Action<string> log)
    {
        _folder = folder;
        _log = log;
        Options = Read<Options>(Path.Combine(folder, "options.json")) ?? new Options();
    }

    public void Tick(Game? game, double now)
    {
        if (game == null) { _character = ""; _idleSince = -1; return; }
        if (game.CharacterName != _character) Begin(game);
        Hook(game);
        // Catching up on time away: nothing is news yet. The first check after it sums up what came in (one "while you
        // were away" alert) instead of raising every level, rank, pet and new item on its own.
        if (GameAccess.IsComputingOffline) { _idleSince = -1; if (_levels.Count > 0) _away = true; return; }
        if (now < _next) return;
        _next = now + 1;

        List<string>? away = _away ? new() : null;
        _away = false;
        void Gained(Kind k, string text, string skill = "")
        {
            if (away != null) away.Add(text); else Raise(k, text, skill);
        }

        while (_pets.TryDequeue(out string? pet)) Gained(Kind.Pet, $"发现宠物：{pet}");

        // Level ups.
        foreach (GameEntity e in game.LeveledEntities.OfType<GameEntity>())
        {
            int lv = e.Components.Values.OfType<ExperienceComponent>().FirstOrDefault()?.Level ?? 0;
            if (_levels.TryGetValue(e.Id, out int was) && lv > was) Gained(Kind.LevelUp, $"{e.DisplayName} 升到了 {lv} 级", e.Id);
            _levels[e.Id] = lv;
        }

        // Mastery Guild ranks.
        foreach (GameEntity e in game.Entities.GetAllObjects())
        {
            if (e.Components.Values.OfType<MasteryGuildComponent>().FirstOrDefault() is not { } guild) continue;
            string rank = guild.CurrentRank?.Id ?? "";
            if (_ranks.TryGetValue(e.Id, out string? had) && had != rank && rank.Length > 0)
                Gained(Kind.MasteryRank, $"{e.DisplayName} 精通等级：{guild.CurrentRank!.DisplayName}", e.Id);
            _ranks[e.Id] = rank;
        }

        ActionComponent? running = game.ActionManager.ActiveActions.FirstOrDefault();
        ActionComponent? any = running ?? game.Entities.GetAllObjects().SelectMany(x => x.Components.Values).OfType<ActionComponent>().FirstOrDefault();

        // Items seen for the first time ever on this character.
        if (any != null)
        {
            bool first = _seen.Count == 0;
            var fresh = new List<string>();
            foreach (var st in any.Inventory.Stacks)
            {
                if (st.Quantity <= 0 || !_seen.Add(st.Item.Id)) continue;
                _seenDirty = true;
                if (first) continue;
                if (away != null) fresh.Add(st.Item.DisplayName.ToString());
                else Raise(Kind.NewItem, $"新物品：{st.Item.DisplayName}");
            }
            if (fresh.Count > 0) away!.Add(fresh.Count == 1 ? $"新物品：{fresh[0]}" : $"新物品 {fresh.Count} 种：{Few(fresh, 8)}");
            if (_seenDirty) { _seenDirty = false; Write(SeenFile, _seen); }

            // Bank space.
            int left = any.Inventory.MaxStacks - any.Inventory.StackCount;
            Condition(Kind.BankFull, any.Inventory.MaxStacks > 0 && left <= Options.BankSlots,
                left <= 0 ? "仓库已满" : $"仓库还剩 {left} 个空位");
        }

        if (away is { Count: > 0 }) Raise(Kind.Away, "离线期间：" + Few(away, 12, "；"));

        // Food, while fighting.
        if (running is CombatActionComponent && running.Entity.Components.Values.OfType<FoodComponent>().FirstOrDefault() is FoodComponent food)
        {
            int n = food.SelectedFood == null ? 0 : food.Inventory.GetQuantity(food.SelectedFood.Item);
            string what = food.SelectedFood?.Item.DisplayName.ToString() ?? "食物";
            Condition(Kind.NoFood, n <= 0, food.SelectedFood == null ? "战斗未选择食物" : $"{what} 已用完");
            Condition(Kind.LowFood, n > 0 && n <= Options.LowFood, $"只剩 {n} 个{what}");
        }
        else { _active.Remove(Kind.NoFood); _active.Remove(Kind.LowFood); }

        // Nothing running for a while.
        if (running != null) _idleSince = -1;
        else if (_idleSince < 0) _idleSince = now;
        Condition(Kind.Idle, _idleSince >= 0 && now - _idleSince >= Options.IdleSeconds, "你的角色当前没有进行任何活动");
    }

    // "a, b, c and 4 more"
    static string Few(List<string> parts, int max, string sep = ", ") =>
        parts.Count <= max ? string.Join(sep, parts) : string.Join(sep, parts.Take(max)) + $" 等另外 {parts.Count - max} 项";

    /// <summary>Raises once when the condition turns true; again only after it has cleared.</summary>
    void Condition(Kind k, bool on, string text)
    {
        if (!on) { _active.Remove(k); return; }
        if (_active.Add(k)) Raise(k, text);
    }

    void Raise(Kind k, string text, string skill = "", bool test = false)
    {
        var a = new Alert(DateTime.Now, k, text, skill, test);
        Recent.Insert(0, a);
        if (Recent.Count > 100) Recent.RemoveAt(Recent.Count - 1);
        Rule r = Options.Of(k);
        if (r.Discord) Post(text, k, Context());
        Raised?.Invoke(a, r);
    }

    static readonly Dictionary<Kind, (string Title, int Color)> s_look = new()
    {
        [Kind.LevelUp] = ("升级", 0x8FD46F),
        [Kind.Pet] = ("发现宠物", 0xC58CF0),
        [Kind.NewItem] = ("新物品", 0x8EC9EE),
        [Kind.LowFood] = ("食物即将耗尽", 0xF0C348),
        [Kind.NoFood] = ("食物耗尽", 0xEC7F6C),
        [Kind.BankFull] = ("仓库即将装满", 0xF0C348),
        [Kind.Idle] = ("没有进行任何活动", 0xA7A49B),
        [Kind.ShopBought] = ("从商店购买", 0x8FD46F),
        [Kind.ShopUnlocked] = ("商店购买解锁", 0x8EC9EE),
        [Kind.Farming] = ("农务或畜牧需要你", 0xF0C348),
        [Kind.Queue] = ("航线", 0x8EC9EE),
        [Kind.RareDrop] = ("稀有掉落", 0xC58CF0),
        [Kind.MasteryRank] = ("精通等级", 0xE0B252),
        [Kind.Away] = ("离线期间", 0x8FD46F),
    };

    /// <summary>What the character is up to, for the Discord post.</summary>
    List<object> Context()
    {
        var fields = new List<object>();
        Game? game = _hooked;
        if (game == null) return fields;
        try
        {
            ActionComponent? running = game.ActionManager.ActiveActions.FirstOrDefault();
            fields.Add(new { name = "正在做", value = running == null ? "无" : running.Entity.DisplayName.ToString(), inline = true });
            ActionComponent? any = running ?? game.Entities.GetAllObjects().SelectMany(x => x.Components.Values).OfType<ActionComponent>().FirstOrDefault();
            if (any != null && any.Inventory.MaxStacks > 0)
                fields.Add(new { name = "仓库", value = $"{any.Inventory.StackCount} / {any.Inventory.MaxStacks}", inline = true });
            int total = game.LeveledEntities.OfType<GameEntity>().Sum(e => e.Components.Values.OfType<ExperienceComponent>().FirstOrDefault()?.Level ?? 0);
            fields.Add(new { name = "总等级", value = total.ToString("N0"), inline = true });
        }
        catch { }
        return fields;
    }

    /// <summary>Posts to the Discord webhook, if one is set: an embed coloured by the kind of alert, with what the
    /// character is doing. Runs in the background; failures go to the log.</summary>
    public void Post(string text, Kind? kind = null, List<object>? fields = null)
    {
        string url = Options.Webhook.Trim();
        if (!url.StartsWith("https://")) return;
        var (title, color) = kind is Kind k && s_look.TryGetValue(k, out var look) ? look : ("星盘信标", 0x2F8F9D);
        var embed = new
        {
            author = new { name = _character.Length > 0 ? _character : "Melvor Idle 2" },
            title,
            description = text,
            color,
            fields = fields ?? new List<object>(),
            footer = new { text = "星盘信标" },
            timestamp = DateTime.UtcNow.ToString("o"),
        };
        string body = JsonSerializer.Serialize(new { embeds = new[] { embed } });
        Task.Run(async () =>
        {
            try
            {
                using var res = await s_http.PostAsync(url, new StringContent(body, Encoding.UTF8, "application/json"));
                if (!res.IsSuccessStatusCode) _log($"Discord 返回状态码 {(int)res.StatusCode}");
            }
            catch (Exception e) { _log("Discord：" + e.Message); }
        });
    }

    /// <summary>An alert another mod asked for (Hold's shop alerts), sent over the mod message bus.</summary>
    public void FromMod(Kind k, string text)
    {
        if (_character.Length == 0 || GameAccess.IsComputingOffline) return;
        Raise(k, text);
    }

    public void Test(Kind k, string skill = "") => Raise(k, "测试：" + Names[k], skill, test: true);

    void Begin(Game game)
    {
        _character = game.CharacterName;
        _levels.Clear();
        _ranks.Clear();
        _active.Clear();
        _idleSince = -1;
        _seen = Read<HashSet<string>>(SeenFile) ?? new();
        // Levels and ranks as the save loaded them, so the catch-up on time away that follows a load is summed up too.
        try
        {
            foreach (GameEntity e in game.LeveledEntities.OfType<GameEntity>())
                _levels[e.Id] = e.Components.Values.OfType<ExperienceComponent>().FirstOrDefault()?.Level ?? 0;
            foreach (GameEntity e in game.Entities.GetAllObjects())
                if (e.Components.Values.OfType<MasteryGuildComponent>().FirstOrDefault() is { } guild)
                    _ranks[e.Id] = guild.CurrentRank?.Id ?? "";
        }
        catch (Exception x) { _log("加载时无法读取等级：" + x.Message); }
    }

    void Hook(Game game)
    {
        if (_hooked == game) return;
        _hooked = game;
        try
        {
            var bus = typeof(Game).GetProperty("EventBus", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance)?.GetValue(game) as GameEventBus;
            // May be raised on the offline thread: queue it, report it on the next check.
            bus?.PetUnlocked.Subscribe((_, e) => _pets.Enqueue(e.ActivePet.Pet.DisplayName.ToString()));
        }
        catch (Exception e) { _log("宠物提醒不可用：" + e.Message); }
    }

    string SeenFile
    {
        get
        {
            string name = _character;
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return Path.Combine(_folder, "seen", name + ".json");
        }
    }

    public void SaveOptions() => Write(Path.Combine(_folder, "options.json"), Options);

    void Write<T>(string file, T value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(value));
        }
        catch (Exception e) { _log("无法保存：" + e.Message); }
    }

    static T? Read<T>(string file) where T : class
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<T>(File.ReadAllText(file)) : null; }
        catch { return null; }
    }
}
