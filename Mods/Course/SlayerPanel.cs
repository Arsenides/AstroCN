using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Data.Currencies;
using Godot;
using MelvorModLoader;
using Astrolabe.UI;

namespace Astrolabe.Course;

/// <summary>
/// The Slayer tab: every master's task and progress, extend and reroll by hand, and the rules a "Slayer tasks" step
/// (or, if asked, Course all the time) follows: extend a master's tasks, reroll monsters you skip, keep a coin reserve.
/// </summary>
sealed class SlayerPanel
{
    readonly Queue _q;
    readonly Label _coins, _note, _sel;
    readonly SpinBox _reserve;
    readonly Tree _table;
    readonly Button _extend, _reroll, _fight;
    readonly CheckBox _autoExtend, _gameAuto, _rerollLocked, _always;
    readonly SearchPicker _skipPick;
    /// <summary>For the tour.</summary>
    public Control Table => _table;
    public Control Buttons { get; private set; } = null!;
    public Control Rules { get; private set; } = null!;
    readonly HFlowContainer _skipList;
    string? _master;
    List<SlayerTask> _tasks = new();
    bool _filling;
    string _rowsSig = "", _skipSig = "\u0001";   // what the table rows and the skip buttons were last built from

    public SlayerPanel(Queue q, VBoxContainer box)
    {
        _q = q;
        _coins = Kit.Label("", null, 14);
        _reserve = Kit.Spin(new SpinBox { MinValue = 0, MaxValue = 1e12, Format = Kit.SpinText(suffix: "硬币"), CustomMinimumSize = new Vector2(200, 0) });
        _reserve.ValueChanged += v => { if (!_filling) _q.SetOption(s => s.SlayerReserve = (long)v); };
        _reserve.TooltipText = "按规则进行的刷新与延长绝不会让屠杀者硬币低于此值。手动「延长」与「刷新」按钮不受此限制。";
        box.AddChild(Kit.Row(Kit.Label("你拥有", null, 13, "Dim"), _coins));

        _table = new Tree
        {
            Columns = 6, ColumnTitlesVisible = true, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row,
            CustomMinimumSize = new Vector2(0, 220), SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        string[] cols = { "大师", "任务", "击杀", "延长", "刷新", "规则" };
        int[] widths = { 140, 280, 110, 150, 150, 220 };
        for (int c = 0; c < cols.Length; c++)
        {
            _table.SetColumnTitle(c, cols[c]);
            _table.SetColumnTitleAlignment(c, HorizontalAlignment.Left);
            _table.SetColumnCustomMinimumWidth(c, widths[c]);
            _table.SetColumnExpand(c, c is 1 or 5);
        }
        _table.ItemSelected += () => { _master = _table.GetSelected()?.GetMetadata(0).AsString(); Select(); };
        box.AddChild(_table);

        _sel = Kit.Label("", null, 14);
        _sel.CustomMinimumSize = new Vector2(140, 0);
        _extend = Kit.Btn("延长", () => Do(t => Slayer.Extend(KitGame.Current!, t), "已延长"));
        _reroll = Kit.Btn("刷新", () => Do(t => Slayer.Reroll(KitGame.Current!, t), "已刷新"));
        _fight = Kit.Btn("立即开打", Fight);
        _fight.TooltipText = "立即开始打该任务对应的怪物（不通过队列）。";
        _autoExtend = new CheckBox { Text = "按规则延长其任务" };
        _autoExtend.TooltipText = "该大师每派发一个新任务就立即延长（保留硬币储备）。";
        _autoExtend.Toggled += on => { if (!_filling && _master != null) _q.SetOption(s => { if (on) s.SlayerExtend.Add(_master); else s.SlayerExtend.Remove(_master); }); Fill(); };
        _gameAuto = new CheckBox { Text = "游戏的自动屠杀者" };
        _gameAuto.TooltipText = "游戏自身的设置：当你在战斗中完成该大师的任务时，游戏会在同一地点自动接下一个任务。";
        _gameAuto.Toggled += on => { if (!_filling && Current() is SlayerTask t) { t.Master.AutoSlayerEnabled = on; Fill(); } };
        _autoExtend.SizeFlagsHorizontal = _gameAuto.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        box.AddChild(Buttons = Kit.Row(_sel, _extend, _reroll, _fight, Kit.Spacer(), _autoExtend, _gameAuto));

        // The rules a Slayer tasks step follows, together.
        box.AddChild(Kit.Label("规则", null, 15, "Heading"));
        var rules = new VBoxContainer();
        rules.AddThemeConstantOverride("separation", 8);
        rules.AddChild(Kit.Row(Kit.Label("屠杀者硬币绝不低于", null, 13), _reserve));

        // Monsters to reroll whenever they come up.
        _skipPick = new SearchPicker(280) { Placeholder = "选择怪物", AutoSelect = false };
        var add = Kit.Btn("总是刷新它", AddSkip);
        add.TooltipText = "每当有大师派发此怪物作为任务时就刷新它（保留硬币储备）。屠杀者任务步骤绝不会去打它。";
        _skipPick.Button.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        rules.AddChild(Kit.Row(Kit.Label("总是刷新", null, 13), _skipPick.Button, add));
        _skipList = new HFlowContainer();
        _skipList.AddThemeConstantOverride("h_separation", 6);
        rules.AddChild(_skipList);

        _rerollLocked = new CheckBox { Text = "刷新位于我尚无法进入区域的任务", SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        _rerollLocked.Toggled += on => { if (!_filling) _q.SetOption(s => s.SlayerRerollLocked = on); };
        _always = new CheckBox { Text = "始终应用这些规则，而非仅在屠杀者任务步骤期间", SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        _always.Toggled += on => { if (!_filling) _q.SetOption(s => s.SlayerAlways = on); };
        rules.AddChild(_rerollLocked);
        rules.AddChild(_always);
        var indent = new MarginContainer();
        indent.AddThemeConstantOverride("margin_left", 12);
        indent.AddChild(rules);
        box.AddChild(indent);
        Rules = indent;

        _note = Kit.Label("「[i]屠杀者任务[/i]」步骤（添加步骤 → 战斗 → 屠杀者任务）会去打你能打的最高阶大师的任务，完成一个后转向下一个，并遵循这些规则。它自行切换任务，因此游戏的自动屠杀者开着或关着都可以。", null, 12, "Dim");
        _note.Text = _note.Text.Replace("[i]", "").Replace("[/i]", "");
        _note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _note.CustomMinimumSize = new Vector2(860, 0);
        box.AddChild(_note);

        // Kills tick up while you fight: keep the table current while the tab is open.
        var timer = new Godot.Timer { WaitTime = 2, Autostart = true };
        timer.Timeout += () => { if (box.IsVisibleInTree()) Fill(); };
        box.AddChild(timer);
    }

    SlayerTask? Current() => _tasks.FirstOrDefault(t => t.MasterId == _master);

    public void Refresh()
    {
        Game? game = KitGame.Current;
        if (game == null) return;
        var monsters = Catalog.Skills(game).Where(s => Gear.IsCombat(game, s.Id)).SelectMany(s => s.Actions)
            .Where(a => a.Ref.Area != a.Ref.Target)
            .GroupBy(a => a.Ref.Target).Select(g => g.First())
            .Select(a => new PickItem(a.Ref.Target, a.Name[..(a.Name.LastIndexOf("（") is int i && i > 0 ? i : a.Name.Length)], a.Icon))
            .OrderBy(p => p.Text).ToList();
        _skipPick.SetItems(monsters);
        Fill();
    }

    void Fill()
    {
        Game? game = KitGame.Current;
        if (game == null) return;
        _filling = true;
        try
        {
            var st = _q.State;
            _tasks = Slayer.Tasks(game);
            Currency? coin = _tasks.FirstOrDefault()?.Reroll.Currency;
            _coins.Text = coin == null ? "尚未解锁任何屠杀者大师。" : $"{Slayer.Have(game, coin):N0} {coin.DisplayName}";
            if (!_reserve.GetLineEdit().HasFocus()) _reserve.SetValueNoSignal(st.SlayerReserve);
            _rerollLocked.SetPressedNoSignal(st.SlayerRerollLocked);
            _always.SetPressedNoSignal(st.SlayerAlways);

            if (_master == null || _tasks.All(t => t.MasterId != _master)) _master = _tasks.FirstOrDefault()?.MasterId;
            // The same masters as last time (every 2 s while the tab is open): change the rows in place, so the row
            // under the mouse keeps its tooltip and the selection stays put. Otherwise build the table again.
            string rowsSig = string.Join("|", _tasks.Select(t => t.MasterId));
            bool rebuild = rowsSig != _rowsSig || _table.GetRoot() == null;
            _rowsSig = rowsSig;
            if (rebuild) { _table.Clear(); _table.CreateItem(); }
            TreeItem root = _table.GetRoot();
            for (int ti = 0; ti < _tasks.Count; ti++)
            {
                SlayerTask t = _tasks[ti];
                TreeItem r = rebuild ? _table.CreateItem(root) : root.GetChild(ti);
                r.SetMetadata(0, t.MasterId);
                r.SetText(0, t.MasterName);
                r.SetIcon(0, Kit.Icon(t.Master.Data.Icon, 18));
                r.SetText(1, t.Enemy == null ? "无任务" : $"{t.EnemyName}（{t.AreaName}）{(t.Locked ? "，区域未解锁" : "")}");
                if (t.Locked || (t.Enemy != null && st.SlayerSkip.Contains(t.Enemy.Id))) r.SetCustomColor(1, Kit.Gold); else r.ClearCustomColor(1);
                r.SetText(2, t.Enemy == null ? "" : $"{t.Done:N0} / {t.Length:N0}");
                r.SetText(3, t.Extended ? "已延长" : Slayer.CostText(t.Extend));
                r.SetCustomColor(3, t.Extended ? Kit.Dim : Kit.Text);
                r.SetText(4, Slayer.CostText(t.Reroll));
                var rules = new List<string>();
                if (st.SlayerExtend.Contains(t.MasterId)) rules.Add("按规则延长");
                if (t.GameAuto) rules.Add("已开启游戏自动屠杀者");
                r.SetText(5, string.Join("，", rules));
                r.SetCustomColor(5, Kit.Dim);
                if (rebuild && t.MasterId == _master) r.Select(0);
            }
            if (rebuild && _tasks.Count == 0)
            {
                TreeItem r = _table.CreateItem(root);
                r.SetText(0, "尚未解锁任何屠杀者大师。");
                r.SetCustomColor(0, Kit.Dim);
            }

            // The skip buttons only when the list changed (they are rebuilt from scratch).
            string skipSig = string.Join("|", st.SlayerSkip.OrderBy(x => x));
            if (skipSig == _skipSig && !rebuild) { Select(); return; }
            _skipSig = skipSig;
            foreach (Node n in _skipList.GetChildren()) { _skipList.RemoveChild(n); n.QueueFree(); }
            var names = Catalog.Skills(game).Where(s => Gear.IsCombat(game, s.Id)).SelectMany(s => s.Actions)
                .GroupBy(a => a.Ref.Target).ToDictionary(g => g.Key, g => g.First());
            foreach (string id in st.SlayerSkip.OrderBy(x => x))
            {
                string name = names.TryGetValue(id, out var a) ? a.Name[..(a.Name.LastIndexOf("（") is int i && i > 0 ? i : a.Name.Length)] : Catalog.Local(id);
                string skip = id;
                var b = Kit.Btn(name + "  ×", () => _q.SetOption(s => s.SlayerSkip.Remove(skip)));
                b.TooltipText = "停止刷新此怪物";
                if (names.TryGetValue(id, out var a2)) b.Icon = Kit.Icon(a2.Icon, 18);
                _skipList.AddChild(b);
            }
            if (st.SlayerSkip.Count == 0) _skipList.AddChild(Kit.Label("还没有怪物。从上方选一个，每当有大师派发它就刷新。", null, 12, "Dim"));
            Select();
        }
        finally { _filling = false; }
    }

    void Select()
    {
        bool was = _filling;
        _filling = true;
        SlayerTask? t = Current();
        bool on = t != null;
        _extend.Disabled = !on || t!.Enemy == null || t.Extended;
        _reroll.Disabled = !on || t!.Enemy == null;
        _fight.Disabled = !on || t!.Fight == null || t.Locked;
        _autoExtend.Disabled = _gameAuto.Disabled = !on;
        _extend.Text = on && !t!.Extended ? $"延长（{Slayer.CostText(t.Extend)}）" : "延长";
        _reroll.Text = on ? $"刷新（{Slayer.CostText(t!.Reroll)}）" : "刷新";
        _autoExtend.SetPressedNoSignal(on && _q.State.SlayerExtend.Contains(t!.MasterId));
        _gameAuto.SetPressedNoSignal(on && t!.GameAuto);
        _sel.Text = on ? t!.MasterName : "";
        _filling = was;
    }

    void Do(Func<SlayerTask, string> act, string done)
    {
        if (Current() is not SlayerTask t) return;
        string why = act(t);
        _q.Note(why.Length == 0 ? $"屠杀者：{done} {t.EnemyName}（来自 {t.MasterName}）" : $"屠杀者：{t.MasterName}：{why}");
        Fill();
    }

    void Fight()
    {
        if (Current() is not SlayerTask t || t.Fight == null || KitGame.Current is not Game game) return;
        string why = Starter.Start(game, t.Fight);
        if (why.Length > 0) _q.Note($"屠杀者：无法去打 {t.EnemyName}：{why}");
    }

    void AddSkip()
    {
        string? id = _skipPick.SelectedId;
        if (id == null) return;
        _q.SetOption(s => s.SlayerSkip.Add(id));
        Fill();
    }
}
