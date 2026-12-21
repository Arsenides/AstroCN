using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using Godot;
using MelvorModLoader;
using Astrolabe.UI;

namespace Astrolabe.Deckhand;

/// <summary>F3: the passive chores (ranching, the grain mill, farming notices) and what was done.</summary>
sealed class DeckhandWindow
{
    readonly Hand _h;
    readonly KitWindow _win;
    readonly Label _ranchState, _millState;
    readonly CheckBox _pet, _repair, _fill, _restart, _alerts;
    readonly OptionButton _product;
    List<Hand.MillRecipe> _recipes = new();
    string _productKey = "";
    readonly SpinBox _below, _reserve;
    readonly Button _repairNow, _petNow;
    readonly GridContainer _millGrid;
    readonly Tree _log;
    readonly Control _millRules;
    readonly Dictionary<string, bool> _logOpen = new();
    bool _filling;
    string _millKey = "";

    public DeckhandWindow(Hand h)
    {
        _h = h;
        _win = new KitWindow("Deckhand", "照料畜牧、磨坊与农务", new Vector2(820, 0));
        _win.SetHelp(Help.Text);

        // ---- ranching ----
        var ranch = Card("畜牧");
        _ranchState = Kit.Label("", null, 13);
        _ranchState.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _ranchState.CustomMinimumSize = new Vector2(760, 0);
        ranch.AddChild(_ranchState);
        _pet = Check("动物想被抚摸时自动抚摸", c => c.Pet = _pet!.ButtonPressed);
        _pet.TooltipText = "抚摸能提升动物的幸福度；水手会在动物需要时立刻去做。";
        _petNow = Kit.Btn("立即全部抚摸", () => { if (KitGame.Current is Game g) { var r = Hand.Ranch(g); r?.PetAllAnimals(); Refresh(); } });
        ranch.AddChild(Kit.Row(_pet, Kit.Spacer(), _petNow));
        _repair = Check("围栏维护度低于以下值时自动修复", c => c.Repair = _repair!.ButtonPressed);
        _below = Kit.Spin(new SpinBox { MinValue = 1, MaxValue = 99, Format = Kit.SpinText(suffix: "%"), CustomMinimumSize = new Vector2(100, 0) });
        _below.ValueChanged += v => Set(c => c.RepairBelow = (int)v);
        _reserve = Kit.Spin(new SpinBox { MinValue = 0, MaxValue = 1e12, Format = Kit.SpinText("至少保留", "金币"), CustomMinimumSize = new Vector2(230, 0) });
        _reserve.ValueChanged += v => Set(c => c.GpReserve = (long)v);
        _reserve.TooltipText = "按规则修复时，金币不会低于这个数。";
        _repairNow = Kit.Btn("立即全部修复", () => { if (KitGame.Current is Game g) { _h.DoRanch(g, true); Refresh(); } });
        ranch.AddChild(Kit.Row(_repair, _below, _reserve, Kit.Spacer(), _repairNow));
        ranch.AddChild(Kit.Indent(Kit.Hint("修复费用从仓库扣除，且金币永远不会低于你设定的保留值。", 600), 28));

        // ---- grain mill ----
        var mill = Card("谷物磨坊");
        _millState = Kit.Label("", null, 13);
        mill.AddChild(_millState);
        // The mill's product: switching stops the mill, collects, picks, and starts it again (as the game asks).
        _product = new OptionButton { CustomMinimumSize = new Vector2(320, 0) };
        _product.ItemSelected += i =>
        {
            if (_filling || KitGame.Current is not Game g || i < 0 || i >= _recipes.Count) return;
            string why = _h.SwitchMill(g, _recipes[(int)i].Active);
            if (why.Length > 0) _millState.Text = why;
            Refresh();
        };
        _restart = Check("原料耗尽停止后自动重启磨坊", c => c.MillRestart = _restart!.ButtonPressed);
        mill.AddChild(Kit.Row(Kit.Label("生产", null, 13, "Dim"), _product));
        mill.AddChild(Kit.WithHint(_restart, "谷物补上后（来自仓库或农场），磨坊会自动重启。"));
        _fill = Check("从仓库自动补充磨坊原料", c => { c.MillFill = _fill!.ButtonPressed; MillDim(); });
        mill.AddChild(Kit.WithHint(_fill, "勾选的谷物会在磨坊有空位时放入；「仓库保留」会留下指定数量不动。"));
        _millGrid = new GridContainer { Columns = 5 };
        _millGrid.AddThemeConstantOverride("h_separation", 14);
        _millRules = Kit.Indent(_millGrid, 28);
        mill.AddChild(_millRules);

        // ---- farming ----
        var farm = Card("农务");
        _alerts = Check("农务需要我处理时提醒我", c => c.FarmAlerts = _alerts!.ButtonPressed);
        farm.AddChild(Kit.WithHint(_alerts, "配合信标：自动化或自动种植付不起费用、收获时仓库已满，或堆肥耗尽时发出提醒。"));

        // ---- log ----
        var logCard = Card("水手做过的事");
        _log = new Tree { Columns = 2, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, CustomMinimumSize = new Vector2(0, 70) };
        _log.SetColumnExpand(0, false);
        _log.SetColumnCustomMinimumWidth(0, 70);
        Kit.FoldDays(_log, _logOpen);
        logCard.AddChild(_log);

        _win.Opened += Refresh;
        _h.Changed += () => { if (_win.Visible) Refresh(); };
        var timer = new Godot.Timer { WaitTime = 3, Autostart = true };
        timer.Timeout += () => { if (_win.Visible) Refresh(); };
        _win.Root.AddChild(timer);

        _win.SetTour(
            new TourStep("水手做什么", "水手会处理那些琐碎的日常维护，不用你一直盯着：在畜牧里抚摸和修复围栏、让谷物磨坊持续运转，并在农务出问题时提醒你。"),
            new TourStep("畜牧", "动物想被抚摸时自动抚摸，围栏维护度过低前自动修复。修复永远不会让金币低于你设定的保留值。", () => ranch.GetParent() as Control),
            new TourStep("谷物磨坊", "选择磨坊生产什么；切换时会自动帮你停下并收取产物。水手还可以自动重启磨坊并从仓库补充原料。", () => mill.GetParent() as Control),
            new TourStep("农务", "安装信标后，自动化付不起费用、收获时仓库已满或堆肥耗尽时会收到提醒。", () => farm.GetParent() as Control),
            new TourStep("做过的事", "本次会话中水手执行的每项操作，按天分组，最新的排在最前。", () => _log));
    }

