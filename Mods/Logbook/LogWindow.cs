using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities;
using Godot;
using MelvorModLoader;
using Astrolabe.UI;

namespace Astrolabe.Logbook;

/// <summary>F7: this session's XP, items and currencies, notable drops, past sessions, options.</summary>
sealed class LogWindow
{
    static readonly string[] s_tabs = { "本次会话", "值得注意的掉落", "运气", "往期会话", "选项" };
    // Saved window sizes per tab keep their old names, so adding Luck didn't shift them.
    static readonly string[] s_pages = { "tab0", "tab1", "luck", "tab2", "tab3" };
    const int LuckTab = 2, PastTab = 3, OptionsTab = 4;

    readonly Tracker _t;
    readonly KitWindow _win;
    readonly Button[] _tabButtons = new Button[5];
    readonly Control[] _panels = new Control[5];
    int _tab;

    readonly Label _head, _money, _away;
    readonly Tree _skills, _items, _drops, _luck;
    readonly Label _luckHead;
    readonly CheckBox _rareOnly, _panelOn;
    readonly Tree _pastList;
    readonly Label _pastText;
    readonly Dictionary<string, bool> _pastOpen = new();
    Session? _pastShown;
    List<Session> _past = new();
    double _next;

    public LogWindow(Tracker t)
    {
        _t = t;
        _win = new KitWindow("Logbook", "获得了什么，以及速度多快", new Vector2(940, 0));
        _win.SetPage("tab0");   // each tab has its own size
        _win.SetHelp(Help.Text);
        Button restart = Kit.Btn("开始新会话", () => _t.Restart());
        restart.TooltipText = "结束本次会话（归入往期会话），并从现在开始重新统计";
        _win.HeaderExtras.AddChild(restart);

        var tabRow = new HBoxContainer();
        for (int i = 0; i < s_tabs.Length; i++)
        {
            int at = i;
            _tabButtons[i] = Kit.Btn(s_tabs[i], () => Show(at));
            _tabButtons[i].ThemeTypeVariation = "Tab";
            _tabButtons[i].ToggleMode = true;
            tabRow.AddChild(_tabButtons[i]);
        }
        _win.Body.AddChild(tabRow);

        // ---- this session ----
        var now = Panel(0);
        _head = Kit.Label("", null, 14);
        now.AddChild(_head);
        _money = Wrapped("");
        now.AddChild(_money);
        _skills = Table(new[] { "技能", "获得经验", "每小时经验", "等级", "距下一级", "次数" }, new[] { 200, 110, 110, 90, 120, 100 }, 90);
        now.AddChild(_skills);
        // Net: what came in less what was used (wheat into the mill, logs into the fire), so one column says it.
        _items = Table(new[] { "物品", "净变化", "每小时", "每小时价值" }, new[] { 300, 120, 110, 140 }, 90);
        now.AddChild(_items);
        _away = Wrapped("");
        now.AddChild(_away);

        // ---- notable drops ----
        var drops = Panel(1);
        _rareOnly = Kit.Check("仅显示稀有掉落", false, on => { _t.SetOption(o => o.RareOnly = on); Refresh(); },
            "取消勾选可同时列出本次会话首次获得的物品");
        drops.AddChild(Kit.Row(_rareOnly, Kit.Spacer(),
            Kit.Label("稀有：按游戏自身概率，你当时所做之事为 1/200 或更低，或开启箱子/鸟巢时概率 ≤2.5%，采用游戏自带的稀有度颜色。首次：本次会话之前未获得过。", null, 12, "Dim")));
        _drops = Table(new[] { "时间", "物品", "数量", "原因" }, new[] { 120, 300, 90, 330 }, 430);
        drops.AddChild(_drops);

        // ---- luck ----
        var luck = Panel(LuckTab);
        _luckHead = Kit.Label("", null, 14);
        luck.AddChild(_luckHead);
        luck.AddChild(Wrapped("每次触发概率不超过 2.5% 的掉落（游戏中显示为稀有、非常稀有或传说颜色），以及扒窃目标的稀有战利品："
            + "共触发多少次（每次动作、击杀或开启容器计一次）、实际出了几个、按游戏基础概率应出几个，"
            + "以及距离上一个已经过了多久。提高掉落概率的加成会让人显得比实际更幸运。"));
        _luck = Table(new[] { "物品", "来源", "概率", "已出", "期望", "距上一个" }, new[] { 230, 190, 150, 60, 80, 230 }, 380);
        luck.AddChild(_luck);

        // ---- past sessions ----
        var past = Panel(PastTab);
        _pastList = new Tree { Columns = 2, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, CustomMinimumSize = new Vector2(360, 430) };
        _pastList.SetColumnExpand(0, false);
        _pastList.SetColumnCustomMinimumWidth(0, 70);
        Kit.FoldDays(_pastList, _pastOpen);
        _pastList.ItemSelected += () =>
        {
            TreeItem? it = _pastList.GetSelected();
            if (it != null && it.GetMetadata(0).VariantType == Variant.Type.Int) ShowPast(it.GetMetadata(0).AsInt32());
        };
        _pastText = Wrapped("选择一次会话查看。");
        _pastText.CustomMinimumSize = new Vector2(520, 0);
        _pastText.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        past.AddChild(Kit.Row(_pastList, _pastText));

        // ---- options ----
        var opts = Panel(OptionsTab);
        _panelOn = Kit.Check("显示每小时经验与金币的小面板", false, on => _t.SetOption(o => o.Panel = on));
        opts.AddChild(Kit.WithHint(_panelOn, "可拖到任意位置；点「–」折叠，点击面板打开航海日志。"));
        opts.AddChild(Kit.Indent(Kit.Row(Kit.Btn("将面板放回初始位置", () => _t.SetOption(o => { o.PanelX = o.PanelY = o.PanelFx = o.PanelFy = -1; o.PanelMin = false; }))), 28));
        opts.AddChild(Wrapped("载入角色时开始一次会话，关闭游戏或点击「开始新会话」时结束。"
            + "最近 60 次会话保存在「往期会话」中。游戏追赶离线时间的耗时不计入每小时速率，"
            + "会单独显示为「上次离线」。"));

        _win.Opened += () => { Show(_tab); Refresh(); };
        // Tick refreshes every 2 seconds; tables update in place, so scrolling and selection stay put.

        _win.SetTours(
            ("基础（从这里开始）", new[]
            {
                new TourStep("航海日志的作用", "航海日志统计你游玩期间获得的一切：经验、物品、金币和掉落，并给出每小时速率。载入角色后开始统计。每个标签页在 [b]导览[/b] 中都有各自的讲解。"),
                new TourStep("本次会话", "到目前为止的每小时经验与金币，以及离线期间获得的收益。", () => _head, () => Show(0)),
                new TourStep("新会话", "从现在开始重新统计，方便对比不同活动。旧会话会移入往期会话。", () => restart, () => Show(0)),
            }),
            ("本次会话", new[]
            {
                new TourStep("金币", "获得的（与花费的）金币及其他货币，以及所得物品按售价折算的价值，均为每小时数值。", () => _money, () => Show(0)),
                new TourStep("技能", "获得的经验、最近 10 分钟的每小时经验（悬停查看整个会话的速率）、等级，以及按当前速度距下一级还需多久。", () => _skills, () => Show(0)),
                new TourStep("物品", "获得量减去使用量、每小时速率及其价值。红色表示用掉的比获得的多。", () => _items, () => Show(0)),
                new TourStep("离线时间", "游戏追赶离线时间期间获得的收益，不计入每小时速率。", () => _away, () => Show(0)),
            }),
            ("值得注意的掉落", new[]
            {
                new TourStep("值得注意的掉落", "稀有掉落：按游戏自身掉率，你当时所做之事为 1/200 或更低，或来自扒窃目标的稀有战利品，以及开启箱子或鸟巢时游戏标为稀有及以上的物品。取消勾选「仅显示稀有掉落」可同时看到本次会话首次获得的物品。信标可以就稀有掉落发出提示音。", () => _drops, () => Show(1)),
            }),
            ("运气", new[]
            {
                new TourStep("运气", "你的稀有掉落与按游戏概率应得的数量对比，以及空窗期：距每个物品上次出现已经过了多少次动作、击杀或开启。", () => _luck, () => Show(LuckTab)),
            }),
            ("往期会话", new[]
            {
                new TourStep("按天分组的会话", "最近 60 次会话，跨游戏运行保留，按天分组可折叠（点击展开）。每天那行显示当日总经验。", () => _pastList, () => Show(PastTab)),
                new TourStep("单次会话的收益", "最新一次会自动打开；点击其他会话可查看其经验、金币、获得最多的物品和稀有掉落。", () => _pastText, () => Show(PastTab)),
            }),
            ("选项", new[]
            {
                new TourStep("经验面板", "游玩时显示每小时经验与金币的小面板。可拖到任意位置；按钮可将其放回。", () => _panelOn, () => Show(OptionsTab)),
            }));
    }

