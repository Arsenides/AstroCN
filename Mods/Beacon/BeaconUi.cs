using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using Godot;
using MelvorModLoader;
using Astrolabe.UI;

namespace Astrolabe.Beacon;

/// <summary>Short notes at the top of the screen (each fades after a few seconds; click to dismiss), sounds and taskbar flashes.</summary>
sealed class Toasts
{
    readonly VBoxContainer _box;
    public Sounds Sounds { get; }

    public Toasts(string modFolder)
    {
        // Alerts follow the Mods menu's window size, like the mod windows.
        var layer = new CanvasLayer { Layer = 56, Name = "BeaconToasts", Scale = Vector2.One * WindowPrefs.Scale };
        WindowPrefs.ScaleChanged += () => { if (GodotObject.IsInstanceValid(layer)) { layer.Scale = Vector2.One * WindowPrefs.Scale; Place(); } };
        _box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _box.AddThemeConstantOverride("separation", 4);
        layer.AddChild(_box);
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(layer);
        Sounds = new Sounds(modFolder, layer);
    }

    public static string DefaultChime(Kind k, Sounds sounds)
    {
        if (k == Kind.LevelUp) return Sounds.SkillOwn;
        // Different game sounds for different alerts, so they can be told apart by ear.
        var game = sounds.All().Where(c => c.Id.StartsWith("res://")).ToList();
        var plain = game.Where(c => !c.Id.Contains("SkillLevelUps")).ToList();
        var pool = plain.Count >= 4 ? plain : game;
        return pool.Count == 0 ? Sounds.None : pool[((int)k - 1 + pool.Count) % pool.Count].Id;
    }

    public void Show(Alert a, Rule r, Options o, Game? game)
    {
        if (r.Show)
        {
            var card = new PanelContainer { Theme = Kit.Theme, ThemeTypeVariation = "Card", MouseFilter = Control.MouseFilterEnum.Stop };
            card.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
            card.TooltipText = "点击关闭";
            Color c = a.Kind is Kind.LevelUp or Kind.MasteryRank or Kind.Pet or Kind.NewItem or Kind.Away ? Kit.Good : Kit.Gold;
            var label = Kit.Label(a.Text, c, 15);
            label.MouseFilter = Control.MouseFilterEnum.Ignore;
            card.AddChild(label);
            card.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true }) card.QueueFree(); };
            _box.AddChild(card);
            // Remove right away: QueueFree only takes effect next frame, so counting children after it would never drop.
            while (_box.GetChildCount() > 4)
            {
                Node old = _box.GetChild(0);
                _box.RemoveChild(old);
                old.QueueFree();
            }
            card.GetTree().CreateTimer(8).Timeout += () => { if (GodotObject.IsInstanceValid(card)) card.QueueFree(); };
            Callable.From(Place).CallDeferred();
        }
        try
        {
            string chime = r.Chime ?? DefaultChime(a.Kind, Sounds);
            AudioStream? skill = SkillSound(game, a.Skill);
            // A real level up with the skill's own sound: while the game is focused and not muted it plays that itself.
            int master = AudioServer.GetBusIndex("Master");
            bool gameHeard = DisplayServer.WindowIsFocused() && master >= 0 && !AudioServer.IsBusMute(master);
            if (!(chime == Sounds.SkillOwn && !a.Test && gameHeard)) Sounds.Play(chime, skill, o.Volume * r.Volume, o.EvenWhenMuted);
            if (r.Flash && !DisplayServer.WindowIsFocused()) DisplayServer.WindowRequestAttention();
        }
        catch { }
    }

    static AudioStream? SkillSound(Game? game, string id)
    {
        if (game == null) return null;
        var skills = game.LeveledEntities;
        var hit = id.Length > 0 ? skills.FirstOrDefault(e => e is GamesByMalcs.Melvor2.Entities.GameEntity g && g.Id == id) : null;
        return (hit ?? skills.FirstOrDefault())?.LevelUpNotificationSound;
    }

    // Top centre, under the game's top bar.
    void Place()
    {
        _box.ResetSize();
        Vector2 screen = _box.GetViewportRect().Size / WindowPrefs.Scale;
        _box.Position = new Vector2((screen.X - _box.Size.X) / 2, 96 / WindowPrefs.Scale);
    }
}