    public void Toggle() => _win.Toggle();
    public void SetKeyLabel(string key) => _win.CloseText = key.Length > 0 ? $"关闭 ({key})" : "关闭";

    VBoxContainer Card(string title)
    {
        var card = new PanelContainer { ThemeTypeVariation = "Card" };
        var box = new VBoxContainer();
        card.AddChild(box);
        box.AddChild(Kit.Label(title, Kit.Parchment, 15, "Heading"));
        _win.Body.AddChild(card);
        return box;
    }

    CheckBox Check(string text, Action<Chores> set) => Kit.Check(text, false, _ => Set(set));

    /// <summary>The grain rules only matter while the mill is kept stocked: dim them when it isn't.</summary>
    void MillDim()
    {
        bool on = _h.Chores.MillFill;
        _millRules.Modulate = on ? Colors.White : new Color(1, 1, 1, 0.45f);
        foreach (var cell in _cells.Values) { cell.Fill.Disabled = !on; cell.Leave.Editable = on; }
    }

    void Set(Action<Chores> change)
    {
        if (_filling) return;
        change(_h.Chores);
        _h.Save();
    }

    void Refresh()
    {
        Game? game = KitGame.Current;
        _filling = true;
        try
        {
            Chores c = _h.Chores;
            _pet.SetPressedNoSignal(c.Pet);
            _repair.SetPressedNoSignal(c.Repair);
            _fill.SetPressedNoSignal(c.MillFill);
            _restart.SetPressedNoSignal(c.MillRestart);
            _alerts.SetPressedNoSignal(c.FarmAlerts);
            if (!_below.GetLineEdit().HasFocus()) _below.SetValueNoSignal(c.RepairBelow);
            if (!_reserve.GetLineEdit().HasFocus()) _reserve.SetValueNoSignal(c.GpReserve);

            if (game == null)
            {
                _ranchState.Text = _millState.Text = "请先载入角色。";
                return;
            }

            var r = _h.Ranching(game);
            _ranchState.Text = r == null || r.Enclosures == 0
                ? "尚未建造任何围栏。"
                : $"{r.Enclosures} 个围栏，最低维护度 {r.LowestMaintenance:P0}。"
                  + (r.WantPets > 0 ? $"{r.WantPets} 只动物等待抚摸。" : "没有动物需要抚摸。")
                  + (r.CanRepair ? $"现在全部修复需要 {r.RepairCost} 金币。" : "没有需要修复的项目。")
                  + (_h.Blocked.Count > 0 ? "\n无法修复：" + string.Join("；", _h.Blocked) + "。" : "");
            // Green when nothing needs you, yellow when something does.
            bool ranchNeeds = _h.Blocked.Count > 0 || (r != null && r.Enclosures > 0 && (r.LowestMaintenance * 100 < c.RepairBelow || (r.WantPets > 0 && !c.Pet)));
            _ranchState.Modulate = r == null || r.Enclosures == 0 ? Kit.Dim : ranchNeeds ? Kit.Gold : Kit.Good;
            _petNow.Disabled = r == null || r.WantPets == 0;
            _repairNow.Disabled = r == null || !r.CanRepair;

            var m = _h.MillState(game);
            if (m == null) { _millState.Text = "尚未拥有谷物磨坊。"; _millState.Modulate = Kit.Dim; ClearGrid(); }
            else
            {
                var (recipe, active, rows) = m.Value;
                var recipes = _h.MillRecipes(game);
                // Rebuilt only when something changed, so an open list isn't closed by the refresh.
                string key = string.Join("|", recipes.Select(x => $"{x.Name}:{x.Unlocked}")) + "#" + recipe;
                if (key != _productKey)
                {
                _productKey = key;
                _recipes = recipes;
                _product.Clear();
                int sel = -1;
                for (int i = 0; i < _recipes.Count; i++)
                {
                    var rec = _recipes[i];
                    _product.AddItem(rec.Unlocked ? $"{rec.Name}（消耗 {rec.Uses}）" : $"{rec.Name}（需要 {rec.Needs}）", i);
                    _product.SetItemDisabled(i, !rec.Unlocked);
                    if (rec.Name == recipe) sel = i;
                }
                _product.Select(sel);
                if (sel < 0) _product.Text = "请选择产物";
                }
                _millState.Text = recipe.Length == 0 ? "未选择产物：选一个即可启动磨坊。" : $"{recipe}：{(active ? "运行中" : "已停止")}。产物直接进入仓库。";
                _millState.Modulate = recipe.Length > 0 && active ? Kit.Good : Kit.Gold;
                FillGrid(rows);
                MillDim();
            }

            FillLog();
        }
        finally { _filling = false; }
    }

