using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using Godot;
using MelvorModLoader;
using Astrolabe.UI;
using GamesByMalcs.Melvor2.Data.Currencies;

namespace Astrolabe.Hold;

/// <summary>F9: what the bank is worth, a rule per item (keep some, or always sell), shop rules, and a history of both.</summary>
sealed class HoldWindow
{
    readonly Keeper _k;
    readonly KitWindow _win;
    readonly Button[] _tabButtons = new Button[4];
    readonly Control[] _panels = new Control[4];

    // cleanup
    readonly Label _cleanSummary, _cleanMsg;
    readonly Tree _clean;
    readonly HashSet<string> _cleanTicked = new();
    List<CleanRow> _cleanRows = new();
    int _tab;

    readonly Label _summary, _due, _ruleFor, _soldTotal;
    OptionButton _soldShow = null!;
    Control _soldTop = null!;
    readonly Dictionary<string, bool> _soldOpen = new();
    readonly Dictionary<string, bool> _cleanOpen = new();
    List<string> _tabNames = new();
    readonly HFlowContainer _tabs;
    readonly LineEdit _search;
    readonly OptionButton _show, _rule;
    readonly SpinBox _keep;
    readonly Button _apply, _sellNow, _sellRules;
    readonly CheckBox _auto;
    readonly Tree _table, _sold;
    const int AllTabs = int.MinValue; // not -1: that is the "Not in bank" tab
    int _tabFilter = AllTabs;
    string? _selected;
    List<Row> _rows = new();

    // shop
    readonly Label _shopSummary, _offerFor, _buyDue, _buyMsg, _makeNote;
    readonly Button _makeIt;
    readonly Control _makeRow;
    readonly LineEdit _shopSearch;
    readonly OptionButton _shopShow, _shopCat, _buyRule;
    readonly SpinBox _buyKeep, _buyQty;
    readonly Button _saveBuy, _buyNow, _buyRules, _ruleAll, _up, _down;
    readonly OptionButton _order;
    readonly CheckBox _autoBuy;
    readonly Tree _shop;
    readonly HFlowContainer _reserves;
    string? _offer;
    List<Offer> _offers = new();