/// <summary>
/// F8, in four sections picked on the left: Alerts (which alerts, and where each one shows), Sound (each alert's
/// sound and volume), Discord (the webhook) and Recent (what Beacon told you, by day).
/// </summary>
sealed class BeaconWindow
{
    readonly Watcher _w;
    readonly Toasts _toasts;
    readonly KitWindow _win;
    readonly Tree _recent;
    readonly Dictionary<string, bool> _recentOpen = new();
    readonly List<(Kind Kind, OptionButton Pick)> _picks = new();
    readonly List<CheckBox> _discordChecks = new();
    readonly Label _discordOff;
    readonly Button[] _nav = new Button[4];
    readonly VBoxContainer[] _pages = new VBoxContainer[4];
    static readonly string[] s_pages = { "提醒", "声音", "Discord", "最近" };
    int _page;

    /// <summary>Alerts in groups, so the list reads in parts.</summary>
    static readonly (string Name, Kind[] Kinds)[] s_groups =
    {
        ("技能与掉落", new[] { Kind.LevelUp, Kind.MasteryRank, Kind.Pet, Kind.NewItem, Kind.RareDrop, Kind.Away }),
        ("战斗与食物", new[] { Kind.LowFood, Kind.NoFood }),
        ("仓库与商店", new[] { Kind.BankFull, Kind.ShopBought, Kind.ShopUnlocked }),
        ("角色与其他模组", new[] { Kind.Idle, Kind.Farming, Kind.Queue }),
    };

    /// <summary>Short names for the rows; the long ones (Watcher.Names) are the tooltips and the test notes.</summary>
    static readonly Dictionary<Kind, string> s_short = new()
    {
        [Kind.LevelUp] = "技能升级",
        [Kind.MasteryRank] = "精通等级提升",
        [Kind.Pet] = "发现宠物",
        [Kind.NewItem] = "新物品进入仓库",
        [Kind.RareDrop] = "获得稀有掉落",
        [Kind.Away] = "离线归来摘要",
        [Kind.LowFood] = "战斗食物即将耗尽",
        [Kind.NoFood] = "战斗食物耗尽",
        [Kind.BankFull] = "仓库即将装满",
        [Kind.ShopBought] = "货舱按商店规则购买",
        [Kind.ShopUnlocked] = "有规则的商店购买已解锁",
        [Kind.Idle] = "没有任何进行中的活动",
        [Kind.Farming] = "农务或畜牧需要你",
        [Kind.Queue] = "航线完成、跳过或暂停",
    };

    const int NameWidth = 330;