    int _logShown = -1;

    /// <summary>What Deckhand did, by day, as tall as it needs to be (rebuilt only when something new happened).</summary>
    void FillLog()
    {
        if (_logShown == _h.Log.Count && _log.GetRoot() != null) return;
        _logShown = _h.Log.Count;
        _log.Clear();
        TreeItem root = _log.CreateItem();
        foreach (var day in _h.Log.GroupBy(d => d.Time.Date))
        {
            TreeItem d = Kit.Day(_log, root, day.Key, $"{day.Count()} 项操作", _logOpen, col: 1);
            foreach (Done x in day)
            {
                TreeItem r = _log.CreateItem(d);
                r.SetText(0, x.Time.ToString("HH:mm"));
                r.SetCustomColor(0, Kit.Dim);
                r.SetText(1, x.Text);
                r.SetTooltipText(1, x.Text);
            }
        }
        if (_h.Log.Count == 0)
        {
            TreeItem r = _log.CreateItem(root);
            r.SetText(1, "本次会话尚无记录。");
            r.SetCustomColor(1, Kit.Dim);
        }
        Kit.FitRows(_log, 70, 320);
    }

    void ClearGrid()
    {
        foreach (Node n in _millGrid.GetChildren()) { _millGrid.RemoveChild(n); n.QueueFree(); }
        _millKey = "";
    }

    readonly Dictionary<string, (Label Mill, Label Bank, CheckBox Fill, SpinBox Leave)> _cells = new();

    void FillGrid(List<Hand.MillRow> rows)
    {
        // Built once per set of grains; after that only the numbers change (typing in a box is never interrupted).
        string key = string.Join("|", rows.Select(r => r.Item.Id));
        if (key != _millKey)
        {
            ClearGrid();
            _cells.Clear();
            _millKey = key;
            foreach (string h in new[] { "谷物", "磨坊内", "仓库内", "补充", "仓库保留" })
                _millGrid.AddChild(Kit.Label(h, Kit.Parchment, 13));
            foreach (var row in rows)
            {
                string id = row.Item.Id;
                var name = Kit.Label(row.Item.DisplayName.ToString(), null, 13);
                var icon = new HBoxContainer();
                icon.AddChild(new TextureRect { Texture = Kit.Icon(row.Item.Icon, 18), StretchMode = TextureRect.StretchModeEnum.KeepCentered });
                icon.AddChild(name);
                var inMill = Kit.Label("", null, 13);
                var inBank = Kit.Label("", null, 13, "Dim");
                var fill = new CheckBox();
                var leave = Kit.Spin(new SpinBox { MinValue = 0, MaxValue = 1e9, CustomMinimumSize = new Vector2(130, 0) });
                fill.Toggled += on => { if (!_filling) { var rule = Rule(id); rule.Fill = on; _h.SetMillRule(id, rule); } };
                leave.ValueChanged += v => { if (!_filling) { var rule = Rule(id); rule.LeaveInBank = (long)v; _h.SetMillRule(id, rule); } };
                _millGrid.AddChild(icon);
                _millGrid.AddChild(inMill);
                _millGrid.AddChild(inBank);
                _millGrid.AddChild(fill);
                _millGrid.AddChild(leave);
                _cells[id] = (inMill, inBank, fill, leave);
            }
        }
        foreach (var row in rows)
        {
            if (!_cells.TryGetValue(row.Item.Id, out var cell)) continue;
            MillItem rule = Rule(row.Item.Id);
            cell.Mill.Text = row.Room > 0 ? $"{row.InMill:N0}（可再放 {row.Room:N0}）" : $"{row.InMill:N0}（已满）";
            cell.Bank.Text = row.InBank.ToString("N0");
            cell.Fill.SetPressedNoSignal(rule.Fill);
            if (!cell.Leave.GetLineEdit().HasFocus()) cell.Leave.SetValueNoSignal(rule.LeaveInBank);
        }
    }

    MillItem Rule(string id) => _h.Chores.Mill.TryGetValue(id, out MillItem? r) ? r : new MillItem();
}
