using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Data.Items;
using Godot;
using MelvorModLoader;
using Astrolabe.UI;

namespace Astrolabe.Spyglass;

/// <summary>F10: look up any item: where it comes from, what uses it, what it unlocks, how many you have, and plan it in Course.</summary>
sealed class SpyglassWindow
{
    const string WikiSite = "https://astrolabe-melvor.github.io/";

    readonly string _folder;
    readonly Action<string> _log;
    readonly KitWindow _win;
    readonly LineEdit _search;
    readonly ItemList _list;
    readonly TextureRect _icon;
    readonly Label _title, _facts, _status;
    readonly SpinBox _amount;
    readonly Button _plan, _wiki, _back;
    readonly Tree _sources, _uses, _unlocks;
    readonly OptionButton _filter;
    readonly Control _detail;
    readonly Label _empty;
    readonly List<string> _history = new();
    string? _item;
    double _retry;

    public SpyglassWindow(string folder, Action<string> log, string tips = "always", Action<string>? setTips = null,
        string rates = "off", Action<string>? setRates = null)
    {
        _folder = folder;
        _log = log;
        _win = new KitWindow("Spyglass", "物品从哪来、有什么用", new Vector2(1060, 0));
        _win.SetHelp(Help.Text);

        var cols = new HBoxContainer();
        cols.AddThemeConstantOverride("separation", 10);
        _win.Body.AddChild(cols);

        // Left: search.
        var left = new PanelContainer { ThemeTypeVariation = "Card" };
        var lbox = new VBoxContainer();
        left.AddChild(lbox);
        _search = new LineEdit { PlaceholderText = "搜索物品", CustomMinimumSize = new Vector2(280, 0) };
        _search.TextChanged += _ => Fill();
        _search.TextSubmitted += _ => { if (_list!.ItemCount > 0) Pick(0); };
        lbox.AddChild(_search);
        _filter = new OptionButton { CustomMinimumSize = new Vector2(280, 0) };
        foreach (string f in new[] { "全部物品", "仓库中有", "仓库中没有" }) _filter.AddItem(f);
        _filter.ItemSelected += _ => Fill();
        lbox.AddChild(_filter);
        _list = new ItemList { CustomMinimumSize = new Vector2(280, 520), FixedIconSize = new Vector2I(20, 20) };
        _list.ItemSelected += i => Pick((int)i);
        lbox.AddChild(_list);
        _status = Kit.Label("", null, 12, "Dim");
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(280, 0);
        lbox.AddChild(_status);
        // Under the game's item tooltips: the first few ways to get the item. Always, only while Shift is held, or never.
        var modes = new[] { ("always", "总是显示"), ("shift", "按住 Shift 时"), ("off", "从不显示") };
        var tipPick = new OptionButton { TooltipText = "在游戏自带的物品提示下方追加前几种获取途径：优先列出你现在就能做的，并附上每小时大约能得到多少（需安装航线），以及在这里查找该物品的快捷键。" };
        foreach (var (_, label) in modes) tipPick.AddItem(label);
        tipPick.Select(Math.Max(0, Array.FindIndex(modes, m => m.Item1 == tips)));
        tipPick.ItemSelected += i => setTips?.Invoke(modes[i].Item1);
        lbox.AddChild(Kit.Row(Kit.Label("提示中的获取途径", null, 13, "Dim"), tipPick));
        // On the making skills' recipe cards: a rate in the corner (the best you can make in gold) and the whole hour
        // under the card's tooltips. Off at first.
        var shows = new[] { ("off", "关闭"), ("xp", "每小时经验"), ("gold", "每小时金币"), ("profit", "每小时利润") };
        var ratePick = new OptionButton { TooltipText = "在锻造、制造、弓匠、符文锻造、猎物加工、烹饪、草药学和生火的每张配方卡片上：在右下角显示其每小时经验、金币或利润，你现在能做的最优项以金色显示。把鼠标悬停在卡片的经验上可查看整小时的详情：产出与消耗、产物能卖多少、单次耗时以及你的仓库能用多久。" };
        foreach (var (_, label) in shows) ratePick.AddItem(label);
        ratePick.Select(Math.Max(0, Array.FindIndex(shows, m => m.Item1 == rates)));
        ratePick.ItemSelected += i => setRates?.Invoke(shows[i].Item1);
        lbox.AddChild(Kit.Row(Kit.Label("配方收益", null, 13, "Dim"), ratePick));
        cols.AddChild(left);

        // Right: the item.
        var right = new PanelContainer { ThemeTypeVariation = "Card", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var rbox = new VBoxContainer();
        right.AddChild(rbox);
        _icon = new TextureRect { CustomMinimumSize = new Vector2(48, 48), StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize };
        _title = Kit.Label("选择一个物品", Kit.Parchment, 20, "Heading");
        _facts = Kit.Label("", null, 13, "Dim");
        var head = new VBoxContainer();
        head.AddChild(_title);
        head.AddChild(_facts);
        _back = Kit.Btn("返回", Back);
        rbox.AddChild(Kit.Row(_icon, head, Kit.Spacer(), _back));

        _amount = Kit.Spin(new SpinBox { MinValue = 1, MaxValue = 10_000_000, Value = 100, Format = Kit.SpinText(suffix: "个"), CustomMinimumSize = new Vector2(140, 0) });
        _plan = Kit.Btn("在航线中规划", Plan, action: true);
        _wiki = Kit.Btn("在 Wiki 中打开", () => { if (_item != null) OS.ShellOpen($"{WikiSite}#/r/Item:{_item}"); });
        _empty = Kit.Hint("在左侧搜索或选择一个物品，即可查看它的获取途径、用途以及解锁内容。之后可以在航线中规划它，或在 Wiki 中打开。", 600);
        rbox.AddChild(_empty);
        var detail = new VBoxContainer();
        rbox.AddChild(detail);
        _detail = detail;
        detail.AddChild(Kit.Row(_amount, _plan, Kit.Spacer(), _wiki));

        detail.AddChild(Kit.Label("获取途径", Kit.Parchment, 15, "Heading"));
        _sources = Table(new[] { "来源", "方式", "数量", "概率" }, new[] { 280, 170, 80, 80 }, 200);
        detail.AddChild(_sources);
        detail.AddChild(Kit.Label("用途", Kit.Parchment, 15, "Heading"));
        _uses = Table(new[] { "产物或购买项", "方式", "需要" }, new[] { 300, 170, 80 }, 170);
        detail.AddChild(_uses);
        detail.AddChild(Kit.Label("解锁或执行所需", Kit.Parchment, 15, "Heading"));
        _unlocks = Table(new[] { "内容", "位置" }, new[] { 330, 250 }, 90);
        detail.AddChild(_unlocks);
        var hint = Kit.Label("双击某一行可查找对应物品；若它不是物品，则在 Wiki 中打开。", null, 12, "Dim");
        detail.AddChild(hint);
        cols.AddChild(right);

        foreach (Tree t in new[] { _sources, _uses, _unlocks }) t.ItemActivated += () => Follow(t);
        _win.Opened += () => { Fill(); Show(_item); _search.GrabFocus(); };

        _win.SetTour(
            new TourStep("查找物品", "输入名称的一部分；按回车选中第一项。下方列表可以只显示仓库里有的，或只显示仓库里没有的。", () => _search),
            new TourStep("结果", "点击物品即可查询。或者在游戏任何地方（仓库、商店、掉落列表）把鼠标悬停在物品上并按望远镜快捷键：会在该物品上直接打开。", () => _list),
            new TourStep("获取途径", "获得该物品的所有途径：配方需要什么、哪个怪物或宝箱会掉落，以及概率。双击材料可以查询它。", () => _sources),
            new TourStep("用途", "该物品能制造或购买什么，以及解锁什么需要它。双击某一行可跳转到对应物品；[b]返回[/b] 可回到上一项。", () => _uses),
            new TourStep("规划", "把该物品发送给航线的规划器，它会算出获得这么多个所需的全部步骤。", () => _plan),
            new TourStep("Wiki", "在星盘 Wiki 上打开该物品的页面。", () => _wiki));
    }

    public void Toggle() => _win.Toggle();
    public bool Visible => _win.Visible;
    /// <summary>The item shown now (its id without the namespace), or null.</summary>
    public string? Current => _item;
    public void SetKeyLabel(string key) => _win.CloseText = key.Length > 0 ? $"关闭 ({key})" : "关闭";

    static Tree Table(string[] titles, int[] widths, int height)
    {
        var t = new Tree { Columns = titles.Length, ColumnTitlesVisible = true, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, CustomMinimumSize = new Vector2(0, height) };
        for (int c = 0; c < titles.Length; c++)
        {
            t.SetColumnTitle(c, titles[c]);
            t.SetColumnTitleAlignment(c, HorizontalAlignment.Left);
            t.SetColumnCustomMinimumWidth(c, widths[c]);
            t.SetColumnExpand(c, c == 0);
        }
        return t;
    }

    Lookup? Data() => Lookup.Get(_folder, _log);

    static Item? GameItem(Game? game, string local)
    {
        if (game == null) return null;
        try
        {
            var reg = game.Data.GetDataRegistryOutput<Item>();
            if (reg.TryGetObjectById("MelvorBase:" + local, out Item? i)) return i;
            return reg.GetAllObjects().FirstOrDefault(x => x.Id.EndsWith(":" + local));
        }
        catch { return null; }
    }

    /// <summary>Local ids of everything in the bank now.</summary>
    static HashSet<string> BankIds(Game? game)
    {
        var ids = new HashSet<string>();
        if (game == null) return ids;
        ActionComponent? any = game.ActionManager.ActiveActions.FirstOrDefault()
            ?? game.Entities.GetAllObjects().SelectMany(e => e.Components.Values).OfType<ActionComponent>().FirstOrDefault();
        if (any == null) return ids;
        foreach (var st in any.Inventory.Stacks)
            if (st.Quantity > 0) ids.Add(st.Item.Id.Contains(':') ? st.Item.Id[(st.Item.Id.LastIndexOf(':') + 1)..] : st.Item.Id);
        return ids;
    }

    static long Bank(Game? game, Item? item)
    {
        if (game == null || item == null) return 0;
        ActionComponent? any = game.ActionManager.ActiveActions.FirstOrDefault()
            ?? game.Entities.GetAllObjects().SelectMany(e => e.Components.Values).OfType<ActionComponent>().FirstOrDefault();
        return any?.Inventory.GetQuantity(item) ?? 0;
    }

    public void Tick()
    {
        // While the data downloads, look again every second so the list fills in by itself.
        if (!_win.Visible || (_list.ItemCount > 0 && (_item == null || _detail.Visible))) return;
        double now = Time.GetTicksMsec() / 1000.0;
        if (now < _retry) return;
        _retry = now + 1;
        Fill();
        // Opened on an item before the data was here: show it once it is.
        if (_item != null && !_detail.Visible && Data() != null) Show(_item);
    }

    void Fill()
    {
        _list.Clear();
        Lookup? d = Data();
        if (d == null) { _status.Text = $"物品数据：{Lookup.State}。"; return; }
        Game? game = KitGame.Current;
        string q = _search.Text.Trim();
        HashSet<string>? inBank = _filter.Selected == 0 ? null : BankIds(game);
        string NameOf(string id, string fallback) => GameItem(game, id)?.DisplayName.ToString() ?? fallback;
        var hits = d.Items.Select(kv => (Key: kv.Key, Entry: kv.Value, Name: NameOf(kv.Key, kv.Value.Name)))
            .Where(x => q.Length == 0 || x.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || x.Entry.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Where(x => inBank == null || inBank.Contains(x.Key) == (_filter.Selected == 1))
            .OrderBy(x => q.Length > 0 && !x.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase) && !x.Entry.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
            .ThenBy(x => x.Name).Take(300).ToList();
        foreach (var (id, e, name) in hits)
        {
            Item? it = GameItem(game, id);
            int i = it?.Icon != null ? _list.AddItem(name, Kit.Icon(it.Icon, 20)) : _list.AddItem(name);
            _list.SetItemMetadata(i, id);
        }
        _status.Text = $"{d.Items.Count:N0} 个物品，游戏 {d.GameVersion}。来源：{(Lookup.State.Contains("离线") ? "离线副本" : "星盘")}。";
    }

    void Pick(int index)
    {
        if (index < 0 || index >= _list.ItemCount) return;
        Go(_list.GetItemMetadata(index).AsString());
    }

    void Go(string id)
    {
        if (_item != null && _item != id) _history.Add(_item);
        Show(id);
    }

    void Back()
    {
        if (_history.Count == 0) return;
        string id = _history[^1];
        _history.RemoveAt(_history.Count - 1);
        Show(id);
    }

    static string Amount(double? min, double? max) =>
        min == null ? "" : max == null || max == min ? $"{min:N0}" : $"{min:N0}-{max:N0}";

    internal static string Chance(double? c)
    {
        if (c == null) return "";
        if (c >= 1) return "必得";
        double pct = c.Value * 100;
        return pct >= 1 ? $"{pct:0.#}%" : pct >= 0.01 ? $"{pct:0.##}%" : $"约 1/{1 / c.Value:N0}";
    }

    void Show(string? id)
    {
        _item = id;
        foreach (Tree t in new[] { _sources, _uses, _unlocks }) t.Clear();
        _back.Disabled = _history.Count == 0;
        Lookup? d = Data();
        bool on = id != null && d != null && d.Items.ContainsKey(id);
        _plan.Disabled = !on || !Messages.HasListener("course.plan");
        _plan.TooltipText = Messages.HasListener("course.plan") ? "用该物品打开航线的规划器" : "安装星盘航线后才能规划物品";
        _wiki.Disabled = !on;
        _detail.Visible = on;
        _empty.Visible = !on;
        if (!on) { _title.Text = "选择一个物品"; _facts.Text = ""; _icon.Texture = null; return; }

        Entry e = d!.Items[id!];
        Game? game = KitGame.Current;
        Item? it = GameItem(game, id!);
        _icon.Texture = it?.Icon;
        _title.Text = it?.DisplayName.ToString() ?? e.Name;
        string Nm(Ref r) => d.Items.ContainsKey(r.Id) ? GameItem(game, r.Id)?.DisplayName.ToString() ?? r.Name : r.Name;
        long have = Bank(game, it);
        string price = it?.SellsFor != null && it.SellsFor.Quantity > 0 ? $"售价 {it.SellsFor.Quantity:N0} 金币" : "无法出售";
        _facts.Text = $"仓库中：{have:N0}，{price}。";

        // A recipe line names what it takes ("1 Adamant Bar"), not the item again; double-click opens the first ingredient.
        Fill(_sources, e.Sources, r => d!.Ingredients.TryGetValue($"{r.Type}:{r.Id}", out var ins) && Lookup.IsMade(r)
            ? new[] { string.Join("、", ins.Select(x => $"{x.Qty:N0} {(d.Items.ContainsKey(x.Item) ? GameItem(game, x.Item)?.DisplayName.ToString() ?? x.Name : x.Name)}")), Lookup.Kind(r), Amount(r.Min, r.Max), Chance(r.Chance) }
            : new[] { Nm(r), Lookup.Kind(r), Amount(r.Min, r.Max), Chance(r.Chance) },
            r => d!.Ingredients.TryGetValue($"{r.Type}:{r.Id}", out var ins) && Lookup.IsMade(r) && ins.Count > 0 ? ins[0].Item : null);
        Fill(_uses, e.Uses, r => new[] { Nm(r), Lookup.Kind(r), r.Min == null ? "" : $"{r.Min:N0}" });
        Fill(_unlocks, e.Unlocks, r => new[] { Nm(r), Lookup.Kind(r) });
        if (e.Sources.Count == 0) Note(_sources, "游戏中没有任何途径可以获得此物品。");
        if (e.Uses.Count == 0) Note(_uses, "没有任何东西使用此物品。");
        if (e.Unlocks.Count == 0) Note(_unlocks, "解锁任何内容都不需要它。");
    }

    void Fill(Tree t, List<Ref> rows, Func<Ref, string[]> cells, Func<Ref, string?>? itemOf = null)
    {
        TreeItem root = t.CreateItem();
        Game? game = KitGame.Current;
        Lookup? d = Data();
        foreach (Ref r in rows)
        {
            TreeItem row = t.CreateItem(root);
            string? item = itemOf?.Invoke(r);
            string id = item ?? r.Id;
            row.SetMetadata(0, item != null ? $"Item:{item}" : $"{r.Type}:{r.Id}");
            string[] c = cells(r);
            for (int i = 0; i < c.Length; i++) row.SetText(i, c[i]);
            row.SetTooltipText(0, item != null ? $"{(d != null && d.Items.ContainsKey(r.Id) ? GameItem(game, r.Id)?.DisplayName.ToString() ?? r.Name : r.Name)}：需要 {c[0]}" : c[0]);
            if (GameItem(game, id)?.Icon is Texture2D icon) row.SetIcon(0, Kit.Icon(icon, 18));
            if (d != null && d.Items.ContainsKey(id)) row.SetCustomColor(0, Kit.Link);
            for (int i = 1; i < c.Length; i++) row.SetCustomColor(i, Kit.Dim);
            // A chance column in the game's own rarity color, as in its drop lists.
            if (t == _sources && Kit.Rarity(r.Chance) is Color rarity) row.SetCustomColor(3, rarity);
        }
    }

    static void Note(Tree t, string text)
    {
        TreeItem row = t.CreateItem(t.GetRoot() ?? t.CreateItem());
        row.SetText(0, text);
        row.SetCustomColor(0, Kit.Dim);
    }

    /// <summary>Double-click: an item (or a recipe named after its product) opens here; anything else opens in the wiki.</summary>
    void Follow(Tree t)
    {
        string key = t.GetSelected()?.GetMetadata(0).AsString() ?? "";
        int colon = key.IndexOf(':');
        if (colon < 0) return;
        string id = key[(colon + 1)..];
        Lookup? d = Data();
        if (d != null && d.Items.ContainsKey(id)) { Go(id); return; }
        OS.ShellOpen($"{WikiSite}#/r/{key}");
    }

    void Plan()
    {
        if (_item == null) return;
        Messages.Publish("course.plan", (_item, (int)_amount.Value));
    }

    /// <summary>Shows an item (sent by another mod, or by Spyglass itself).</summary>
    public void LookUp(string id)
    {
        _win.Open();
        string local = id.Contains(':') ? id[(id.LastIndexOf(':') + 1)..] : id;
        // Its name in the search box, so the list shows it picked.
        if (Data() is Lookup d && d.Items.TryGetValue(local, out Entry? e))
        {
            _search.Text = GameItem(KitGame.Current, local)?.DisplayName.ToString() ?? e.Name;
            Fill();
            for (int i = 0; i < _list.ItemCount; i++)
                if (_list.GetItemMetadata(i).AsString() == local) { _list.Select(i); _list.EnsureCurrentIsVisible(); break; }
        }
        Go(local);
    }
}