    public void Toggle() => _win.Toggle();
    public void SetKeyLabel(string key) => _win.CloseText = key.Length > 0 ? $"关闭 ({key})" : "关闭";

    VBoxContainer Panel(int index)
    {
        var card = new PanelContainer { ThemeTypeVariation = "Card", Visible = index == 0 };
        var box = new VBoxContainer();
        card.AddChild(box);
        _panels[index] = card;
        _win.Body.AddChild(card);
        return box;
    }

    static Label Wrapped(string text)
    {
        var l = Kit.Label(text, null, 13, "Dim");
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.CustomMinimumSize = new Vector2(880, 0);
        return l;
    }

    static Tree Table(string[] titles, int[] widths, int height)
    {
        var t = new Tree
        {
            Columns = titles.Length, ColumnTitlesVisible = true, HideRoot = true,
            SelectMode = Tree.SelectModeEnum.Row, CustomMinimumSize = new Vector2(0, height),
        };
        for (int c = 0; c < titles.Length; c++)
        {
            t.SetColumnTitle(c, titles[c]);
            t.SetColumnTitleAlignment(c, HorizontalAlignment.Left);
            t.SetColumnCustomMinimumWidth(c, widths[c]);
            t.SetColumnExpand(c, c == 0);
        }
        return t;
    }