    public BeaconWindow(Watcher w, Toasts toasts)
    {
        _w = w;
        _toasts = toasts;
        _win = new KitWindow("Beacon", "在需要你时提醒你", new Vector2(980, 0));
        _win.SetPage("section0");   // each tab has its own size
        _win.SetHelp(Help.Text);

        var card = new PanelContainer { ThemeTypeVariation = "Card" };
        var split = new HBoxContainer();
        split.AddThemeConstantOverride("separation", 18);
        card.AddChild(split);
        _win.Body.AddChild(card);
        var nav = new VBoxContainer { CustomMinimumSize = new Vector2(150, 0) };
        split.AddChild(nav);
        var pages = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        split.AddChild(pages);
        for (int i = 0; i < s_pages.Length; i++)
        {
            int at = i;
            _nav[i] = Kit.Btn(s_pages[i], () => ShowPage(at));
            _nav[i].ThemeTypeVariation = "Tab";
            _nav[i].ToggleMode = true;
            _nav[i].Alignment = HorizontalAlignment.Left;
            _nav[i].SetPressedNoSignal(i == 0);
            nav.AddChild(_nav[i]);
            _pages[i] = new VBoxContainer { Visible = i == 0, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            _pages[i].AddThemeConstantOverride("separation", 8);
            pages.AddChild(_pages[i]);
        }

        // ---- alerts: where each one shows ----
        VBoxContainer alerts = _pages[0];
        _discordOff = Kit.Label("未添加 Webhook 前 Discord 处于关闭状态（见「Discord」页）。", Kit.Gold, 12);
        alerts.AddChild(_discordOff);
        Control? firstGrid = null, threshold = null;
        foreach (var (name, kinds) in s_groups)
        {
            alerts.AddChild(Kit.Label(name, Kit.Parchment, 15, "Heading"));
            var grid = new GridContainer { Columns = 6 };
            grid.AddThemeConstantOverride("h_separation", 14);
            if (firstGrid == null)
            {
                foreach (var (h, tip) in new[] { ("", ""), ("屏幕提示", "在屏幕顶部显示一条提示"), ("任务栏", "当你在其他窗口时，闪烁游戏的任务栏按钮"),
                             ("Discord", "发布到你的 Discord 频道"), ("触发于", "何时触发"), ("", "") })
                {
                    var l = Kit.Label(h, Kit.Dim, 12);
                    l.TooltipText = tip;
                    l.MouseFilter = Control.MouseFilterEnum.Pass;
                    grid.AddChild(l);
                }
                firstGrid = grid;
            }
            foreach (Kind k in kinds)
            {
                Rule r = w.Options.Of(k);
                Kind kind = k;
                var label = Kit.Label(s_short[k], null, 13);
                label.CustomMinimumSize = new Vector2(NameWidth, 0);
                label.TooltipText = Watcher.Names[k];
                label.MouseFilter = Control.MouseFilterEnum.Pass;
                grid.AddChild(label);
                grid.AddChild(Cell(Check(r.Show, v => r.Show = v), 80));
                grid.AddChild(Cell(Check(r.Flash, v => r.Flash = v), 70));
                CheckBox dc = Check(r.Discord, v => r.Discord = v);
                _discordChecks.Add(dc);
                grid.AddChild(Cell(dc, 70));
                Control at = k switch
                {
                    Kind.LowFood => Spin(w.Options.LowFood, 1, 10000, "个剩余", v => w.Options.LowFood = v),
                    Kind.BankFull => Spin(w.Options.BankSlots, 0, 100, "格剩余", v => w.Options.BankSlots = v),
                    Kind.Idle => Spin(w.Options.IdleSeconds, 10, 3600, "秒", v => w.Options.IdleSeconds = v),
                    _ => new Control(),
                };
                at.CustomMinimumSize = new Vector2(140, at.CustomMinimumSize.Y);
                if (k == Kind.LowFood) threshold = at;
                grid.AddChild(at);
                grid.AddChild(WithTip(Kit.Btn("发送测试", () => _w.Test(kind)), "像真的发生一样显示、播放、闪烁并发布此提醒"));
            }
            alerts.AddChild(grid);
        }

        // ---- sound: each alert's sound and its share of the volume ----
        VBoxContainer sound = _pages[1];
        var vol = new HSlider { MinValue = 0, MaxValue = 100, Step = 1, Value = w.Options.Volume * 100, CustomMinimumSize = new Vector2(220, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        var volText = Kit.Label($"{w.Options.Volume * 100:0}%", null, 13);
        vol.ValueChanged += v => { _w.Options.Volume = v / 100; volText.Text = $"{v:0}%"; _w.SaveOptions(); };
        vol.DragEnded += _ => Preview(Kind.Pet);
        var volRow = Kit.Row(Kit.Label("信标音量", null, 13), vol, volText);
        sound.AddChild(Kit.WithHint(volRow, "信标自己的音量，独立于游戏的声音设置。下方每条提醒的滑块是它的占比。"));
        sound.AddChild(Kit.WithHint(Kit.Check("游戏在后台静音时仍播放提醒音效", w.Options.EvenWhenMuted, v => { _w.Options.EvenWhenMuted = v; _w.SaveOptions(); }),
            "只播放信标的声音；游戏仍保持静音。"));
        sound.AddChild(Kit.Label("每条提醒", Kit.Parchment, 15, "Heading"));
        var sgrid = new GridContainer { Columns = 4 };
        sgrid.AddThemeConstantOverride("h_separation", 12);
        foreach (var (_, kinds) in s_groups)
            foreach (Kind k in kinds)
            {
                Rule r = w.Options.Of(k);
                Kind kind = k;
                var label = Kit.Label(s_short[k], null, 13);
                label.CustomMinimumSize = new Vector2(NameWidth - 60, 0);
                sgrid.AddChild(label);
                var pick = new OptionButton { CustomMinimumSize = new Vector2(250, 0), FitToLongestItem = false };
                pick.ItemSelected += i => { r.Chime = pick.GetItemMetadata((int)i).AsString(); _w.SaveOptions(); Preview(kind); };
                // Hovering a sound in the open list plays it.
                pick.GetPopup().IdFocused += id =>
                {
                    int i = pick.GetItemIndex((int)id);
                    if (i >= 0 && !pick.IsItemSeparator(i)) PlayId(kind, pick.GetItemMetadata(i).AsString());
                };
                _picks.Add((k, pick));
                sgrid.AddChild(pick);
                sgrid.AddChild(WithTip(Kit.Btn("播放", () => Preview(kind)), "以该提醒的音量播放它的音效"));
                var rv = new HSlider { MinValue = 0, MaxValue = 100, Step = 5, Value = r.Volume * 100, CustomMinimumSize = new Vector2(120, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                rv.TooltipText = $"信标音量的 {r.Volume * 100:0}%";
                rv.ValueChanged += v => { r.Volume = v / 100; rv.TooltipText = $"信标音量的 {v:0}%"; _w.SaveOptions(); };
                rv.DragEnded += _ => Preview(kind);
                sgrid.AddChild(rv);
            }
        sound.AddChild(sgrid);
        var find = Kit.Btn("查找新音效", () => { _toasts.Sounds.Rescan(); FillPicks(); });
        sound.AddChild(Kit.WithHint(Kit.Row(find), "添加自己的音效：把 .ogg、.wav 或 .mp3 文件放进 mods\\Beacon\\sounds，然后点「查找新音效」。在列表里悬停某个音效即可试听。"));

        // ---- discord ----
        VBoxContainer discord = _pages[2];
        var hook = new LineEdit { Text = w.Options.Webhook, PlaceholderText = "Webhook URL（服务器设置 > 整合 > Webhook > 复制 URL）", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Secret = true };
        hook.TextChanged += t => { _w.Options.Webhook = t.Trim(); _w.SaveOptions(); RefreshDiscord(); };
        discord.AddChild(Kit.Row(hook, Kit.Btn("发送测试消息", () => _w.Post("来自星盘信标的测试"))));
        discord.AddChild(Kit.Hint("在「提醒」页勾选了 Discord 的提醒会发布到该频道。URL 仅保存在本机 mods\\Beacon\\options.json 中。", 700));

        // ---- recent ----
        VBoxContainer recent = _pages[3];
        _recent = new Tree { Columns = 2, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, CustomMinimumSize = new Vector2(0, 120) };
        _recent.SetColumnExpand(0, false);
        _recent.SetColumnCustomMinimumWidth(0, 90);
        Kit.FoldDays(_recent, _recentOpen);
        recent.AddChild(Kit.Hint("信标最近告诉你的内容，最新的在前。每天可折叠：点击即可展开。", 700));
        recent.AddChild(_recent);

        _win.Opened += () => { FillPicks(); Refresh(); RefreshDiscord(); };
        _w.Raised += (_, _) => { if (_win.Visible) Refresh(); };
        _win.SetTour(
            new TourStep("信标的作用", "信标会在游戏需要你时提醒你：升级、发现宠物、食物快没了、仓库快满了、角色闲着什么都没做、航线跑完队列、获得稀有掉落。"),
            new TourStep("分页", "左侧分四页：[b]提醒[/b]（有哪些提醒、各自在哪里显示）、[b]声音[/b]、[b]Discord[/b] 和 [b]最近[/b]。", () => nav, () => ShowPage(0)),
            new TourStep("每条提醒", "勾选 [b]屏幕提示[/b] 会在顶部显示一条提示，勾选 [b]任务栏[/b] 会在你切到其他窗口时闪烁游戏按钮，勾选 [b]Discord[/b] 会发布出去。把鼠标悬停在提醒名称上可查看具体的触发条件。", () => firstGrid, () => ShowPage(0)),
            new TourStep("阈值与测试", "[b]触发于[/b] 设置部分提醒何时触发：剩余多少食物、剩多少仓库空位、空闲多久。[b]发送测试[/b] 会立刻触发一次，让你看到并听到效果。", () => threshold, () => ShowPage(0)),
            new TourStep("声音", "先是信标自己的音量，然后是每条提醒的音效及其音量占比。在列表里悬停音效即可试听；[b]播放[/b] 播放在下拉框中选中的那个。", () => sgrid, () => ShowPage(1)),
            new TourStep("Discord", "粘贴频道 Webhook URL，就能在手机上收到提醒。它只保存在本机。", () => hook, () => ShowPage(2)),
            new TourStep("最近提醒", "信标最近告诉你的内容，按天分组。", () => _recent, () => ShowPage(3)));
    }

    void ShowPage(int at)
    {
        _page = at;
        _win.SetPage("section" + at);
        for (int i = 0; i < _pages.Length; i++)
        {
            _pages[i].Visible = i == at;
            _nav[i].SetPressedNoSignal(i == at);
        }
        if (at == 3) Refresh();
    }

    static Control Cell(Control c, int width)
    {
        var box = new CenterContainer { CustomMinimumSize = new Vector2(width, 0) };
        box.AddChild(c);
        return box;
    }

    CheckBox Check(bool on, Action<bool> set)
    {
        var c = new CheckBox { ButtonPressed = on, FocusMode = Control.FocusModeEnum.None };
        c.Toggled += v => { set(v); _w.SaveOptions(); };
        return c;
    }

    SpinBox Spin(int value, int min, int max, string suffix, Action<int> set)
    {
        var s = Kit.Spin(new SpinBox { MinValue = min, MaxValue = max, Value = value, Format = Kit.SpinText(suffix: suffix), CustomMinimumSize = new Vector2(140, 0) });
        s.ValueChanged += v => { set((int)v); _w.SaveOptions(); };
        return s;
    }

    static T WithTip<T>(T c, string tip) where T : Control { c.TooltipText = tip; return c; }

    /// <summary>Discord ticks only mean something with a webhook: dim them until there is one.</summary>
    void RefreshDiscord()
    {
        bool on = _w.Options.Webhook.Length > 0;
        _discordOff.Visible = !on;
        foreach (CheckBox c in _discordChecks)
        {
            c.Disabled = !on;
            c.TooltipText = on ? "将此提醒发布到你的 Discord 频道" : "请先在「Discord」页添加 Webhook";
        }
    }

    void Preview(Kind k)
    {
        Rule r = _w.Options.Of(k);
        PlayId(k, r.Chime ?? Toasts.DefaultChime(k, _toasts.Sounds));
    }

    void PlayId(Kind k, string id)
    {
        Game? game = KitGame.Current;
        AudioStream? skill = game?.LeveledEntities.FirstOrDefault()?.LevelUpNotificationSound;
        _toasts.Sounds.Play(id, skill, _w.Options.Volume * _w.Options.Of(k).Volume, false);
    }

    void FillPicks()
    {
        var all = _toasts.Sounds.All();
        foreach (var (k, pick) in _picks)
        {
            Rule r = _w.Options.Of(k);
            string current = r.Chime ?? Toasts.DefaultChime(k, _toasts.Sounds);
            pick.Clear();
            void Add(string text, string id) { pick.AddItem(text); pick.SetItemMetadata(pick.ItemCount - 1, id); if (id == current) pick.Select(pick.ItemCount - 1); }
            Add("无声音", Sounds.None);
            if (k == Kind.LevelUp) Add("技能自带的升级音效", Sounds.SkillOwn);
            string group = "";
            foreach (Sounds.Choice c in all)
            {
                if (c.Group != group) { group = c.Group; pick.AddSeparator(group); }
                Add(c.Name, c.Id);
            }
            pick.TooltipText = _toasts.Sounds.NameOf(current);
        }
    }

    void Refresh()
    {
        _recent.Clear();
        TreeItem root = _recent.CreateItem();
        foreach (var day in _w.Recent.GroupBy(a => a.Time.Date))
        {
            TreeItem d = Kit.Day(_recent, root, day.Key, $"{day.Count()} 条提醒", _recentOpen, col: 1);
            foreach (Alert a in day)
            {
                TreeItem t = _recent.CreateItem(d);
                t.SetText(0, a.Time.ToString("HH:mm"));
                t.SetCustomColor(0, Kit.Dim);
                t.SetText(1, a.Text);
                t.SetTooltipText(1, a.Text);
            }
        }
        if (_w.Recent.Count == 0)
        {
            TreeItem t = _recent.CreateItem(root);
            t.SetText(1, "暂无内容。提醒会在发生时显示在这里；在「提醒」页点「发送测试」可添加一条。");
            t.SetCustomColor(1, Kit.Dim);
        }
        Kit.FitRows(_recent, 120, 460);
    }

    public void Toggle() => _win.Toggle();
    public void SetKeyLabel(string key) => _win.CloseText = key.Length > 0 ? $"关闭 ({key})" : "关闭";
}