    public HoldWindow(Keeper k)
    {
        _k = k;
        _win = new KitWindow("Hold", "仓库值多少、留什么、买什么", new Vector2(980, 0));
        _win.SetPage("tab0");   // each tab has its own size
        _win.SetHelp(Help.Text);

        var tabRow = new HBoxContainer();
        string[] names = { "仓库", "商店", "历史", "清理" };
        for (int i = 0; i < names.Length; i++)
        {
            int at = i;
            _tabButtons[i] = Kit.Btn(names[i], () => Show(at));
            _tabButtons[i].ThemeTypeVariation = "Tab";
            _tabButtons[i].ToggleMode = true;
            tabRow.AddChild(_tabButtons[i]);
        }
        tabRow.MoveChild(_tabButtons[3], 1);   // Cleanup sits next to Bank
        _tabButtons[3].TooltipText = "仓库里哪些可以放心出售：多余的装备、已淘汰的装备，以及没有任何用途的物品";
        _win.Body.AddChild(tabRow);

        // ---- bank ----
        var bank = Panel(0);
        _summary = Kit.Label("", null, 14);
        bank.AddChild(_summary);
        _tabs = new HFlowContainer();
        _tabs.AddThemeConstantOverride("h_separation", 6);
        bank.AddChild(_tabs);

        _search = new LineEdit { PlaceholderText = "搜索仓库", CustomMinimumSize = new Vector2(260, 0) };
        _search.TextChanged += _ => Fill();
        _show = new OptionButton { CustomMinimumSize = new Vector2(220, 0) };
        foreach (string s in new[] { "全部，价值最高的在前", "仅有规则的物品", "仅无规则的物品", "卖不出价钱的物品" }) _show.AddItem(s);
        _show.ItemSelected += _ => Fill();
        bank.AddChild(Kit.Row(_search, _show));

        _table = new Tree { Columns = 6, ColumnTitlesVisible = true, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, CustomMinimumSize = new Vector2(0, 300), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        string[] cols = { "物品", "仓库中", "售价", "价值", "标签页", "规则" };
        int[] widths = { 260, 100, 90, 100, 130, 190 };
        for (int c = 0; c < cols.Length; c++)
        {
            _table.SetColumnTitle(c, cols[c]);
            _table.SetColumnTitleAlignment(c, HorizontalAlignment.Left);
            _table.SetColumnCustomMinimumWidth(c, widths[c]);
            _table.SetColumnExpand(c, c == 0);
        }
        _table.ItemSelected += () => Select(_table.GetSelected()?.GetMetadata(0).AsString());
        bank.AddChild(_table);

        // Rule for the selected item.
        _ruleFor = Kit.Label("选择一个物品，为它设置规则或出售。", null, 13, "Dim");
        _ruleFor.CustomMinimumSize = new Vector2(250, 0);
        _rule = new OptionButton { CustomMinimumSize = new Vector2(230, 0) };
        _rule.AddItem("无规则");
        _rule.AddItem("保留一部分，其余出售");
        _rule.AddItem("垃圾：全部出售");
        _rule.ItemSelected += _ => { _keep!.Visible = _rule.Selected == 1; };
        _keep = Kit.Spin(new SpinBox { MinValue = 0, MaxValue = 100_000_000, Value = 100, Format = Kit.SpinText("保留"), CustomMinimumSize = new Vector2(150, 0), Visible = false });
        _apply = Kit.Btn("保存规则", SaveRule, action: true);
        _sellNow = Kit.Btn("立即全部出售", () => SellSelected());
        bank.AddChild(Kit.Row(_ruleFor, _rule, _keep, _apply, _sellNow));

        _due = Kit.Label("", null, 13, "Dim");
        _due.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _sellRules = Kit.Btn("立即按规则出售", () =>
        {
            if (KitGame.Current is not Game g) return;
            var due = _k.Due(g);
            if (due.Count > 0) Messages.Publish("anchor.backup", $"货舱按规则出售前（{due.Count} 项物品）");
            _k.SellByRules(g, auto: false);
        }, action: true);
        _auto = Kit.Check("Sell by my rules automatically", false, on => _k.SetAuto(on), "Checked every 10 seconds while you play. Locked bank stacks are never sold.");
        var clearRules = Kit.Ask("Clear all rules", "Press again to clear them", () => _k.ClearRules());
        clearRules.TooltipText = "Removes every keep and junk rule, including rules for items you don't have right now. Shop rules stay.";
        bank.AddChild(Kit.Row(_due, _auto, _sellRules, clearRules));

        // Bury all and Open all: a confirm line first, saying what they would use and give.
        Button buryBtn = WithTip(Kit.Btn("全部埋葬", () => AskBulk(bury: true)), "埋葬所有可埋葬的物品（骨头等）以换取其货币。被锁定的堆叠以及规则保留的数量不会动。");
        Button openBtn = WithTip(Kit.Btn("全部打开", () => AskBulk(bury: false)), "打开所有能打开的宝箱和包裹。被锁定的堆叠以及规则保留的数量不会动；仓库满时停止。");
        _bulkMsg = Kit.Label("", null, 13, "Dim");
        _bulkMsg.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _bulkMsg.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _bulkMsg.CustomMinimumSize = new Vector2(400, 0);
        _bulkYes = Kit.Btn("确定", DoBulk, action: true);
        _bulkNo = Kit.Btn("取消", () => { _bulkLines = null; _bulkYes.Visible = _bulkNo.Visible = false; Say(_bulkMsg, ""); });
        _bulkYes.Visible = _bulkNo.Visible = false;
        _bulkMsg.Visible = false;
        bank.AddChild(Kit.Row(buryBtn, openBtn, _bulkMsg, _bulkYes, _bulkNo));

        // ---- shop ----
        var shop = Panel(1);
        _shopSummary = Kit.Label("", null, 14);
        shop.AddChild(_shopSummary);
        _shopSearch = new LineEdit { PlaceholderText = "搜索商店", CustomMinimumSize = new Vector2(240, 0) };
        _shopSearch.TextChanged += _ => FillShop();
        _shopShow = new OptionButton { CustomMinimumSize = new Vector2(230, 0) };
        foreach (string s in new[] { "现在可以购买", "所有可见内容", "从未购买", "升级（有购买上限）", "物品（无购买上限）", "仅有规则的购买", "已拥有或曾购买" }) _shopShow.AddItem(s);
        _shopShow.Select(1);
        _shopShow.ItemSelected += _ => FillShop();
        _shopCat = new OptionButton { CustomMinimumSize = new Vector2(200, 0) };
        _shopCat.ItemSelected += _ => FillShop();
        shop.AddChild(Kit.Row(_shopSearch, _shopShow, _shopCat));

        _shop = new Tree { Columns = 5, ColumnTitlesVisible = true, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, CustomMinimumSize = new Vector2(0, 280), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        string[] shcols = { "购买项", "类别", "价格", "状态", "规则" };
        int[] shw = { 230, 110, 150, 210, 160 };
        for (int c = 0; c < shcols.Length; c++)
        {
            _shop.SetColumnTitle(c, shcols[c]);
            _shop.SetColumnTitleAlignment(c, HorizontalAlignment.Left);
            _shop.SetColumnCustomMinimumWidth(c, shw[c]);
            _shop.SetColumnExpand(c, c is 0 or 3 or 4);
            _shop.SetColumnClipContent(c, true);
        }
        _shop.ItemSelected += () => SelectOffer(_shop.GetSelected()?.GetMetadata(0).AsString());
        shop.AddChild(_shop);

        // Rule and buy for the selected purchase. The rule list only offers what fits the purchase.
        _offerFor = Kit.Label("选择一个购买项，为它设置规则或购买。", null, 13, "Dim");
        _offerFor.CustomMinimumSize = new Vector2(240, 0);
        _buyRule = new OptionButton { CustomMinimumSize = new Vector2(220, 0) };
        _buyRule.ItemSelected += _ => _buyKeep!.Visible = _buyRule.GetSelectedId() == 3;
        _buyKeep = Kit.Spin(new SpinBox { MinValue = 1, MaxValue = 100_000_000, Value = 100, Format = Kit.SpinText("保留"), CustomMinimumSize = new Vector2(170, 0), Visible = false });
        _saveBuy = Kit.Btn("保存规则", SaveBuyRule, action: true);
        _up = Kit.Btn("提前", () => Move(-1));
        _up.TooltipText = "让这一项排在它上面的规则之前购买。";
        _down = Kit.Btn("延后", () => Move(1));
        _down.TooltipText = "让这一项排在它下面的规则之后购买。";
        _buyQty = Kit.Spin(new SpinBox { MinValue = 1, MaxValue = 100_000, Value = 1, Format = Kit.SpinText("数量"), CustomMinimumSize = new Vector2(110, 0) });
        _buyQty.ValueChanged += _ =>
        {
            UpdateBuyButton();
            Offer? o = _offers.FirstOrDefault(x => x.P.Id == _offer);
            if (o != null) UpdateMake(o, _k.Book.Buy.GetValueOrDefault(o.P.Id));
        };
        _buyNow = Kit.Btn("购买", BuySelected);
        shop.AddChild(Kit.Row(_offerFor, _buyRule, _buyKeep, _saveBuy, _up, _down, Kit.Spacer(), _buyQty, _buyNow));
        _buyMsg = Kit.Label("", null, 13, "Dim");
        shop.AddChild(_buyMsg);
        _buyMsg.Visible = false;   // takes no room until there's something to say
        // An item a skill makes can be made instead of bought: Course plans it (shows only with Course installed).
        _makeNote = Kit.Label("", null, 13, "Dim");
        _makeIt = Kit.Btn("用航线制作", MakeSelected);
        _makeIt.TooltipText = "用该物品打开航线的规划器，数量为库存规则所缺的（或你正要购买的数量）。在那里添加步骤。";
        _makeRow = Kit.Row(_makeNote, _makeIt);
        _makeRow.Visible = false;
        shop.AddChild(_makeRow);

        _order = new OptionButton { CustomMinimumSize = new Vector2(300, 0) };
        _order.AddItem("最便宜优先");
        _order.AddItem("按我的顺序，逐个攒钱购买");
        _order.TooltipText = "最便宜优先：钱不够时，花费占你现有量比例最小的规则先买。\n"
            + "按我的顺序：规则按 # 显示的顺序购买。暂时买不起的规则会让后面花费同种货币或物品的规则等待，以便为它攒钱。可以用「提前」和「延后」调整顺序。";
        _order.ItemSelected += i => _k.SetMyOrder(i == 1);
        _reserves = new HFlowContainer();
        _reserves.AddThemeConstantOverride("h_separation", 8);
        shop.AddChild(Kit.Row(Kit.Label("购买顺序：", null, 13), _order));
        shop.AddChild(_reserves);

        _buyDue = Kit.Label("", null, 13, "Dim");
        _buyDue.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _buyDue.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _ruleAll = Kit.Ask("为所有显示的升级添加购买规则", "再按一次确认添加", RuleAllUpgrades);
        _ruleAll.TooltipText = "为上方表格中每个尚未拥有的升级添加「能买就立刻买」规则。先筛选表格以选择范围。";
        _autoBuy = Kit.Check("自动按我的商店规则购买", false, on => _k.SetAutoBuy(on), "游戏时每 10 秒检查一次。绝不会花到低于你的保留额或物品的保留数量。");
        _buyRules = Kit.Btn("立即按规则购买", () => { if (KitGame.Current is Game g) Report(_k.Shop.BuyByRules(g, auto: false)); }, action: true);
        shop.AddChild(Kit.Row(_buyDue, _ruleAll, _autoBuy, _buyRules));

        // ---- history ----
        var sold = Panel(2);
        _soldTotal = Kit.Label("", null, 14);
        _soldShow = new OptionButton { CustomMinimumSize = new Vector2(220, 0) };
        foreach (string s in new[] { "销售与购买", "仅销售", "仅购买" }) _soldShow.AddItem(s);
        _soldShow.ItemSelected += _ => FillSold();
        _soldTop = Kit.Row(Kit.Label("显示", null, 13, "Dim"), _soldShow, Kit.Spacer(),
            WithTip(Kit.Btn("全部展开", () => Kit.FoldAll(_sold!, false)), "展开每一天"),
            WithTip(Kit.Btn("全部折叠", () => Kit.FoldAll(_sold!, true)), "折叠每一天"));
        sold.AddChild(_soldTotal);
        sold.AddChild(_soldTop);
        _sold = new Tree { Columns = 5, ColumnTitlesVisible = true, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, CustomMinimumSize = new Vector2(0, 420), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        Kit.FoldDays(_sold, _soldOpen);
        string[] scol = { "时间", "内容", "数量", "金币", "支付方式" };
        int[] sw = { 90, 300, 90, 110, 220 };
        for (int c = 0; c < scol.Length; c++)
        {
            _sold.SetColumnTitle(c, scol[c]);
            _sold.SetColumnTitleAlignment(c, HorizontalAlignment.Left);
            _sold.SetColumnCustomMinimumWidth(c, sw[c]);
            _sold.SetColumnExpand(c, c == 1);
        }
        sold.AddChild(_sold);

        // ---- cleanup ----
        var clean = Panel(3);
        _cleanSummary = Kit.Label("", null, 14);
        _cleanSummary.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _cleanSummary.CustomMinimumSize = new Vector2(900, 0);
        clean.AddChild(_cleanSummary);
        _clean = new Tree { Columns = 5, ColumnTitlesVisible = true, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, CustomMinimumSize = new Vector2(0, 280), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        string[] ccol = { "物品", "原因", "仓库中", "保留", "售价" };
        int[] cw = { 280, 260, 100, 70, 110 };
        for (int c = 0; c < ccol.Length; c++)
        {
            _clean.SetColumnTitle(c, ccol[c]);
            _clean.SetColumnTitleAlignment(c, HorizontalAlignment.Left);
            _clean.SetColumnCustomMinimumWidth(c, cw[c]);
            _clean.SetColumnExpand(c, c is 0 or 1);
        }
        _clean.ItemCollapsed += it => { if (it.GetMetadata(0).AsString().StartsWith("group:")) _cleanOpen[it.GetMetadata(0).AsString()] = !it.Collapsed; };
        _clean.ItemSelected += () =>
        {
            TreeItem? it = _clean.GetSelected();
            if (it == null || !it.GetMetadata(0).AsString().StartsWith("group:")) return;
            it.Collapsed = !it.Collapsed;
            Callable.From(() => _clean.DeselectAll()).CallDeferred();
        };
        _clean.ItemEdited += () =>
        {
            TreeItem? it = _clean.GetEdited();
            if (it == null || it.GetMetadata(0).VariantType == Variant.Type.Nil) return;
            string id = it.GetMetadata(0).AsString();
            if (it.IsChecked(0)) _cleanTicked.Add(id); else _cleanTicked.Remove(id);
            UpdateCleanButtons();
        };
        clean.AddChild(_clean);
        _cleanSell = Kit.Btn("出售已勾选", SellTicked, action: true);
        _cleanSell.TooltipText = "立即将每个已勾选的物品出售到其保留数量";
        _cleanRule = Kit.Btn("为已勾选设置规则", RuleTicked);
        _cleanRule.TooltipText = "为每个已勾选的物品添加货舱规则（保留这么多，其余出售），之后由「立即按规则出售」或自动出售处理";
        clean.AddChild(Kit.Row(
            WithTip(Kit.Btn("全选", () => { bool all = _cleanRows.All(r => _cleanTicked.Contains(r.Bank.Item.Id)); _cleanTicked.Clear(); if (!all) foreach (CleanRow r in _cleanRows) _cleanTicked.Add(r.Bank.Item.Id); FillCleanup(); }), "勾选全部物品，或清除所有勾选"),
            _cleanRule, _cleanRetry = Kit.Btn("重试", () => { Cleanup.Retry(now: true); FillCleanup(); }), Kit.Spacer(), _cleanSell));
        _cleanRetry.Visible = false;
        _cleanMsg = Kit.Label("", null, 13, "Dim");
        _cleanMsg.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _cleanMsg.CustomMinimumSize = new Vector2(900, 0);
        clean.AddChild(_cleanMsg);
        _cleanMsg.Visible = false;   // shown once there's something to say

        _win.Opened += () => Show(_tab);
        // GP and levels change as you play: refresh the shop tab every few seconds while it is open.
        var timer = new Godot.Timer { WaitTime = 3, Autostart = true };
        timer.Timeout += () =>
        {
            if (_win.Visible && _tab == 1 && KitGame.Current is Game g) RefreshShop(g);
            // Bank tabs can be renamed in the game: pick the new names up while the Bank tab is open.
            if (_win.Visible && _tab == 0 && KitGame.Current is Game bg && !_k.TabNames(bg).SequenceEqual(_tabNames)) Refresh();
            if (_win.Visible && _tab == 3 && !Cleanup.Ready) FillCleanup();   // the item data is still downloading, or retrying
        };
        _win.Root.AddChild(timer);
        _k.Changed += () => { if (_win.Visible) Refresh(); };

        _win.SetTours(
            ("基础（从这里开始）", new[]
            {
                new TourStep("货舱的作用", "货舱显示你的仓库值多少，按你设定的规则出售不需要的东西，并在你买得起时购买商店的升级和补给。每个标签页在 [b]导览[/b] 里都有各自的导览。"),
                new TourStep("标签页", "[b]仓库[/b]：你有什么，以及留或卖的规则。[b]清理[/b]：哪些可以放心出售。[b]商店[/b]：购买规则。[b]历史[/b]：货舱售出或购买过的一切。", () => _tabButtons[0].GetParent() as Control, () => Show(0)),
                new TourStep("你的仓库", "所有物品，价值最高的在前。选中一行即可为它设置规则或出售。", () => _table, () => Show(0)),
                new TourStep("按规则出售", "[b]立即按规则出售[/b] 会执行一次所有规则；勾选复选框则会在游戏时每 10 秒执行一次。被锁定的仓库堆叠永远不会出售。", () => _sellRules.GetParent() as Control, () => Show(0)),
            }),
            ("仓库", new[]
            {
                new TourStep("仓库标签页", "与游戏中同名的仓库标签页，以及各自的价值。点击某个标签页只显示它；在游戏里重命名标签页，这里也会跟着变。", () => _tabs, () => Show(0)),
                new TourStep("搜索与筛选", "按名称搜索，或只显示有规则的、无规则的，或卖不出价钱的物品。", () => _search.GetParent() as Control, () => Show(0)),
                new TourStep("你的仓库", "所有物品及其售价、价值、所在标签页和规则。默认选中第一行。", () => _table, () => Show(0)),
                new TourStep("规则", "为选中的物品设置规则：保留一部分、其余出售，或垃圾（全部出售）。[b]立即全部出售[/b] 会立刻卖掉它。", () => _rule.GetParent() as Control, () => Show(0)),
                new TourStep("出售", "你的规则现在会出售哪些内容。[b]立即按规则出售[/b] 执行一次；勾选复选框则在游戏时每 10 秒执行一次。", () => _sellRules.GetParent() as Control, () => Show(0)),
                new TourStep("全部埋葬、全部打开", "埋葬所有可埋葬的物品以换取货币，或打开所有宝箱和包裹。会先显示将消耗和获得什么，确认后才会执行。", () => buryBtn.GetParent() as Control, () => Show(0)),
            }),
            ("清理", new[]
            {
                new TourStep("哪些可以放心出售", "多余的装备、已淘汰的装备，以及没有任何用途的物品，按可折叠的分组列出（点击分组名）。悬停分组名可查看其确切含义。已锁定的堆叠从不列出。", () => _clean, () => Show(3)),
                new TourStep("出售或设置规则", "勾选物品后，立即将它们出售到保留数量，或为它们设置规则，之后由按规则出售处理。", () => _cleanSell.GetParent() as Control, () => Show(3)),
            }),
            ("商店", new[]
            {
                new TourStep("查找购买项", "搜索，筛选现在可买的、升级、物品或有规则的购买项，并选择类别。", () => _shopSearch.GetParent() as Control, () => Show(1)),
                new TourStep("商店", "所有可见的购买项及其价格、是否可购买，以及规则。悬停类别可查看其所属分区。", () => _shop, () => Show(1)),
                new TourStep("规则与购买", "为选中的购买项设置规则（能买就立刻买、只买一次，或保持一定库存），或立即购买。", () => _buyRule.GetParent() as Control, () => Show(1)),
                new TourStep("购买顺序与保留额", "钱不够时哪些规则先买，以及每种货币至少要保留多少。", () => _order.GetParent() as Control, () => Show(1)),
                new TourStep("按规则购买", "你的规则现在会购买什么。[b]立即按规则购买[/b] 执行一次；勾选复选框则每 10 秒执行一次。[b]为所有显示的升级添加购买规则[/b] 需要按两次确认。", () => _buyRules.GetParent() as Control, () => Show(1)),
            }),
            ("历史", new[]
            {
                new TourStep("总计", "货舱今天以及开始使用以来售出和花费的金额。可以只显示销售或只显示购买。", () => _soldTop, () => Show(2)),
                new TourStep("按天查看", "每一笔销售和购买，最新的在前。每天可折叠（点击日期），并汇总当天售出和花费了多少；今天和昨天默认展开。", () => _sold, () => Show(2)),
            }));
    }

    public void Toggle() => _win.Toggle();
    public void SetKeyLabel(string key) => _win.CloseText = key.Length > 0 ? $"关闭 ({key})" : "关闭";

    VBoxContainer Panel(int index)
    {
        var card = new PanelContainer { ThemeTypeVariation = "Card", Visible = index == 0, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var box = new VBoxContainer();
        card.AddChild(box);
        _panels[index] = card;
        _win.Body.AddChild(card);
        return box;
    }

    void Show(int which)
    {
        _tab = which;
        for (int i = 0; i < _panels.Length; i++)
        {
            _panels[i].Visible = i == which;
            _tabButtons[i].SetPressedNoSignal(i == which);
        }
        _win.SetPage("tab" + which);
        Refresh();
    }

    static string Num(double v)
    {
        double a = Math.Abs(v);
        return a >= 1e8 ? $"{v / 1e8:0.##}亿" : a >= 1e4 ? $"{v / 1e4:0.##}万" : $"{v:N0}";
    }

    string TabName(int tab) => tab < 0 ? "Not in bank" : tab < _tabNames.Count ? _tabNames[tab] : $"Tab {tab + 1}";

    string RuleText(string id) =>
        !_k.Book.Keep.TryGetValue(id, out long keep) ? "" : keep == 0 ? "垃圾：全部出售" : $"保留 {keep:N0}，其余出售";

    void Refresh()
    {
        Game? game = KitGame.Current;
        if (game == null) { _summary.Text = "载入角色后即可查看仓库。"; return; }
        _auto.SetPressedNoSignal(_k.Book.Auto);
        _autoBuy.SetPressedNoSignal(_k.Book.AutoBuy);
        _order.Select(_k.Book.MyOrder ? 1 : 0);
        if (_tab == 1) { RefreshShop(game); return; }
        if (_tab == 2) { FillSold(); return; }
        if (_tab == 3) { FillCleanup(); return; }

        _rows = _k.Rows(game, withRules: true);
        var (used, max) = _k.Slots(game);
        _summary.Text = $"已用 {used} / {max} 个格子。仓库全部出售可得 {Num(_rows.Sum(r => r.Worth))} 金币。";

        // One button per bank tab, named as in the game, with what it is worth; click to show just that tab.
        _tabNames = _k.TabNames(game);
        foreach (Node n in _tabs.GetChildren()) { _tabs.RemoveChild(n); n.QueueFree(); }
        var all = Kit.Btn("All tabs", () => { _tabFilter = AllTabs; Refresh(); });
        all.ThemeTypeVariation = "Tab";
        all.ToggleMode = true;
        all.SetPressedNoSignal(_tabFilter == AllTabs);
        _tabs.AddChild(all);
        foreach (var g in _rows.GroupBy(r => r.Tab).OrderBy(g => g.Key < 0 ? int.MaxValue : g.Key))
        {
            int tab = g.Key;
            string amount = tab < 0 ? $"{g.Count()} rule{(g.Count() == 1 ? "" : "s")}" : Num(g.Sum(r => r.Worth));
            var b = Kit.Btn($"{TabName(tab)}  {amount}", () => { _tabFilter = tab; Refresh(); });
            b.Icon = Kit.Icon(g.OrderByDescending(r => r.Worth).First().Item.Icon, 18);
            b.ThemeTypeVariation = "Tab";
            b.ToggleMode = true;
            b.TooltipText = tab < 0 ? $"{g.Count()} rules for items you don't have right now" : $"Tab {tab + 1}: {TabName(tab)}, {g.Count()} stacks worth {Num(g.Sum(r => r.Worth))} GP";
            b.SetPressedNoSignal(_tabFilter == tab);
            _tabs.AddChild(b);
        }

        var due = _k.Due(game);
        _due.Text = _k.Book.Keep.Count == 0
            ? "还没有规则。在表格下方选择物品来设置规则。"
            : due.Count == 0 ? $"{_k.Book.Keep.Count} 条规则。当前没有需要出售的内容。"
            : $"{_k.Book.Keep.Count} 条规则。现在将出售 {due.Count} 个堆叠，约得 {Num(due.Sum(d => d.Sell * d.Row.Price))} 金币。";
        _sellRules.Disabled = due.Count == 0;
        Fill();
    }

    void Fill()
    {
        Game? game = KitGame.Current;
        _table.Clear();
        TreeItem root = _table.CreateItem();
        string q = _search.Text.Trim();
        IEnumerable<Row> rows = _rows.Where(r => _tabFilter == AllTabs || r.Tab == _tabFilter);
        if (q.Length > 0) rows = rows.Where(r => r.Name.Contains(q, StringComparison.OrdinalIgnoreCase));
        rows = _show.Selected switch
        {
            1 => rows.Where(r => _k.Book.Keep.ContainsKey(r.Item.Id)),
            2 => rows.Where(r => !_k.Book.Keep.ContainsKey(r.Item.Id)),
            3 => rows.Where(r => r.Price == 0),
            _ => rows,
        };
        var shownRows = rows.OrderByDescending(r => r.Worth).ThenBy(r => r.Name).ToList();
        if (_selected == null || shownRows.All(r => r.Item.Id != _selected)) _selected = shownRows.FirstOrDefault()?.Item.Id;
        foreach (Row r in shownRows)
        {
            TreeItem t = _table.CreateItem(root);
            t.SetMetadata(0, r.Item.Id);
            t.SetText(0, r.Name);
            t.SetIcon(0, Kit.Icon(r.Item.Icon, 18));
            t.SetText(1, r.Qty.ToString("N0"));
            t.SetText(2, r.Price > 0 ? Num(r.Price) : "无");
            t.SetText(3, r.Worth > 0 ? Num(r.Worth) : "");
            t.SetText(4, TabName(r.Tab));
            t.SetTooltipText(4, r.Tab < 0 ? "You have none; the rule is kept for when you get some" : $"Tab {r.Tab + 1}: {TabName(r.Tab)}");
            t.SetText(5, r.Locked ? "locked, never sold" : RuleText(r.Item.Id));
            t.SetCustomColor(4, Kit.Dim);
            if (r.Locked) t.SetCustomColor(5, Kit.Dim);
            else if (_k.Book.Keep.TryGetValue(r.Item.Id, out long keep)) t.SetCustomColor(5, keep == 0 ? Kit.Gold : Kit.Link);
            if (r.Item.Id == _selected) t.Select(0);
        }
        Select(_selected);
    }

    void Select(string? id)
    {
        _selected = id;
        Row? r = _rows.FirstOrDefault(x => x.Item.Id == id);
        bool on = r != null;
        _rule.Disabled = _apply.Disabled = !on;
        _sellNow.Disabled = !on || r!.Locked || r.Qty == 0;
        if (r == null) { _ruleFor.Text = "选择一个物品，为它设置规则或出售。"; _keep.Visible = false; return; }
        _ruleFor.Text = $"{r.Name}（{r.Qty:N0}，{Num(r.Worth)} 金币）";
        if (!_k.Book.Keep.TryGetValue(r.Item.Id, out long keep)) { _rule.Select(0); _keep.Visible = false; }
        else if (keep == 0) { _rule.Select(2); _keep.Visible = false; }
        else { _rule.Select(1); _keep.Value = keep; _keep.Visible = true; }
        _sellNow.Text = r.Locked ? "已锁定" : $"全部出售，得 {Num(r.Worth)} 金币";
    }

    void SaveRule()
    {
        if (_selected == null) return;
        _k.SetRule(_selected, _rule.Selected switch { 1 => (long)_keep.Value, 2 => 0, _ => null });
    }

    void SellSelected()
    {
        if (_selected == null || KitGame.Current is not Game game) return;
        Row? r = _rows.FirstOrDefault(x => x.Item.Id == _selected);
        if (r == null || r.Locked || r.Qty <= 0) return;
        // Anchor (when installed) backs the save up first, so a sale can be undone.
        Messages.Publish("anchor.backup", $"货舱全部出售 {r.Qty:N0} 个 {r.Name} 前");
        _k.Sell(game, r.Item, r.Qty);
    }

    void FillSold()
    {
        _sold.Clear();
        TreeItem root = _sold.CreateItem();
        var today = _k.Book.Sold.Where(s => s.Time.Date == DateTime.Today).ToList();
        var spent = _k.Book.Bought.Where(b => b.Time.Date == DateTime.Today).ToList();
        _soldTotal.Text = $"今天：售出 {Num(today.Sum(s => s.Gp))} 金币，花费 {Num(spent.Sum(b => b.Gp))} 金币。"
            + $"自开始使用货舱以来：售出 {Num(_k.Book.Sold.Sum(s => s.Gp))} 金币，花费 {Num(_k.Book.Bought.Sum(b => b.Gp))} 金币。";
        int show = _soldShow.Selected;
        var none = Enumerable.Empty<(DateTime Time, string What, long Qty, long Gp, string Paid)>();
        var lines = (show == 2 ? none : _k.Book.Sold.Select(s => (s.Time, What: "出售 " + s.Name + (s.Auto ? "（按规则）" : ""), Qty: s.Qty, Gp: s.Gp, Paid: "")))
            .Concat(show == 1 ? none : _k.Book.Bought.Select(b => (b.Time, What: "购买 " + b.Name + (b.Auto ? "（按规则）" : ""), Qty: (long)b.Qty, Gp: -b.Gp, Paid: b.Cost)))
            .OrderByDescending(l => l.Time).ToList();
        foreach (var day in lines.GroupBy(l => l.Time.Date))
        {
            long gotGp = day.Where(l => l.Gp > 0).Sum(l => l.Gp), paidGp = -day.Where(l => l.Gp < 0).Sum(l => l.Gp);
            var parts = new List<string>();
            if (gotGp > 0) parts.Add($"售出 {Num(gotGp)} 金币");
            if (paidGp > 0) parts.Add($"花费 {Num(paidGp)} 金币");
            if (parts.Count == 0) parts.Add($"{day.Count()} 条记录");
            TreeItem d = Kit.Day(_sold, root, day.Key, string.Join("，", parts), _soldOpen, col: 1);
            foreach (var l in day)
            {
                TreeItem t = _sold.CreateItem(d);
                t.SetText(0, l.Time.ToString("HH:mm"));
                t.SetCustomColor(0, Kit.Dim);
                t.SetText(1, l.What);
                t.SetText(2, l.Qty.ToString("N0"));
                t.SetText(3, l.Gp > 0 ? "+" + Num(l.Gp) : l.Gp < 0 ? "-" + Num(-l.Gp) : "");
                t.SetCustomColor(3, l.Gp >= 0 ? Kit.Gold : Kit.Bad);
                t.SetText(4, l.Paid);
                t.SetCustomColor(4, Kit.Dim);
            }
        }
        if (lines.Count == 0)
        {
            TreeItem t = _sold.CreateItem(root);
            t.SetText(1, _k.Book.Sold.Count == 0 && _k.Book.Bought.Count == 0 ? "货舱尚未售出或购买过任何东西。" : "还没有此类记录。");
            t.SetCustomColor(1, Kit.Dim);
        }
    }

    // ---- shop ----

    static string RuleText(BuyRule r, Offer? o) =>
        r.Item.Length == 0 ? "能买就立刻买" : r.Once ? "只买一次" : $"保持 {r.Keep:N0}" + (o?.Gives != null ? $" {o.Gives.DisplayName}" : "");

    void RefreshShop(Game game)
    {
        _offers = _k.Shop.Offers(game);
        if (_offers.Count == 0) { _shopSummary.Text = "商店尚未载入。"; return; }
        int ready = _offers.Count(o => o.State == State.Ready);
        int rules = _k.Book.Buy.Count;
        _shopSummary.Text = $"现在可购买 {ready} 项，仍有 {_offers.Count(o => o.State == State.Locked)} 项未解锁。{rules} 条商店规则。";

        // Category list, keeping the current pick; rebuilt only when the categories change (an open list stays open).
        var cats = _offers.Select(o => o.Category).Distinct().ToList();
        if (!cats.SequenceEqual(_cats))
        {
            _cats = cats;
            string cat = _shopCat.ItemCount > 0 ? _shopCat.GetItemText(_shopCat.Selected) : "全部类别";
            _shopCat.Clear();
            _shopCat.AddItem("全部类别");
            foreach (string c in cats) _shopCat.AddItem(c);
            for (int i = 0; i < _shopCat.ItemCount; i++) if (_shopCat.GetItemText(i) == cat) _shopCat.Select(i);
        }

        // Reserves: one box per currency you hold; rebuilt only when that set changes, so typing is never cut off.
        if (_reserveFor != _k.Character) { _reserveFor = _k.Character; _reserveKey = ""; }
        var currencies = Shopper.Currencies(game);
        string key = string.Join("|", currencies.Select(c => c.Id));
        if (key != _reserveKey)
        {
            _reserveKey = key;
            foreach (Node n in _reserves.GetChildren()) { _reserves.RemoveChild(n); n.QueueFree(); }
            _reserves.AddChild(Kit.Label("保留不低于：", null, 13));
            foreach (Currency c in currencies)
            {
                string id = c.Id;
                var box = Kit.Spin(new SpinBox { MinValue = 0, MaxValue = 1e15, Value = _k.Shop.Reserve(id), CustomMinimumSize = new Vector2(150, 0) });
                box.Format = Kit.SpinText(suffix: id == Shopper.Gold ? "金币" : c.DisplayNameShort.ToString());
                box.TooltipText = $"商店规则绝不会让你的{c.DisplayName}低于此值。物品类花费绝不低于「规则」中该物品的保留数量。";
                box.ValueChanged += v => _k.SetReserve(id, (long)v);
                _reserves.AddChild(box);
            }
        }

        var (due, waiting) = _k.Shop.Plan(game);
        string wait = waiting.Length > 0 ? $" 正在为 {waiting} 攒钱。" : "";
        _buyDue.Text = _k.Book.Buy.Count == 0
            ? "还没有商店规则。选择一个购买项来设置。"
            : due.Count == 0 ? "当前没有需要按规则购买的内容。" + wait
            : "现在将购买：" + string.Join("，", due.Take(4).Select(d => d.Qty > 1 ? $"{d.Qty} x {d.P.DisplayName}" : d.P.DisplayName.ToString())) + (due.Count > 4 ? $" 等另外 {due.Count - 4} 项" : "") + "。" + wait;
        _buyRules.Disabled = due.Count == 0;
        FillShop();
    }

    IEnumerable<Offer> ShownOffers()
    {
        string q = _shopSearch.Text.Trim();
        IEnumerable<Offer> rows = _offers;
        if (_shopCat.Selected > 0) { string c = _shopCat.GetItemText(_shopCat.Selected); rows = rows.Where(o => o.Category == c); }
        if (q.Length > 0) rows = rows.Where(o => o.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || o.Section.Contains(q, StringComparison.OrdinalIgnoreCase)
            || (o.Gives?.DisplayName.ToString().Contains(q, StringComparison.OrdinalIgnoreCase) ?? false));
        return _shopShow.Selected switch
        {
            0 => rows.Where(o => o.State == State.Ready),
            2 => rows.Where(o => o.Times == 0),
            3 => rows.Where(o => o.Kind == Kind.Upgrade),
            4 => rows.Where(o => o.Kind == Kind.Item),
            5 => rows.Where(o => _k.Book.Buy.ContainsKey(o.P.Id)),
            6 => rows.Where(o => o.Times > 0),
            _ => rows,
        };
    }

    List<string> _shownIds = new();
    List<string> _cats = new();
    string _reserveKey = "", _reserveFor = "";

    void FillShop()
    {
        var shown = ShownOffers().ToList();
        var order = _k.RuleOrder();
        if (_shopShow.Selected == 5 && _k.Book.MyOrder) shown = shown.OrderBy(o => order.IndexOf(o.P.Id)).ToList();
        var ids = shown.Select(o => o.P.Id).ToList();
        UpdateShopButtons(shown);
        // Same rows as last time (after a purchase, or the timer): update them in place, keeping the scroll position.
        if (ids.Count > 0 && ids.SequenceEqual(_shownIds) && _shop.GetRoot() is TreeItem existing)
        {
            int n = 0;
            for (TreeItem? t = existing.GetFirstChild(); t != null && n < shown.Count; t = t.GetNext(), n++) SetShopRow(t, shown[n], order);
            SelectOffer(_offer);
            return;
        }
        _shownIds = ids;
        if (_offer == null || !ids.Contains(_offer)) _offer = shown.FirstOrDefault()?.P.Id;   // the top row starts picked
        _shop.Clear();
        TreeItem root = _shop.CreateItem();
        foreach (Offer o in shown)
        {
            TreeItem t = _shop.CreateItem(root);
            SetShopRow(t, o, order);
            if (o.P.Id == _offer) t.Select(0);
        }
        if (shown.Count == 0)
        {
            TreeItem t = _shop.CreateItem(root);
            t.SetText(0, _shopShow.Selected == 0 ? "当前没有可购买的内容。" : "没有匹配项。");
            t.SetCustomColor(0, Kit.Dim);
        }
        // The pick is always a row in the table, so the buttons never act on a row you cannot see.
        SelectOffer(_offer);
    }

    void SetShopRow(TreeItem t, Offer o, List<string> order)
    {
        t.SetMetadata(0, o.P.Id);
        t.SetText(0, o.Name);
        t.SetTooltipText(0, o.Name);
        // Some purchases have no icon of their own; the item they give always does.
        t.SetIcon(0, Kit.Icon(o.Gives?.Icon ?? o.P.Icon, 18));
        t.SetText(1, o.Category);
        t.SetTooltipText(1, o.Section.Length > 0 ? $"{o.Category}：{o.Section}" : o.Category);
        t.SetCustomColor(1, Kit.Dim);
        t.SetText(2, o.State == State.Owned ? "" : o.Cost);
        t.SetText(3, o.Note);
        t.SetTooltipText(3, o.Note);
        t.SetCustomColor(3, o.State switch { State.Ready => Kit.Good, State.Short => Kit.Gold, _ => Kit.Dim });
        if (_k.Book.Buy.TryGetValue(o.P.Id, out BuyRule? r))
        {
            t.SetText(4, (_k.Book.MyOrder ? $"#{order.IndexOf(o.P.Id) + 1} " : "") + RuleText(r, o));
            t.SetTooltipText(4, t.GetText(4));
            t.SetCustomColor(4, Kit.Link);
        }
        else t.SetText(4, "");
    }

    void UpdateShopButtons(List<Offer> shown) =>
        _ruleAll.Disabled = !shown.Any(o => o.Kind == Kind.Upgrade && o.State != State.Owned && !_k.Book.Buy.ContainsKey(o.P.Id));

    void SelectOffer(string? id)
    {
        _offer = id;
        Offer? o = _offers.FirstOrDefault(x => x.P.Id == id);
        _buyRule.Clear();
        _buyRule.AddItem("无规则", 0);
        if (o == null)
        {
            _offerFor.Text = "选择一个购买项，为它设置规则或购买。";
            _buyRule.Disabled = _saveBuy.Disabled = _buyNow.Disabled = true;
            _up.Visible = _down.Visible = false;
            _buyKeep.Visible = false;
            _buyQty.Visible = false;
            _makeRow.Visible = false;
            return;
        }
        _offerFor.Text = o.Name + (o.Kind == Kind.Item && o.Gives != null && o.PerPack > 1 ? $"（每份 {o.PerPack:N0} 个{o.Gives.DisplayName}）" : "");

        // Only rules that fit: upgrades get "buy as soon as I can", items get "buy once" (not bought yet) or "keep N", others none.
        bool owned = o.State == State.Owned;
        _k.Book.Buy.TryGetValue(o.P.Id, out BuyRule? r);
        if (o.Kind == Kind.Upgrade && (!owned || r != null)) _buyRule.AddItem("能买就立刻买", 1);
        if (o.Kind == Kind.Item && o.Gives != null && (o.Times == 0 || r?.Once == true)) _buyRule.AddItem("能买时立刻买一次", 2);
        if (o.Kind == Kind.Item && o.Gives != null) _buyRule.AddItem($"保持{o.Gives.DisplayName}库存", 3);
        _buyRule.Disabled = _buyRule.ItemCount == 1;
        _buyRule.TooltipText = owned ? "已拥有。" : o.Kind == Kind.Other ? "此购买项不提供物品，只能手动购买。" : "";
        int sel = r == null ? 0 : r.Item.Length == 0 ? 1 : r.Once ? 2 : 3;
        int idx = _buyRule.GetItemIndex(sel);
        _buyRule.Select(idx < 0 ? 0 : idx);
        if (r != null && r.Item.Length > 0 && !r.Once) _buyKeep.Value = r.Keep;
        else if (o.Kind == Kind.Item) _buyKeep.Value = Math.Max(1, o.PerPack);
        _buyKeep.Format = Kit.SpinText("保留", o.Gives?.DisplayName.ToString() ?? "");
        _buyKeep.Visible = _buyRule.GetSelectedId() == 3;
        _saveBuy.Disabled = _buyRule.Disabled;
        var ord = _k.RuleOrder();
        int pos = ord.IndexOf(o.P.Id);
        _up.Visible = _down.Visible = _k.Book.MyOrder && pos >= 0;
        _up.Disabled = pos <= 0;
        _down.Disabled = pos < 0 || pos >= ord.Count - 1;

        _buyQty.Visible = o.Kind != Kind.Upgrade || o.P.DefaultBuyLimit > 1;
        if (!_buyQty.Visible) _buyQty.Value = 1;
        Say(_buyMsg, o.State == State.Locked ? o.Note : "");
        UpdateBuyButton();
        UpdateMake(o, r);
    }

    /// <summary>For an item a skill makes: which skill, and a button to plan making it in Course instead of buying.</summary>
    void UpdateMake(Offer o, BuyRule? r)
    {
        _makeRow.Visible = false;
        if (o.Kind != Kind.Item || o.Gives == null || !Messages.HasListener("course.plan") || KitGame.Current is not Game game) return;
        (string Skill, double PerHour)? maker = null;
        Messages.Publish("course.makes", (o.Gives.Id, (Action<string, double>)((skill, perHour) => maker = (skill, perHour))));
        if (maker is not { } m) return;
        long have = Keeper.Count(game, o.Gives);
        long amount = r != null && r.Item.Length > 0 && !r.Once && r.Keep > have ? r.Keep - have
            : Math.Max(1, (long)_buyQty.Value * Math.Max(1, o.PerPack));
        _makeAmount = (int)Math.Min(amount, 1_000_000);
        string rate = m.PerHour >= 100 ? $"{m.PerHour:N0}" : $"{m.PerHour:0.#}";
        _makeNote.Text = $"{m.Skill}可制作{o.Gives.DisplayName}（基础速度约每小时 {rate} 个）。";
        _makeIt.Text = $"用航线制作 {_makeAmount:N0} 个";
        _makeRow.Visible = true;
    }

    int _makeAmount;

    void MakeSelected()
    {
        Offer? o = _offers.FirstOrDefault(x => x.P.Id == _offer);
        if (o?.Gives == null || _makeAmount <= 0) return;
        string id = o.Gives.Id;
        Messages.Publish("course.plan", (id[(id.IndexOf(':') + 1)..], _makeAmount));
    }

    void UpdateBuyButton()
    {
        Offer? o = _offers.FirstOrDefault(x => x.P.Id == _offer);
        if (o == null || KitGame.Current is not Game game || Shopper.Shop(game) is not { } shop) { _buyNow.Disabled = true; return; }
        int qty = (int)_buyQty.Value;
        int can = o.State is State.Owned or State.Locked ? 0 : _k.Shop.Affordable(shop, o.P);
        _buyNow.Disabled = can < qty;
        _buyNow.Text = o.State == State.Owned ? "已拥有" : o.State == State.Locked ? "未解锁" : $"购买：{Shopper.CostText(o.P, qty)}";
        _buyNow.TooltipText = can < qty && o.State is State.Ready or State.Short
            ? (can == 0 ? "买不起：购买后会低于你的保留额或保留数量。" : $"在不低于保留额的前提下，你最多买得起 {can} 个。")
            : "";
    }

    void SaveBuyRule()
    {
        Offer? o = _offers.FirstOrDefault(x => x.P.Id == _offer);
        if (o == null) return;
        _k.SetBuyRule(o.P.Id, _buyRule.GetSelectedId() switch
        {
            1 => new BuyRule(),
            2 when o.Gives != null => new BuyRule { Item = o.Gives.Id, Once = true },
            3 when o.Gives != null => new BuyRule { Item = o.Gives.Id, Keep = (long)_buyKeep.Value },
            _ => null,
        });
    }

    void RuleAllUpgrades()
    {
        int n = 0;
        foreach (Offer o in ShownOffers().Where(o => o.Kind == Kind.Upgrade && o.State != State.Owned && !_k.Book.Buy.ContainsKey(o.P.Id)).ToList())
        {
            _k.Book.Buy[o.P.Id] = new BuyRule();
            if (!_k.Book.BuyOrder.Contains(o.P.Id)) _k.Book.BuyOrder.Add(o.P.Id);
            n++;
        }
        _k.Commit();
        Say(_buyMsg, n == 0 ? "所有显示的升级都已有规则或已拥有。" : $"已为 {n} 项升级添加「能买就立刻买」规则。");
    }

    void Move(int by)
    {
        if (_offer != null) _k.MoveRule(_offer, by);
    }

    void BuySelected()
    {
        Offer? o = _offers.FirstOrDefault(x => x.P.Id == _offer);
        if (o == null || KitGame.Current is not Game game) return;
        string? err = _k.Shop.Buy(game, o.P, (int)_buyQty.Value);
        Say(_buyMsg, err ?? $"已购买 {o.Name}。");
    }

    Button _cleanSell = null!, _cleanRule = null!, _cleanRetry = null!;

    Label _bulkMsg = null!;
    Button _bulkYes = null!, _bulkNo = null!;
    List<BulkLine>? _bulkLines;
    bool _bulkBury;

    void AskBulk(bool bury)
    {
        if (KitGame.Current is not Game game) return;
        _bulkBury = bury;
        _bulkLines = bury ? Bulk.Buryable(game, _k) : Bulk.Openable(game, _k);
        if (_bulkLines.Count == 0)
        {
            _bulkYes.Visible = _bulkNo.Visible = false;
            Say(_bulkMsg, bury ? "没有可埋葬的物品。" : "没有可打开的物品。");
            return;
        }
        string names = string.Join("、", _bulkLines.Take(5).Select(l => $"{l.Qty:N0} 个{l.Name}")) + (_bulkLines.Count > 5 ? $" 等另外 {_bulkLines.Count - 5} 项" : "");
        string gain = bury ? "，可获得 " + string.Join("、", _bulkLines.GroupBy(l => l.Currency).Select(g => $"{g.Sum(l => l.Gain):N0} {g.Key}")) : "";
        Say(_bulkMsg, (bury ? "埋葬 " : "打开 ") + names + gain + "？");
        _bulkYes.Text = bury ? "埋葬" : "打开";
        _bulkYes.Visible = _bulkNo.Visible = true;
    }

    void DoBulk()
    {
        _bulkYes.Visible = _bulkNo.Visible = false;
        if (KitGame.Current is not Game game || _bulkLines == null) return;
        Say(_bulkMsg, _bulkBury ? Bulk.BuryAll(game, _bulkLines) : Bulk.OpenAll(game, _bulkLines));
        _bulkLines = null;
        Refresh();
    }

    static void Say(Label l, string text) { l.Text = text; l.Visible = text.Length > 0; }

    static T WithTip<T>(T c, string tip) where T : Control { c.TooltipText = tip; return c; }

    void FillCleanup()
    {
        Game? game = KitGame.Current;
        _clean.Clear();
        TreeItem root = _clean.CreateItem();
        if (game == null) { _cleanSummary.Text = "载入角色后即可查看仓库。"; _cleanRows.Clear(); UpdateCleanButtons(); return; }
        if (!Cleanup.Ready)
        {
            Cleanup.Retry(now: false);
            _cleanSummary.Text = Cleanup.Loading ? $"正在获取物品数据（{Cleanup.State}）…"
                : "无法获取物品数据。清理功能需要本机运行星盘工具，或需要联网（从 Wiki 下载 cleanup.json）。每分钟会重试一次；点「重试」可立即重试。";
            _cleanRetry.Visible = !Cleanup.Loading;
            _cleanRows.Clear();
            UpdateCleanButtons();
            return;
        }
        _cleanRetry.Visible = false;
        _cleanRows = Cleanup.Rows(game, _k.Rows(game));   // bank stacks only
        _cleanTicked.IntersectWith(_cleanRows.Select(r => r.Bank.Item.Id));
        _cleanSummary.Text = _cleanRows.Count == 0
            ? "没有可清理的内容：没有多余或已淘汰的装备，也没有闲置物品。"
            : $"有 {_cleanRows.Count} 件物品可以出售，共 {Num(_cleanRows.Sum(r => r.Worth))} 金币。点击分组可折叠，悬停分组名可查看含义；已锁定的堆叠从不列出。";
        TreeItem head = root;
        foreach (CleanRow r in _cleanRows)
        {
            if (head == root || head.GetMetadata(0).AsString() != "group:" + r.Group)
            {
                var members = _cleanRows.Where(x => x.Group == r.Group).ToList();
                head = _clean.CreateItem(root);
                head.SetMetadata(0, "group:" + r.Group);
                head.SetText(0, (r.Group switch { "spare" => "多余装备", "outgrown" => "已淘汰装备", _ => "闲置物品" })
                    + $"（{members.Count} 件，{Num(members.Sum(x => x.Worth))} 金币）");
                head.SetCustomColor(0, Kit.Parchment);
                head.Collapsed = _cleanOpen.TryGetValue("group:" + r.Group, out bool open) && !open;
                head.SetTooltipText(0, r.Group switch
                {
                    "spare" => "份数超过你能同时穿戴的数量（一个，或两枚戒指）。只保留你能穿戴的数量。",
                    "outgrown" => "你拥有的另一件装备（在仓库里或已穿戴）在每一项属性上都不逊色且至少一项更好。带有额外加成或属于套装的装备从不列出。",
                    _ => "没有配方、商店、升级、任务或目标用到它，它本身也没有任何作用。",
                });
                for (int c = 1; c < 5; c++) head.SetSelectable(c, false);
            }
            TreeItem t = _clean.CreateItem(head);
            t.SetCellMode(0, TreeItem.TreeCellMode.Check);
            t.SetEditable(0, true);
            t.SetChecked(0, _cleanTicked.Contains(r.Bank.Item.Id));
            t.SetText(0, r.Bank.Name);
            t.SetMetadata(0, r.Bank.Item.Id);
            t.SetIcon(0, Kit.Icon(r.Bank.Item.Icon, 18));
            string rule = RuleText(r.Bank.Item.Id);
            t.SetText(1, r.Why + (rule.Length > 0 ? $"（规则：{rule}）" : ""));
            t.SetCustomColor(1, Kit.Dim);
            t.SetText(2, r.Bank.Qty.ToString("N0"));
            t.SetText(3, r.Keep.ToString("N0"));
            t.SetText(4, Num(r.Worth));
            t.SetCustomColor(4, Kit.Gold);
        }
        UpdateCleanButtons();
    }

    void UpdateCleanButtons()
    {
        var picked = _cleanRows.Where(r => _cleanTicked.Contains(r.Bank.Item.Id)).ToList();
        _cleanSell.Disabled = _cleanRule.Disabled = picked.Count == 0;
        _cleanSell.Text = picked.Count == 0 ? "出售已勾选" : $"出售 {picked.Count} 件，得 {Num(picked.Sum(r => r.Worth))} 金币";
    }

    void SellTicked()
    {
        if (KitGame.Current is not Game game) return;
        int n = 0;
        long gp = 0;
        var picked = _cleanRows.Where(r => _cleanTicked.Contains(r.Bank.Item.Id)).ToList();
        if (picked.Count > 0) Messages.Publish("anchor.backup", $"货舱出售 {picked.Count} 项清理物品前");
        foreach (CleanRow r in picked)
        {
            long got = _k.Sell(game, r.Bank.Item, r.Sell);
            if (got >= 0) { n++; gp += got; }
        }
        _cleanTicked.Clear();
        _cleanMsg.Visible = true;
        _cleanMsg.Text = n == 0 ? "没有出售任何物品。" : $"已出售 {n} 件物品，得 {Num(gp)} 金币。可在「历史」页查看。";
        FillCleanup();
    }

    void RuleTicked()
    {
        var picked = _cleanRows.Where(r => _cleanTicked.Contains(r.Bank.Item.Id)).ToList();
        foreach (CleanRow r in picked) _k.SetRule(r.Bank.Item.Id, r.Keep);
        _cleanMsg.Visible = true;
        _cleanMsg.Text = $"已保存 {picked.Count} 条规则。在「仓库」页点「立即按规则出售」即可出售它们；勾选其复选框可每 10 秒自动执行。";
        FillCleanup();
    }

    void Report((int Bought, string Text) r) =>
        Say(_buyMsg, r.Bought == 0 ? "没有购买任何物品。" : "已购买：" + r.Text + "。");
}