    void Show(int which)
    {
        _tab = which;
        for (int i = 0; i < _panels.Length; i++)
        {
            _panels[i].Visible = i == which;
            _tabButtons[i].SetPressedNoSignal(i == which);
        }
        _win.SetPage(s_pages[which]);
        if (which == PastTab) RefreshPast();
        else Refresh();
    }

    public void Tick()
    {
        if (!_win.Visible) return;
        double now = Time.GetTicksMsec() / 1000.0;
        if (now < _next) return;
        _next = now + 2;
        if (_tab != PastTab) Refresh();
    }

    // ---- formatting ----

    public static string Num(double v)
    {
        double a = Math.Abs(v);
        return a >= 1e8 ? $"{v / 1e8:0.##}亿" : a >= 1e4 ? $"{v / 1e4:0.##}万" : $"{v:N0}";
    }

    public static string Span(double hours)
    {
        if (double.IsInfinity(hours) || double.IsNaN(hours)) return "";
        var t = TimeSpan.FromHours(hours);
        return t.TotalDays >= 1 ? $"{(int)t.TotalDays} 天 {t.Hours} 小时" : t.TotalHours >= 1 ? $"{(int)t.TotalHours} 小时 {t.Minutes} 分" : t.TotalMinutes >= 1 ? $"{t.Minutes} 分钟" : "< 1 分钟";
    }

    static Texture2D? ItemIcon(Game? game, string id)
    {
        if (game == null) return null;
        try { if (game.Data.GetDataRegistryOutput<Item>().TryGetObjectById(id, out Item? i)) return Kit.Icon(i?.Icon, 18); } catch { }
        return null;
    }

    static Texture2D? SkillIcon(Game? game, string id) =>
        game != null && game.Entities.TryGetObjectById(id, out GameEntity? e) && e != null ? Kit.Icon(e.Icon, 18) : null;

    // ---- this session ----

    void Refresh()
    {
        Session s = _t.Session;
        Game? game = KitGame.Current;
        _rareOnly.SetPressedNoSignal(_t.Options.RareOnly);
        _panelOn.SetPressedNoSignal(_t.Options.Panel);
        if (s.Character.Length == 0) { _head.Text = "请先载入角色以开始会话。"; return; }

        _head.Text = $"{s.Character}：自 {Kit.ShortDate(s.StartedUtc.ToLocalTime())} 起已游玩 {Span(s.Hours)}";
        _money.Text = MoneyText(s, s.Hours);

        if (_tab == 0) FillSkills(s, game);
        if (_tab == 0) FillItems(s, game);
        if (_tab == 1) FillDrops(s, game);
        if (_tab == LuckTab) FillLuck(s, game);
        _away.Text = s.LastAway == null ? "" : "上次离线：" + AwayText(s, s.LastAway);
    }

    static string MoneyText(Session s, double hours)
    {
        var parts = s.CurrencyGained.Keys.Union(s.CurrencySpent.Keys).Select(id =>
        {
            long g = s.CurrencyGained.TryGetValue(id, out long a) ? a : 0, sp = s.CurrencySpent.TryGetValue(id, out long b) ? b : 0;
            return $"{s.NameOf(id)}：+{Num(g)}（每小时 {Num(g / hours)}）" + (sp > 0 ? $"，花费 {Num(sp)}" : "");
        }).ToList();
        long worth = s.GainedValue;
        if (worth > 0) parts.Add($"所得物品按售价折合 {Num(worth)} 金币（每小时 {Num(worth / hours)}）");
        return parts.Count == 0 ? "尚未获得任何收益。" : string.Join("； ", parts) + "。";
    }

    void FillSkills(Session s, Game? game)
    {
        var list = s.Skills.Where(kv => kv.Value.Xp > 0 || kv.Value.Actions > 0).OrderByDescending(kv => kv.Value.Xp).ToList();
        TreeItem[] rows = Kit.Rows(_skills, Math.Max(1, list.Count));
        for (int i = 0; i < list.Count; i++)
        {
            var (id, line) = list[i];
            TreeItem r = rows[i];
            r.SetText(0, line.Name.Length > 0 ? line.Name : s.NameOf(id));
            r.SetIcon(0, SkillIcon(game, id));
            r.SetText(1, line.Xp > 0 ? Num(line.Xp) : "");
            double rate = _t.RecentXpPerHour(id);
            r.SetText(2, line.Xp <= 0 ? "" : rate > 0 ? Num(rate) : "空闲");
            if (line.Xp > 0 && rate <= 0) r.SetCustomColor(2, Kit.Dim);
            r.SetTooltipText(2, line.Xp > 0 ? $"最近 10 分钟。整个会话平均：每小时 {Num(line.Xp / s.Hours)}。" : "");
            r.SetText(3, line.Level == 0 ? "" : line.Level > line.StartLevel ? $"{line.StartLevel} → {line.Level}" : line.Level.ToString());
            if (line.Level > line.StartLevel) r.SetCustomColor(3, Kit.Good);
            double? h = _t.HoursToLevel(game, id);
            r.SetText(4, h == null ? "" : Span(h.Value));
            r.SetText(5, line.Actions > 0 ? Num(line.Actions) : "");
            r.SetCustomColor(0, Kit.Text);
        }
        if (list.Count == 0)
        {
            TreeItem r = rows[0];
            r.SetText(0, "暂无数据。开始训练后速率会逐步显示。");
            for (int c = 1; c < _skills.Columns; c++) r.SetText(c, "");
            r.SetCustomColor(0, Kit.Dim);
        }
        Kit.FitRows(_skills, 90, 300);
    }

    void FillItems(Session s, Game? game)
    {
        long Net(string id) => (s.Gained.TryGetValue(id, out long g) ? g : 0) - (s.Used.TryGetValue(id, out long u) ? u : 0);
        var ids = s.Gained.Keys.Union(s.Used.Keys).Where(id => Net(id) != 0).OrderByDescending(id => Math.Abs(s.ValueOf(id, Math.Abs(Net(id))))).ThenByDescending(id => Math.Abs(Net(id))).Take(200).ToList();
        TreeItem[] rows = Kit.Rows(_items, Math.Max(1, ids.Count));
        for (int i = 0; i < ids.Count; i++)
        {
            string id = ids[i];
            long g = s.Gained.TryGetValue(id, out long a) ? a : 0, u = s.Used.TryGetValue(id, out long b) ? b : 0, net = g - u;
            TreeItem r = rows[i];
            r.SetText(0, s.NameOf(id));
            r.SetIcon(0, ItemIcon(game, id));
            r.SetText(1, (net > 0 ? "+" : "-") + Num(Math.Abs(net)));
            r.SetTooltipText(1, $"获得 {g:N0}，使用 {u:N0}");
            r.SetText(2, (net > 0 ? "+" : "-") + Num(Math.Abs(net) / s.Hours));
            long worth = s.ValueOf(id, Math.Abs(net));
            r.SetText(3, worth > 0 ? (net > 0 ? "" : "-") + Num(worth / s.Hours) + " 金币" : "");
            Color c = net > 0 ? Kit.Text : Kit.Bad;
            for (int col = 1; col <= 3; col++) r.SetCustomColor(col, c);
        }
        if (ids.Count == 0)
        {
            TreeItem r = rows[0];
            for (int c = 0; c < _items.Columns; c++) { r.SetText(c, ""); r.SetIcon(c, null); }
            r.SetText(0, "暂无数据。物品获得或消耗后会显示在这里。");
            r.SetCustomColor(0, Kit.Dim);
        }
        Kit.FitRows(_items, 90, 330);
    }

    // The colors the game gives item names in its drop lists.
    static Color TierColor(string tier) => tier switch
    {
        "Rare" => Kit.Rare,
        "Very rare" => Kit.VeryRare,
        "Legendary" => Kit.Legendary,
        _ => Kit.Gold,
    };

    void FillDrops(Session s, Game? game)
    {
        var list = Enumerable.Reverse(s.Drops).Where(d => d.Rare || !_t.Options.RareOnly).ToList();
        TreeItem[] rows = Kit.Rows(_drops, Math.Max(1, list.Count));
        for (int i = 0; i < list.Count; i++)
        {
            DropEvent d = list[i];
            TreeItem r = rows[i];
            r.SetText(0, Kit.ShortDate(d.Time));
            r.SetText(1, s.NameOf(d.Item));
            r.SetIcon(1, ItemIcon(game, d.Item));
            r.SetText(2, Num(d.Qty));
            r.SetText(3, d.Why);
            r.SetCustomColor(3, d.Rare ? Kit.Gold : Kit.Dim);
            if (d.Rare) r.SetCustomColor(1, TierColor(d.Tier));
        }
        if (list.Count == 0)
        {
            TreeItem r = rows[0];
            for (int c = 0; c < _drops.Columns; c++) r.SetText(c, "");
            r.SetText(1, "暂无数据。");
            r.SetCustomColor(1, Kit.Dim);
        }
    }

    // ---- luck ----

    /// <summary>One line: rare drops so far against what the odds expect.</summary>
    public static string? LuckText(Session s)
    {
        var lines = s.Luck.Values.Where(l => l.Rolls > 0).ToList();
        if (lines.Count == 0) return null;
        double got = lines.Sum(l => l.Drops), expected = lines.Sum(l => l.Expected());
        if (expected < 0.5) return $"目前 {Num(Math.Round(got))} 个稀有掉落，期望 {expected:0.##} 个：次数太少，还看不出结论。";
        double r = got / expected;
        string word = r >= 1.25 ? "比平均更幸运" : r <= 0.8 ? "比平均更倒霉" : "大致正常";
        return $"稀有掉落 {Num(Math.Round(got))} 个，期望 {expected:0.#} 个：{word}（{r:0.##} 倍）。";
    }

    static string Chance(double p) =>
        p >= 0.01 ? $"{p * 100:0.##}%" : $"{p * 100:0.###}%（1/{Math.Round(1 / p):N0}）";

    void FillLuck(Session s, Game? game)
    {
        _luckHead.Text = LuckText(s) ?? "本次会话尚未触发稀有掉落判定。";
        var list = s.Luck.Values.Where(l => l.Rolls > 0)
            .OrderByDescending(l => l.Drops > 0).ThenByDescending(l => l.Expected()).ToList();
        TreeItem[] rows = Kit.Rows(_luck, Math.Max(1, list.Count));
        for (int i = 0; i < list.Count; i++)
        {
            LuckLine l = list[i];
            TreeItem r = rows[i];
            double expected = l.Expected();
            r.SetText(0, l.Name);
            r.SetIcon(0, ItemIcon(game, l.Item));
            r.SetCustomColor(0, TierColor(Tracker.Tier(l.P)));
            r.SetText(1, l.Source);
            r.SetText(2, Chance(l.P));
            double got = Math.Round(l.Drops, 1);
            r.SetText(3, Math.Abs(got - Math.Round(got)) < 0.05 ? $"{got:N0}" : $"~{got:0.#}");
            r.SetCustomColor(3, expected >= 0.5 && l.Drops >= expected * 1.25 ? Kit.Good : expected >= 1 && l.Drops <= expected * 0.8 ? Kit.Bad : Kit.Text);
            r.SetText(4, expected < 10 ? $"{expected:0.##}" : $"{expected:N0}");
            // How many times its odds the dry streak has run: 3 means three times as long as one usually takes.
            double dry = l.Since * l.P;
            string unit = l.Unit switch { "actions" => "次动作", "kills" => "次击杀", "opened" => "次开启", _ => l.Unit };
            string since = l.Drops <= 0 ? $"{Num(l.Since)} {unit}内未出" : $"{Num(l.Since)} {unit}";
            if (dry >= 1) since += $"（{dry:0.#} 倍概率）";
            r.SetText(5, since);
            r.SetCustomColor(5, dry >= 3 ? Kit.Bad : dry >= 1 ? Kit.Text : Kit.Dim);
        }
        if (list.Count == 0)
        {
            TreeItem r = rows[0];
            for (int c = 0; c < _luck.Columns; c++) { r.SetText(c, ""); r.SetIcon(c, null); }
            r.SetText(0, "暂无数据。扒窃、钓鱼、战斗，以及开启鸟巢和箱子都会触发稀有掉落判定。");
            r.SetCustomColor(0, Kit.Dim);
        }
        Kit.FitRows(_luck, 90, 380);
    }

    static string AwayText(Session s, Away a)
    {
        var parts = new List<string>();
        parts.AddRange(a.Xp.OrderByDescending(kv => kv.Value).Select(kv => $"+{Num(kv.Value)} {s.NameOf(kv.Key)} 经验"));
        parts.AddRange(a.Currency.Where(kv => kv.Value > 0).Select(kv => $"+{Num(kv.Value)} {s.NameOf(kv.Key)}"));
        parts.AddRange(a.Items.Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value).Take(12).Select(kv => $"+{Num(kv.Value)} {s.NameOf(kv.Key)}"));
        int more = a.Items.Count(kv => kv.Value > 0) - 12;
        return $"(追赶至 {Kit.ShortDate(a.EndedUtc.ToLocalTime())}) " + string.Join("、", parts) + (more > 0 ? $"，另有 {more} 种物品" : "") + "。";
    }

    // ---- past sessions ----

    void RefreshPast()
    {
        _past = _t.Past();
        _pastList.Clear();
        TreeItem root = _pastList.CreateItem();
        var withIndex = _past.Select((p, i) => (p, i)).ToList();
        foreach (var day in withIndex.GroupBy(x => x.p.StartedUtc.ToLocalTime().Date))
        {
            double dayXp = day.Sum(x => x.p.Skills.Values.Sum(l => l.Xp));
            double dayHours = day.Sum(x => x.p.Hours);
            TreeItem d = Kit.Day(_pastList, root, day.Key, $"{Span(dayHours)}，+{Num(dayXp)} 经验", _pastOpen, col: 1);
            foreach (var (p, i) in day)
            {
                TreeItem r = _pastList.CreateItem(d);
                r.SetMetadata(0, i);
                r.SetText(0, p.StartedUtc.ToLocalTime().ToString("HH:mm"));
                r.SetCustomColor(0, Kit.Dim);
                r.SetText(1, $"{Span(p.Hours)}，+{Num(p.Skills.Values.Sum(x => x.Xp))} 经验");
                if (_pastShown != null ? p.StartedUtc == _pastShown.StartedUtc : i == 0) r.Select(0);
            }
        }
        if (_past.Count == 0)
        {
            _pastText.Text = "还没有往期会话。每次关闭游戏或开始新会话时都会保留一次记录。";
            return;
        }
        // The newest (or the one you had open) shows straight away.
        int show = _pastShown == null ? 0 : Math.Max(0, _past.FindIndex(p => p.StartedUtc == _pastShown.StartedUtc));
        ShowPast(show);
    }

    void ShowPast(int i)
    {
        if (i < 0 || i >= _past.Count) return;
        Session p = _past[i];
        _pastShown = p;
        var lines = new List<string>
        {
            $"{Kit.LongDate(p.StartedUtc.ToLocalTime())} 至 {p.LastUtc.ToLocalTime():HH:mm}：游玩 {Span(p.Hours)}。",
            "",
        };
        foreach (var (id, l) in p.Skills.Where(kv => kv.Value.Xp > 0).OrderByDescending(kv => kv.Value.Xp))
            lines.Add($"{l.Name}：+{Num(l.Xp)} 经验（每小时 {Num(l.Xp / p.Hours)}）" + (l.Level > l.StartLevel ? $"，等级 {l.StartLevel} → {l.Level}" : ""));
        lines.Add("");
        lines.Add(MoneyText(p, p.Hours));
        var top = p.Gained.OrderByDescending(kv => kv.Value).Take(10).Select(kv => $"{p.NameOf(kv.Key)} +{Num(kv.Value)}").ToList();
        if (top.Count > 0) { lines.Add(""); lines.Add("获得最多：" + string.Join("、", top) + "。"); }
        var rare = p.Drops.Where(d => d.Rare).Select(d => p.NameOf(d.Item)).Distinct().ToList();
        if (rare.Count > 0) lines.Add("稀有掉落：" + string.Join("、", rare) + "。");
        if (LuckText(p) is string luckText) lines.Add("运气：" + luckText);
        if (p.Ended.Length > 0) lines.Add($"因{p.Ended}而结束：存档已回退到当时的状态，下一次会话将从那里开始。");
        if (p.LastAway != null) { lines.Add(""); lines.Add("本次会话期间追赶的离线收益：" + AwayText(p, p.LastAway)); }
        _pastText.Text = string.Join("\n", lines);
        _pastText.AddThemeColorOverride("font_color", Kit.Text);
    }
}
