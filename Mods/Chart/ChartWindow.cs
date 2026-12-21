// Item.Capabilities.TryGet has no nullability attributes; every out value below is checked by its bool.
#pragma warning disable CS8600, CS8601
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.CombatAreas;
using GamesByMalcs.Melvor2.Components.CombatFood;
using GamesByMalcs.Melvor2.Components.Equipment;
using GamesByMalcs.Melvor2.Components.MagicSpells;
using GamesByMalcs.Melvor2.Components.Prayers;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Entities.Combat;
using Godot;
using MelvorModLoader;
using Astrolabe.UI;

namespace Astrolabe.Chart;

/// <summary>F2: simulate fights, compare setups, and find the best setup for a fight.</summary>
sealed class ChartWindow
{
    readonly ChartService _s;
    readonly KitWindow _win;
    readonly Button[] _tabButtons = new Button[3];
    readonly PanelContainer[] _panels = new PanelContainer[3];
    static readonly string[] s_pages = { "fights", "setups", "best" };
    int _tab;

    // progress, shared by every tab
    readonly HBoxContainer _progressRow;
    readonly ProgressBar _bar;
    readonly Label _barText;

    // fights
    readonly LineEdit _find;
    readonly Tree _pick, _table;
    readonly OptionButton _accuracy, _show;
    readonly Label _showLabel;
    readonly SpinBox _workers;
    readonly CheckBox _compare, _asTask;
    readonly HBoxContainer _compareWith;
    readonly Button _run, _runCurrent;
    readonly Label _status, _sortedBy;
    readonly RichTextLabel _details;
    readonly Button _fightNow, _toCourse, _toBest;
    string? _selected;
    bool _filling;

    // setups
    readonly GridContainer _slots, _prayerSlots, _beltSlots;
    readonly OptionButton _stance;
    readonly SearchPicker _spell, _food, _statTarget;
    readonly Dictionary<string, SpinBox> _levels = new();
    readonly Dictionary<string, int> _yourLevels = new();
    readonly CheckBox _unlimited;
    readonly OptionButton _saved;
    readonly LineEdit _saveName;
    readonly Label _setupNote;
    readonly Tree _stats;
    readonly Label _statsNote;
    List<AttackStance> _stanceList = new();

    // best setup
    readonly SearchPicker _bestTarget, _dropItem;
    readonly OptionButton _goal, _items, _from, _upgradePick;
    readonly CheckBox _safe, _withPrayers, _withPotions, _withFood, _withSpell;
    readonly Button _find2, _equipOwned, _bestToB, _ownedToB, _saferToB, _upgradeNow;
    readonly Label _bestStatus, _step;
    readonly Tree _bestTable;
    readonly RichTextLabel _bestText;

    static readonly Metric[] s_columns = { Metric.StyleXp, Metric.Kills, Metric.Gold, Metric.Profit, Metric.SlayerCoins, Metric.Deaths, Metric.Eaten };
    static readonly Metric[] s_goals = { Metric.StyleXp, Metric.CombatXp, Metric.Kills, Metric.Gold, Metric.Profit, Metric.SlayerCoins };
    static readonly string[] s_skills = { "Attack", "Strength", "Defence", "Hitpoints", "Ranged", "Magic", "Prayer", "Slayer" };

    public ChartWindow(ChartService s)
    {
        _s = s;
        _win = new KitWindow("Chart", "用游戏自身的战斗系统模拟战斗", new Vector2(1240, 0));
        _win.SetPage(s_pages[0]);
        _win.SetHelp(Help.Text);

        var tabRow = new HBoxContainer();
        string[] names = { "战斗", "配装", "最佳配装" };
        string[] tips =
        {
            "模拟战斗并按每小时收益排序；把你的配装与其他配装对比",
            "创建用于对比的配装：任意装备、祝祭、药水、法术、食物和等级，与游戏自身的数值并排显示",
            "针对单场战斗的最佳装备、你已拥有装备中的最佳选择，以及值得获取或升级的内容",
        };
        for (int i = 0; i < names.Length; i++)
        {
            int at = i;
            _tabButtons[i] = Kit.Btn(names[i], () => Show(at));
            _tabButtons[i].ThemeTypeVariation = "Tab";
            _tabButtons[i].ToggleMode = true;
            _tabButtons[i].TooltipText = tips[i];
            tabRow.AddChild(_tabButtons[i]);
        }
        tabRow.AddChild(Kit.Spacer());
        _workers = Kit.Spin(new SpinBox { MinValue = 1, MaxValue = 8, Value = _s.Settings.Workers, Format = Kit.SpinText("并行数：", "核"), CustomMinimumSize = new Vector2(190, 0) });
        _workers.ValueChanged += v => { _s.Settings.Workers = (int)v; _s.Save(); };
        _workers.TooltipText = "同时模拟多少场战斗。每场占用一个处理器核心和几百 MB 内存；其余核心可保证游戏流畅运行。";
        tabRow.AddChild(_workers);
        _win.Body.AddChild(tabRow);

        // ---- progress ----
        _bar = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0.001, ShowPercentage = false, CustomMinimumSize = new Vector2(360, 18), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        _bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = Kit.Field, BorderColor = Kit.Line, BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3, CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3 });
        _bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = Kit.Gold, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3, CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3 });
        _barText = Kit.Label("", Kit.Text, 14);
        _barText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _barText.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _progressRow = Kit.Row(_bar, _barText, Kit.Btn("取消", () => _s.Cancel()));
        _progressRow.Visible = false;
        _win.Body.AddChild(_progressRow);

        // ---- fights ----
        var fights = Panel(0);
        var cols = new HBoxContainer();
        cols.AddThemeConstantOverride("separation", 12);
        fights.AddChild(cols);

        var left = new VBoxContainer { CustomMinimumSize = new Vector2(280, 0) };
        cols.AddChild(left);
        left.AddChild(Kit.Heading("要模拟的战斗"));
        _find = new LineEdit { PlaceholderText = "查找敌人或区域", ClearButtonEnabled = true };
        _find.TextChanged += _ => FillPick();
        left.AddChild(_find);
        var tickAll = Kit.Btn("全部", () => TickAll(_ => true));
        tickAll.TooltipText = "勾选列表中的每一场战斗（即搜索框当前显示的内容）";
        var tickOpen = Kit.Btn("已解锁", () => TickAll(t => !t.Locked));
        tickOpen.TooltipText = "勾选你现在可以前往的每一场战斗";
        var tickSlayer = Kit.Btn("屠杀者", () => TickAll(t => t.Slayer && !t.Locked));
        tickSlayer.TooltipText = "勾选屠杀者大师可以作为任务派给你的每个敌人";
        var tickNone = Kit.Btn("清空", () => TickAll(_ => false));
        tickNone.TooltipText = "取消勾选全部";
        left.AddChild(Kit.Row(Kit.Label("勾选：", Kit.Dim, 14), tickAll, tickOpen, tickSlayer, tickNone));
        _pick = new Tree { Columns = 1, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, CustomMinimumSize = new Vector2(280, 420), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _pick.ItemEdited += OnPickEdited;
        left.AddChild(_pick);
        left.AddChild(Kit.Check("显示未解锁区域", _s.Settings.LockedToo, v => { _s.Settings.LockedToo = v; _s.Save(); RefreshTargets(); },
            "你暂时还不能前往的区域。模拟它们是公平的：不会真的进行战斗。"));
        left.AddChild(Kit.Check("显示尚未发现的区域", _s.Settings.Spoilers, v => { _s.Settings.Spoilers = v; _s.Save(); RefreshTargets(); },
            "关闭时：游戏仍对你隐藏的区域和敌人在这里也保持隐藏"));
        _asTask = Kit.Check("按屠杀者任务的方式战斗", _s.Settings.AsTask, v => { _s.Settings.AsTask = v; _s.Save(); },
            "屠杀者大师派给的每个敌人都会整场战斗都按你的任务来打：每次击杀都获得屠杀者硬币和经验。勾选上方的「屠杀者」、模拟，再按「屠杀者硬币/时」排序，就能看出哪些任务收益最高。你真正的任务始终按此方式战斗。");
        left.AddChild(_asTask);

        var mid = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        cols.AddChild(mid);
        _accuracy = new OptionButton { CustomMinimumSize = new Vector2(200, 0) };
        foreach (Accuracy a in ChartService.Accuracies) _accuracy.AddItem(a.Name);
        _accuracy.Select(_s.Settings.Accuracy);
        _accuracy.ItemSelected += i => { _s.Settings.Accuracy = (int)i; _s.Save(); _accuracy.TooltipText = ChartService.Accuracies[(int)i].Tip; };
        _accuracy.TooltipText = ChartService.Accuracies[_s.Settings.Accuracy].Tip;
        _run = Kit.Btn("模拟已勾选", Run, action: true);
        _run.TooltipText = "模拟左侧所有已勾选的战斗";
        _runCurrent = Kit.Btn("模拟当前战斗", RunCurrent);
        mid.AddChild(Kit.Row(Kit.Label("命中模式"), _accuracy, Kit.Spacer(), _runCurrent, _run));
        _compare = Kit.Check("对比：", false, _ => Fill(), "每场战斗先用你当前穿戴的配装（A）打一次，再用这里勾选的每个配装各打一次，使用相同的随机种子");
        _compareWith = new HBoxContainer();
        _show = new OptionButton();
        _show.ItemSelected += _ => Fill();
        _show.TooltipText = "表格中显示哪个对比配装（每个单元格：它的数值，以及与 A 的差值）";
        _showLabel = Kit.Label("表格显示", Kit.Dim, 13);
        _show.Visible = _showLabel.Visible = false;
        mid.AddChild(Kit.Row(_compare, _compareWith, Kit.Spacer(), _showLabel, _show));
        _status = Kit.Label("", Kit.Dim, 13);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        mid.AddChild(_status);
        _sortedBy = Kit.Label("", Kit.Dim, 13);
        mid.AddChild(Kit.Row(Kit.Label("结果（每小时战斗）"), Kit.Spacer(), _sortedBy));
        _table = new Tree { Columns = s_columns.Length + 2, ColumnTitlesVisible = true, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, CustomMinimumSize = new Vector2(0, 430), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _table.SetColumnTitle(0, "战斗");
        _table.SetColumnExpand(0, true);
        _table.SetColumnCustomMinimumWidth(0, 180);
        _table.SetColumnClipContent(0, true);
        for (int c = 0; c < s_columns.Length; c++)
        {
            string title = ChartService.MetricShort(s_columns[c]);
            _table.SetColumnTitle(c + 1, title);
            _table.SetColumnExpand(c + 1, false);
            _table.SetColumnCustomMinimumWidth(c + 1, title.Length >= 6 ? 96 : 76);
        }
        _table.SetColumnTitle(s_columns.Length + 1, "安全");
        _table.SetColumnExpand(s_columns.Length + 1, false);
        _table.SetColumnCustomMinimumWidth(s_columns.Length + 1, 56);
        _table.ColumnTitleClicked += (col, _) =>
        {
            int c = (int)col - 1;
            if (c < 0 || c >= s_columns.Length) return;
            _s.Settings.Sort = s_columns[c];
            _s.Save();
            Fill();
        };
        _table.ItemSelected += () => { if (!_filling) { _selected = _table.GetSelected()?.GetMetadata(0).AsString(); ShowDetails(); } };
        mid.AddChild(_table);

        var right = new VBoxContainer { CustomMinimumSize = new Vector2(320, 0) };
        cols.AddChild(right);
        right.AddChild(Kit.Heading("详情"));
        _details = new RichTextLabel { BbcodeEnabled = true, CustomMinimumSize = new Vector2(320, 420), SizeFlagsVertical = Control.SizeFlags.ExpandFill, SelectionEnabled = true };
        _details.AddThemeFontSizeOverride("normal_font_size", 13);
        _details.AddThemeFontSizeOverride("bold_font_size", 14);
        right.AddChild(_details);
        _fightNow = Kit.Btn("与它战斗", FightNow);
        _toCourse = Kit.Btn("加入航线", ToCourse);
        _toBest = Kit.Btn("查找最佳装备", () => { if (Selected() is { } t) { Show(2); _bestTarget!.Select(t.Key); FillDrops(); } });
        right.AddChild(Kit.Row(_fightNow, _toCourse, _toBest));

        // ---- setups ----
        var setup = Panel(1);
        setup.AddChild(Kit.Hint("你正在编辑配装 B。「保持现状」会保留你角色当前的一切。你没有的装备也可以：它只会作用在角色的副本上，绝不会穿到你身上。在「战斗」页的「对比」旁勾选 B（或已保存的配装）即可进行对比。", 1180));
        var setupCols = new HBoxContainer();
        setupCols.AddThemeConstantOverride("separation", 16);
        setup.AddChild(setupCols);
        var setupLeft = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        setupCols.AddChild(setupLeft);
        setupLeft.AddChild(Kit.Heading("装备"));
        _slots = new GridContainer { Columns = 4 };
        _slots.AddThemeConstantOverride("h_separation", 10);
        _slots.AddThemeConstantOverride("v_separation", 4);
        setupLeft.AddChild(_slots);
        setupLeft.AddChild(Kit.Heading("祝祭与药水"));
        _prayerSlots = new GridContainer { Columns = 4 };
        _prayerSlots.AddThemeConstantOverride("h_separation", 10);
        setupLeft.AddChild(_prayerSlots);
        _beltSlots = new GridContainer { Columns = 4 };
        _beltSlots.AddThemeConstantOverride("h_separation", 10);
        setupLeft.AddChild(_beltSlots);
        _stance = new OptionButton { CustomMinimumSize = new Vector2(220, 0) };
        _stance.ItemSelected += i => { _s.Settings.B.Stance = i <= 0 ? "" : _stanceList[(int)i - 1].Id; _s.Save(); };
        _spell = new SearchPicker(220) { Placeholder = "保持现状" };
        _spell.Picked += p => { _s.Settings.B.Spell = p.Id == "*" ? "" : p.Id; _s.Save(); };
        _food = new SearchPicker(220) { Placeholder = "保持现状" };
        _food.Picked += p => { _s.Settings.B.Food = p.Id == "*" ? "" : p.Id; _s.Save(); };
        setupLeft.AddChild(Kit.Row(Kit.Label("姿态"), _stance, Kit.Label("法术"), _spell.Button, Kit.Label("食物"), _food.Button));
        setupLeft.AddChild(Kit.Heading("等级"));
        var levels = new GridContainer { Columns = 4 };
        levels.AddThemeConstantOverride("h_separation", 10);
        foreach (string sk in s_skills)
        {
            string id = "MelvorBase:" + sk;
            var spin = Kit.Spin(new SpinBox { MinValue = 1, MaxValue = 120, CustomMinimumSize = new Vector2(120, 0) });
            spin.TooltipText = $"{ZhSkill(sk)} 等级（配装 B）。初始为你的等级；修改它可模拟「如果我有…」。需要更高等级的装备会在达到后穿上。";
            spin.ValueChanged += v =>
            {
                int lv = (int)v;
                if (_yourLevels.TryGetValue(id, out int yours) && lv == yours) _s.Settings.B.Levels.Remove(id);
                else _s.Settings.B.Levels[id] = lv;
                _s.Save();
                SetupNote();
            };
            _levels[id] = spin;
            levels.AddChild(Kit.Label(ZhSkill(sk), null, 14));
            levels.AddChild(spin);
        }
        setupLeft.AddChild(levels);
        _unlimited = Kit.Check("无限补给", _s.Settings.B.Unlimited, v => { _s.Settings.B.Unlimited = v; _s.Save(); },
            "开启：食物、符文、弹药、药水和祝祭点永不耗尽（消耗仍然计入利润）。关闭：战斗使用你仓库的现状，用完后停止。对 A 和 B 都生效。");
        setupLeft.AddChild(_unlimited);
        _saved = new OptionButton { CustomMinimumSize = new Vector2(200, 0) };
        _saveName = new LineEdit { PlaceholderText = "Name", CustomMinimumSize = new Vector2(160, 0) };
        var fromWorn = Kit.Btn("复制当前穿戴", FromWorn);
        fromWorn.TooltipText = "用你现在穿戴的装备、祝祭和药水填充配装 B，再在此基础上修改";
        var clear = Kit.Btn("重置为保持现状", () => { _s.Settings.B = new Setup { Name = "B", Unlimited = _s.Settings.B.Unlimited }; _s.Save(); FillSetup(); });
        clear.TooltipText = "所有栏位恢复为「保持现状」";
        var load = Kit.Btn("载入", LoadSaved);
        load.TooltipText = "把选中的已保存配装载入 B";
        var del = Kit.Btn("删除", DeleteSaved);
        del.TooltipText = "删除选中的已保存配装";
        var save = Kit.Btn("将 B 保存为", SaveSetup);
        save.TooltipText = "以输入的名称保存配装 B；已保存的配装可在「战斗」页对比";
        setupLeft.AddChild(Kit.Row(fromWorn, clear));
        setupLeft.AddChild(Kit.Row(Kit.Label("已保存", Kit.Dim, 14), _saved, load, del, Kit.Spacer(), _saveName, save));
        _setupNote = Kit.Label("", Kit.Dim, 13);
        _setupNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        setupLeft.AddChild(_setupNote);

        var setupRight = new VBoxContainer { CustomMinimumSize = new Vector2(400, 0) };
        setupCols.AddChild(setupRight);
        setupRight.AddChild(Kit.Heading("游戏数值，A 与 B"));
        _statTarget = new SearchPicker(260) { Placeholder = "对手…" };
        var measure = Kit.Btn("测量", Measure, action: true);
        measure.TooltipText = "不进行战斗，直接读取游戏自身对该敌人的 A、B 数值（约需一秒）";
        setupRight.AddChild(Kit.Row(Kit.Label("对手", Kit.Dim, 14), _statTarget.Button, measure));
        _stats = new Tree { Columns = 4, ColumnTitlesVisible = true, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, CustomMinimumSize = new Vector2(400, 330) };
        string[] st = { "", "A（当前）", "B", "变化" };
        for (int c = 0; c < st.Length; c++) { _stats.SetColumnTitle(c, st[c]); _stats.SetColumnExpand(c, c == 0); if (c > 0) _stats.SetColumnCustomMinimumWidth(c, 90); }
        setupRight.AddChild(_stats);
        _statsNote = Kit.Label("", Kit.Dim, 13);
        _statsNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        setupRight.AddChild(_statsNote);

        // ---- best setup ----
        var best = Panel(2);
        _bestTarget = new SearchPicker(300) { Placeholder = "选择战斗" };
        _goal = new OptionButton();
        foreach (Metric m in s_goals) _goal.AddItem("最多" + ChartService.MetricName(m));
        _goal.AddItem("最快掉落…");
        _goal.Select(_s.Settings.DropItem.Length > 0 ? s_goals.Length : Math.Max(0, Array.IndexOf(s_goals, _s.Settings.Goal)));
        _dropItem = new SearchPicker(240) { Placeholder = "选择掉落物" };
        _dropItem.Button.Visible = _s.Settings.DropItem.Length > 0;
        _goal.ItemSelected += i =>
        {
            if (i < s_goals.Length) { _s.Settings.Goal = s_goals[(int)i]; _s.Settings.DropItem = ""; _dropItem.Button.Visible = false; }
            else { _dropItem.Button.Visible = true; FillDrops(); }
            _s.Save();
        };
        _dropItem.Picked += p => { _s.Settings.DropItem = p.Id; _s.Save(); };
        _bestTarget.Picked += _ => FillDrops();
        best.AddChild(Kit.Row(Kit.Label("战斗"), _bestTarget.Button, Kit.Label("目标"), _goal, _dropItem.Button));
        _items = new OptionButton();
        _items.AddItem("仅你已拥有的");
        _items.AddItem("任意可穿戴装备及升级");
        _items.Select(_s.Settings.Items == ItemPool.Owned ? 0 : 1);
        _items.ItemSelected += i => { _s.Settings.Items = i == 0 ? ItemPool.Owned : ItemPool.Wearable; _s.Save(); };
        _items.TooltipText = "第二项还会尝试你尚未拥有的装备以及已有装备的升级，让你看到什么值得获取；同时也会给出你已拥有装备中的最优解";
        _withPrayers = Kit.Check("祝祭", _s.Settings.SearchPrayers, v => { _s.Settings.SearchPrayers = v; _s.Save(); }, "同时为每个祝祭栏位寻找最佳祝祭");
        _withPotions = Kit.Check("药水", _s.Settings.SearchPotions, v => { _s.Settings.SearchPotions = v; _s.Save(); }, "同时（从你拥有的药水中）为每个战斗工具带栏位寻找最佳药水");
        _withFood = Kit.Check("食物", _s.Settings.SearchFood, v => { _s.Settings.SearchFood = v; _s.Save(); }, "同时尝试你拥有的、在战斗中提供加成的食物（黑暗区域中发光食物的光照等），与你当前吃的食物对比");
        _withSpell = Kit.Check("法术", _s.Settings.SearchSpell, v => { _s.Settings.SearchSpell = v; _s.Save(); }, "同时寻找最佳法术（使用魔法武器时有效）");
        _safe = Kit.Check("不会死亡", _s.Settings.SafeOnly, v => { _s.Settings.SafeOnly = v; _s.Save(); }, "只有模拟中从未死亡的配装才能胜出");
        _from = new OptionButton();
        _from.AddItem("你当前穿戴的");
        _from.AddItem("配装 B");
        _from.TooltipText = "搜索的起点，也是对比的基准配装";
        best.AddChild(Kit.Row(Kit.Label("尝试"), _items, _withPrayers, _withPotions, _withFood, _withSpell, _safe, Kit.Spacer(), Kit.Label("起点", Kit.Dim, 14), _from));
        _find2 = Kit.Btn("查找最佳配装", FindBest, action: true);
        _bestStatus = Kit.Label("", Kit.Dim, 13);
        _bestStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _bestStatus.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        best.AddChild(Kit.Row(_find2, _bestStatus));
        _step = Kit.Label("", Kit.Gold, 14);
        _step.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        best.AddChild(_step);
        var bestCols = new HBoxContainer();
        bestCols.AddThemeConstantOverride("separation", 12);
        best.AddChild(bestCols);
        _bestTable = new Tree { Columns = 5, ColumnTitlesVisible = true, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, CustomMinimumSize = new Vector2(760, 440), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.5f };
        string[] bt = { "栏位", "当前", "最佳", "每小时提升", "你拥有的最优" };
        for (int c = 0; c < bt.Length; c++)
        {
            _bestTable.SetColumnTitle(c, bt[c]);
            _bestTable.SetColumnExpand(c, c is 1 or 2 or 4);
            _bestTable.SetColumnClipContent(c, true);
            _bestTable.SetColumnCustomMinimumWidth(c, c switch { 0 => 120, 3 => 80, _ => 180 });
        }
        bestCols.AddChild(_bestTable);
        var bestRight = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        bestCols.AddChild(bestRight);
        _bestText = new RichTextLabel { BbcodeEnabled = true, CustomMinimumSize = new Vector2(400, 330), SizeFlagsVertical = Control.SizeFlags.ExpandFill, SelectionEnabled = true };
        _bestText.AddThemeFontSizeOverride("normal_font_size", 13);
        _bestText.AddThemeFontSizeOverride("bold_font_size", 14);
        bestRight.AddChild(_bestText);
        _equipOwned = Kit.Btn("装备已有的最优配装", EquipOwned);
        _equipOwned.TooltipText = "像在装备界面那样，穿上最优配装中位于你仓库里的物品";
        _bestToB = Kit.Btn("最优写入 B", () => ToB(_s.Answer?.Best));
        _bestToB.TooltipText = "把最优配装复制到配装 B";
        _ownedToB = Kit.Btn("已有最优写入 B", () => ToB(_s.Answer?.Owned));
        _saferToB = Kit.Btn("更稳配装写入 B", () => ToB(_s.Answer?.Safer));
        bestRight.AddChild(Kit.Row(_equipOwned, _bestToB, _ownedToB, _saferToB));
        _upgradePick = new OptionButton { CustomMinimumSize = new Vector2(280, 0) };
        _upgradeNow = Kit.Btn("立即升级", UpgradeNow);
        _upgradeNow.TooltipText = "像仓库的「升级物品」按钮那样，用仓库中的材料完成此物品升级";
        bestRight.AddChild(Kit.Row(_upgradePick, _upgradeNow));

        _s.Changed += () => { if (_win.Visible) Refresh(); };
        _win.Opened += () =>
        {
            if (KitGame.Current is Game g) _s.Refresh(g);
            FillPick();
            FillCompare();
            FillSetup();
            Refresh();
        };
        Show(0);
    }

    public void Toggle() => _win.Toggle();
    public void Open() => _win.Open();
    public bool Visible => _win.Visible;
    static string ZhSkill(string sk) => sk switch
    {
        "Attack" => "攻击", "Strength" => "力量", "Defence" => "防御", "Hitpoints" => "生命值",
        "Ranged" => "远程", "Magic" => "魔法", "Prayer" => "祝祭", "Slayer" => "屠杀者",
        _ => sk,
    };

    public void SetKeyLabel(string key) => _win.CloseText = key.Length > 0 ? $"关闭 ({key})" : "关闭";

    public void OpenOn(string targetKey)
    {
        _win.Open();
        _selected = targetKey;
        Show(0);
    }

    VBoxContainer Panel(int index)
    {
        var card = new PanelContainer { ThemeTypeVariation = "Card", Visible = index == 0, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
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
        _win.SetPage(s_pages[which]);
        if (which == 0) FillCompare();
        if (which == 1) { FillSetup(); FillStatTargets(); }
        if (which == 2) { FillBestTargets(); FillDrops(); }
        Refresh();
    }

    void Refresh()
    {
        bool busy = _s.Busy;
        _run.Disabled = busy;
        _runCurrent.Disabled = busy || _s.CurrentTarget == null;
        _runCurrent.TooltipText = _s.CurrentTarget == null ? "你现在没有在进行任何战斗" : $"模拟 {_s.CurrentTarget.Name}，即你当前正在打的战斗";
        _find2.Disabled = busy;
        _status.Text = _s.Status + (_s.Pool.ReuseWorks != null ? "  " + _s.SpeedNote() : "");
        _bestStatus.Text = _s.SearchStatus;
        UpdateProgress();
        if (_tab == 0) Fill();
        if (_tab == 1) FillStats();
        if (_tab == 2) FillBest();
    }

    /// <summary>The bar under the tabs: fights done, time left, and fast or slow mode; the search's step.</summary>
    void UpdateProgress()
    {
        bool show = _s.Scanning || _s.Searching;
        _progressRow.Visible = show;
        _step.Text = "";
        if (!show) return;
        Pool p = _s.Pool;
        string mode = p.ReuseWorks switch { true => "快速模式", false => "慢速模式（每场战斗使用全新副本）", _ => "正在检测快速模式" };
        if (_s.Searching && _s.Progress is { } sp)
        {
            _bar.Value = sp.Fraction;
            string round = sp.Stage switch
            {
                "measuring" => $"正在用游戏数值测量 {sp.Field} 的选项（不进行战斗）",
                "fighting" => "正在用你当前的配装战斗，作为起点",
                _ => $"第 {sp.Round + 1}/{sp.Rounds} 轮竞争，还剩 {sp.Field}",
            };
            string lead = sp.Leader.Length > 0 ? $"，领先：{sp.Leader}（{ChartService.Num(sp.LeaderValue)}/时）" : "";
            _barText.Text = $"第 {sp.Pass + 1} 轮：{sp.SlotName}（第 {sp.Slot + 1}/{sp.Slots} 个栏位）。{mode}。已用时 {ChartService.Duration((DateTime.UtcNow - p.Started).TotalSeconds)}。";
            _step.Text = $"{sp.SlotName}：{round}{lead}。本轮：已完成 {p.Done}/{p.Total} 场战斗。";
        }
        else
        {
            _bar.Value = p.Total > 0 ? (double)p.Done / p.Total : 0;
            string left = double.IsNaN(p.SecondsLeft) ? "" : $"，约还剩 {ChartService.Duration(p.SecondsLeft)}";
            _barText.Text = $"已完成 {p.Done}/{p.Total} 场战斗{left}。{mode}。已用时 {ChartService.Duration((DateTime.UtcNow - p.Started).TotalSeconds)}。";
        }
    }

    // ---- picking fights ----

    void RefreshTargets()
    {
        if (KitGame.Current is Game g) _s.Refresh(g);
        FillPick();
    }

    IEnumerable<Target> Pickable => _s.Targets.Where(t => _s.Settings.LockedToo || !t.Locked);

    IEnumerable<Target> Shown
    {
        get
        {
            string f = _find.Text.Trim();
            return f.Length == 0 ? Pickable : Pickable.Where(t => t.Name.Contains(f, StringComparison.OrdinalIgnoreCase) || t.Group.Contains(f, StringComparison.OrdinalIgnoreCase));
        }
    }

    void FillPick()
    {
        _pick.Clear();
        TreeItem root = _pick.CreateItem();
        var picked = new HashSet<string>(_s.Settings.Picked);
        bool searching = _find.Text.Trim().Length > 0;
        Game? game = KitGame.Current;
        foreach (var group in Shown.GroupBy(t => t.Group))
        {
            TreeItem g = _pick.CreateItem(root);
            g.SetCellMode(0, TreeItem.TreeCellMode.Check);
            g.SetEditable(0, true);
            g.SetText(0, group.Key);
            g.SetMetadata(0, "");
            g.SetChecked(0, group.All(t => picked.Contains(t.Key)));
            g.Collapsed = !searching && !group.Any(t => picked.Contains(t.Key) || t.Task || t.Key == _s.CurrentTarget?.Key);
            foreach (Target t in group)
            {
                TreeItem it = _pick.CreateItem(g);
                it.SetCellMode(0, TreeItem.TreeCellMode.Check);
                it.SetEditable(0, true);
                it.SetText(0, t.Name + (t.Task ? "（任务）" : "") + (t.Key == _s.CurrentTarget?.Key ? "（当前）" : ""));
                it.SetMetadata(0, t.Key);
                it.SetChecked(0, picked.Contains(t.Key));
                if (Icon(game, t) is { } icon) it.SetIcon(0, icon);
                if (t.Locked) { it.SetCustomColor(0, Kit.Dim); it.SetTooltipText(0, "未解锁：你暂时还不能前往这里"); }
                else if (t.Task) it.SetCustomColor(0, Kit.Gold);
            }
        }
    }

    static readonly Dictionary<string, Texture2D?> s_icons = new();

    static Texture2D? Icon(Game? g, Target t)
    {
        if (s_icons.TryGetValue(t.Key, out Texture2D? had)) return had;
        Texture2D? tex = null;
        try
        {
            if (g != null && Targets.Combat(g) is { } c && c.Areas.ActiveAreas.Keys.FirstOrDefault(a => a.Id == t.Area) is { } area)
                tex = t.Kind == TargetKind.Dungeon ? area.Icon : (area as CombatArea)?.Enemies.FirstOrDefault(e => e.Id == t.Enemy)?.Sprite;
        }
        catch { }
        return s_icons[t.Key] = Kit.Icon(tex, 22);
    }

    void OnPickEdited()
    {
        TreeItem? it = _pick.GetEdited();
        if (it == null) return;
        string key = it.GetMetadata(0).AsString();
        bool on = it.IsChecked(0);
        var picked = new HashSet<string>(_s.Settings.Picked);
        if (key.Length == 0)
            foreach (TreeItem child in it.GetChildren())
            {
                child.SetChecked(0, on);
                string k = child.GetMetadata(0).AsString();
                if (on) picked.Add(k); else picked.Remove(k);
            }
        else if (on) picked.Add(key);
        else picked.Remove(key);
        _s.Settings.Picked = picked.ToList();
        _s.Save();
    }

    void TickAll(Func<Target, bool> which)
    {
        var picked = new HashSet<string>(_s.Settings.Picked);
        // The buttons work on what the search box shows: tick within it, keep the rest.
        foreach (Target t in Shown) { if (which(t)) picked.Add(t.Key); else picked.Remove(t.Key); }
        _s.Settings.Picked = picked.ToList();
        _s.Save();
        FillPick();
    }

    void FillCompare()
    {
        foreach (Node n in _compareWith.GetChildren()) { _compareWith.RemoveChild(n); n.QueueFree(); }
        var names = new List<string> { "B" };
        names.AddRange(_s.Settings.Saved.Keys.OrderBy(x => x).Take(5));
        _s.Settings.Compare.RemoveAll(n => !names.Contains(n));
        foreach (string n in names)
        {
            string name = n;
            var box = Kit.Check(n == "B" ? "配装 B" : n, _s.Settings.Compare.Contains(n), v =>
            {
                if (v) { if (!_s.Settings.Compare.Contains(name)) _s.Settings.Compare.Add(name); }
                else _s.Settings.Compare.Remove(name);
                _s.Save();
            }, n == "B" ? "配装页中的配装 B" : "已保存的配装");
            _compareWith.AddChild(box);
        }
    }

    void Run()
    {
        if (KitGame.Current is not Game g) return;
        _s.Refresh(g);
        var picked = new HashSet<string>(_s.Settings.Picked);
        _s.Scan(g, Pickable.Where(t => picked.Contains(t.Key)).ToList(), _compare.ButtonPressed && _s.Settings.Compare.Count > 0);
        FillShow();
        Refresh();
    }

    void RunCurrent()
    {
        if (KitGame.Current is not Game g) return;
        _s.Refresh(g);
        if (_s.CurrentTarget is { } t)
        {
            _selected = t.Key;
            _s.Scan(g, new List<Target> { t }, _compare.ButtonPressed && _s.Settings.Compare.Count > 0);
        }
        FillShow();
        Refresh();
    }

    void FillShow()
    {
        _show.Clear();
        foreach (Setup side in _s.Sides.Skip(1)) _show.AddItem(side.Name == "B" ? "配装 B" : side.Name);
        _show.Visible = _showLabel.Visible = _s.Sides.Count > 2;
        if (_show.ItemCount > 0) _show.Select(0);
    }

    string? ShownSide => _s.Sides.Count > 1 && _show.Selected >= 0 && _show.Selected + 1 < _s.Sides.Count ? _s.Sides[_show.Selected + 1].Name : null;

    // ---- results ----

    static bool LowIsGood(Metric m) => m is Metric.Deaths or Metric.Eaten or Metric.DamageTaken;

    void Fill()
    {
        _filling = true;
        try
        {
            Metric sort = _s.Settings.Sort;
            _sortedBy.Text = $"按{ChartService.MetricName(sort)}排序。点击列标题可按该列排序。";
            string? side = ShownSide;
            Dictionary<string, FightResult>? other = side != null && _s.Results.TryGetValue(side, out var o) ? o : null;
            var keyed = _s.A.Values.Where(r => r.Target != null)
                .Select(r => (A: r, B: other != null && other.TryGetValue(r.Target.Key, out FightResult? b) ? b : null)).ToList();
            double SortKey((FightResult A, FightResult? B) x)
            {
                FightResult r = x.B ?? x.A;
                if (r.Failed) return double.NegativeInfinity;
                double v = r.RateOf(sort).Value;
                return LowIsGood(sort) ? -v : v;
            }
            keyed = keyed.OrderByDescending(SortKey).ThenBy(x => x.A.Target.Order).ToList();
            // The best value of each column, to mark.
            var bestOf = new double[s_columns.Length];
            for (int c = 0; c < s_columns.Length; c++)
            {
                var vals = keyed.Where(k => !(k.B ?? k.A).Failed).Select(k => (k.B ?? k.A).RateOf(s_columns[c]).Value).ToList();
                bestOf[c] = vals.Count == 0 ? double.NaN : LowIsGood(s_columns[c]) ? vals.Min() : vals.Max();
            }
            TreeItem[] items = Kit.Rows(_table, keyed.Count);
            TreeItem? select = null;
            Game? game = KitGame.Current;
            for (int i = 0; i < keyed.Count; i++)
            {
                var (a, b) = keyed[i];
                TreeItem it = items[i];
                it.SetMetadata(0, a.Target.Key);
                it.SetText(0, a.Target.Name + (a.Target.Task ? "（任务）" : ""));
                if (Icon(game, a.Target) is { } icon) it.SetIcon(0, icon);
                it.SetTooltipText(0, a.Target.Name + "\n" + a.Target.Group + (a.Target.Locked ? "\n未解锁：你暂时还不能前往这里" : ""));
                it.SetCustomColor(0, a.Target.Locked ? Kit.Dim : Kit.Text);
                for (int c = 0; c < s_columns.Length; c++)
                {
                    Metric m = s_columns[c];
                    it.SetCustomColor(c + 1, Kit.Text);
                    if (a.Failed) { it.SetText(c + 1, c == 0 ? "失败" : ""); it.SetTooltipText(c + 1, a.Note); continue; }
                    Rate ra = a.RateOf(m);
                    if (b == null || b.Failed)
                    {
                        it.SetText(c + 1, ChartService.Num(ra.Value));
                        it.SetTooltipText(c + 1, RangeText(m, ra));
                        if (m == Metric.Deaths && ra.Value > 0) it.SetCustomColor(c + 1, Kit.Bad);
                        else if (keyed.Count > 1 && Math.Abs(ra.Value - bestOf[c]) < 1e-9 && ra.Value != 0) it.SetCustomColor(c + 1, Kit.Gold);
                        continue;
                    }
                    Difference d = Difference.Of(a, b, m);
                    string sign = d.Value >= 0 ? "+" : "";
                    it.SetText(c + 1, $"{ChartService.Num(d.B)} {sign}{ChartService.Num(d.Value)}");
                    it.SetTooltipText(c + 1, $"A {ChartService.Num(d.A)}，{side} {ChartService.Num(d.B)}/时。\n差值 {sign}{ChartService.Num(d.Value)}，95% 范围 {ChartService.Num(d.Low)} 至 {ChartService.Num(d.High)}。" + (d.Clear ? "" : "\n可能只是运气：该范围包含无差异。"));
                    bool better = LowIsGood(m) ? d.Value < 0 : d.Value > 0;
                    it.SetCustomColor(c + 1, d.Clear ? (better ? Kit.Good : Kit.Bad) : Kit.Dim);
                }
                FightResult main = b ?? a;
                int last = s_columns.Length + 1;
                it.SetText(last, main.Failed ? "" : main.Safe ? "安全" : main.Total.Deaths > 0 ? "会死" : "有风险");
                it.SetCustomColor(last, main.Safe ? Kit.Good : Kit.Bad);
                it.SetTooltipText(last, main.Safe ? "无死亡，生命值从未低于 20%" : $"最低生命值 {main.LowestHp:P0}；死亡 {main.Total.Deaths:0} 次");
                if (a.Target.Key == _selected) select = it;
            }
            if (select != null) select.Select(0);
            else if (items.Length > 0 && _selected == null) { _selected = items[0].GetMetadata(0).AsString(); items[0].Select(0); }
        }
        finally { _filling = false; }
        ShowDetails();
    }

    static string RangeText(Metric m, Rate r)
    {
        if (r.Low == r.High) return $"{ChartService.MetricName(m)}：每小时 {ChartService.Num(r.Value)}";
        string rel = double.IsInfinity(r.Relative) || r.Relative > 0.5 ? $"{ChartService.Num(r.Low)} 至 {ChartService.Num(r.High)}" : $"± {r.Relative:P0}";
        return $"{ChartService.MetricName(m)}：每小时 {ChartService.Num(r.Value)}（{rel}，95% 范围）";
    }

    Target? Selected() => _s.Targets.FirstOrDefault(t => t.Key == _selected) ?? _s.A.Values.FirstOrDefault(r => r.Target.Key == _selected)?.Target;

    void ShowDetails()
    {
        Target? t = Selected();
        _fightNow.Disabled = t == null || t.Locked;
        _fightNow.TooltipText = t == null ? "请先在结果中点击一场战斗" : t.Locked ? "你暂时还不能前往这里" : "在游戏中开始这场战斗，如同在战斗区域中选择了它";
        bool course = Messages.HasListener("course.fight");
        _toCourse.Disabled = t == null || !course;
        _toCourse.TooltipText = !course ? "需要航线模组" : t == null ? "请先在结果中点击一场战斗" : "把这场战斗加入航线的队列（1 小时，使用你当前穿戴的装备）";
        _toBest.Disabled = t == null;
        _toBest.TooltipText = t == null ? "请先在结果中点击一场战斗" : "打开这场战斗的最佳配装";
        if (t == null || !_s.A.TryGetValue(t.Key, out FightResult? a)) { _details.Text = t == null ? "模拟一些战斗后，点击其中一场即可查看其全部信息。" : $"[b]{t.Name}[/b]\n尚未模拟。"; return; }
        Game? game = KitGame.Current;
        var sb = new StringBuilder();
        sb.Append($"[b]{t.Name}[/b]\n[color=#a7a49b]{t.Group}{(t.Task ? "，你的屠杀者任务" : "")}[/color]\n");
        if (game != null && ChartService.DarknessText(game, t) is { Length: > 0 } dark) sb.Append($"[color=#a7a49b]{dark}[/color]\n");
        var sides = _s.Sides.Skip(1).Select(x => (x.Name, R: _s.Results.TryGetValue(x.Name, out var d) && d.TryGetValue(t.Key, out FightResult? r) ? r : null)).Where(x => x.R != null).ToList();
        Describe(sb, a, sides.Count == 0 ? "" : "A（保持现状）", game);
        foreach (var (name, r) in sides) { sb.Append('\n'); Describe(sb, r!, name == "B" ? "配装 B" : name, game); }
        if (game != null && !a.Failed)
        {
            var drops = ChartService.Drops(game, t);
            double per = t.Kind == TargetKind.Dungeon ? a.RateOf(Metric.Runs).Value : a.RateOf(Metric.Kills).Value;
            var rare = drops.Where(x => x.Chance < 0.05).Take(8).ToList();
            if (rare.Count > 0 && per > 0)
            {
                sb.Append($"\n[b]稀有掉落[/b]（按每小时 {ChartService.Num(per)} 次{(t.Kind == TargetKind.Dungeon ? "通关" : "击杀")}计算的等待时间）\n");
                foreach (var (_, name, chance) in rare)
                    sb.Append($"{name}：约 1/{ChartService.Num(1 / chance)}，大约每 {ChartService.Duration(3600 / (per * chance))} 一个\n");
            }
        }
        _details.Text = sb.ToString();
    }

    void Describe(StringBuilder sb, FightResult r, string title, Game? game)
    {
        if (title.Length > 0) sb.Append($"\n[b]{title}[/b]\n");
        if (r.Failed) { sb.Append($"[color=#ec7f6c]{r.Note}[/color]\n"); return; }
        if (r.Note.Length > 0) sb.Append($"[color=#f0c348]{r.Note}[/color]\n");
        if (r.Stopped.Length > 0) sb.Append($"[color=#ec7f6c]在 {Hours(r.Hours)} 后停止：{r.Stopped}[/color]\n");
        sb.Append($"[color=#a7a49b]已模拟 {Hours(r.Hours)} 的战斗，耗时 {r.RealSeconds:0.0} 秒。[/color]\n");
        foreach (Metric m in new[] { Metric.StyleXp, Metric.Xp, Metric.Kills, Metric.Gold, Metric.Profit, Metric.SlayerCoins, Metric.Deaths, Metric.Eaten, Metric.DamageTaken })
        {
            Rate rate = r.RateOf(m);
            if (rate.Value == 0 && m is Metric.SlayerCoins or Metric.Eaten or Metric.Deaths) continue;
            string range = rate.Low == rate.High ? "" : $" [color=#a7a49b]（{ChartService.Num(rate.Low)} 至 {ChartService.Num(rate.High)}）[/color]";
            sb.Append($"{ChartService.MetricName(m)}：[b]{ChartService.Num(rate.Value)}[/b]/时{range}\n");
        }
        sb.Append($"最低生命值 {r.LowestHp:P0}，受到的最大单次伤害 {r.BiggestHit}");
        sb.Append(double.IsNaN(r.FirstDeath) ? "\n" : $"，首次死亡在 {Hours(r.FirstDeath)} 后\n");
        if (r.Total.Runs > 0)
        {
            double runs = r.RateOf(Metric.Runs).Value;
            sb.Append($"地牢：每小时 {runs:0.##} 次通关，每次 {ChartService.Duration(3600 / runs)}，每次通关死亡 {r.Total.Deaths / r.Total.Runs:0.##} 次、吃食物 {r.Total.Eaten / r.Total.Runs:0.#} 个\n");
        }
        if (r.XpBySkill.Count > 0)
            sb.Append("经验/时：" + string.Join(", ", r.XpBySkill.OrderByDescending(x => x.Value).Take(6).Select(x => $"{Short(x.Key)} {ChartService.Num(x.Value / r.Hours)}")) + "\n");
        if (r.ItemsGained.Count > 0)
            sb.Append("战利品/时：" + string.Join(", ", r.ItemsGained.OrderByDescending(x => x.Value * Price(game, x.Key)).Take(8).Select(x => $"{ChartService.ItemName(game, x.Key)} {Per(x.Value, r.Hours)}")) + "\n");
        if (r.ItemsUsed.Count > 0)
            sb.Append("消耗/时：" + string.Join(", ", r.ItemsUsed.OrderByDescending(x => x.Value).Take(6).Select(x => $"{ChartService.ItemName(game, x.Key)} {Per(x.Value, r.Hours)}")) + "\n");
    }

    static string Per(double total, double hours)
    {
        double v = total / Math.Max(1e-9, hours);
        return v >= 1 ? ChartService.Num(v) : $"每 {Hours(1 / Math.Max(1e-12, v))} 1 个";
    }

    static string Hours(double h) => h >= 1 ? $"{h:0.#} h" : $"{h * 60:0} 分钟";
    static string Short(string id) => id.Contains(':') ? id[(id.IndexOf(':') + 1)..] : id;

    static double Price(Game? g, string id) =>
        g != null && g.Data.TryGetObject<Item>(id, out Item? it) && it.SellsFor != null ? it.SellsFor.Quantity : 0;

    void FightNow()
    {
        if (KitGame.Current is not Game g || Selected() is not { } t || t.Locked) return;
        if (GameAccess.IsComputingOffline) return;
        CombatEntity? combat = Targets.Combat(g);
        BaseCombatArea? area = combat?.Areas.ActiveAreas.Keys.FirstOrDefault(a => a.Id == t.Area);
        if (combat == null || area == null) return;
        // The same as picking it in the combat areas: only fights the game lets you pick.
        if (!area.UnlockRequirements.AreMet) return;
        if (area is Dungeon d) combat.Areas.SelectDungeon(d);
        else if (area is CombatArea ca && ca.Enemies.FirstOrDefault(e => e.Id == t.Enemy) is Enemy en && en.Requirements?.AreMet != false) combat.Areas.SelectEnemy(ca, en);
    }

    void ToCourse()
    {
        if (Selected() is not { } t) return;
        Messages.Publish("course.fight", (t.Area, t.Kind == TargetKind.Dungeon ? "" : t.Enemy, t.Name));
    }

    // ---- setups ----

    void FillSetup()
    {
        foreach (GridContainer grid in new[] { _slots, _prayerSlots, _beltSlots })
            foreach (Node n in grid.GetChildren()) { grid.RemoveChild(n); n.QueueFree(); }
        if (KitGame.Current is not Game g || Targets.Combat(g) is not { } combat) { _setupNote.Text = "请先载入角色。"; return; }
        EquipmentComponent eq = combat.Equipment;
        BankEntity? bank = g.Entities.GetAllObjects().OfType<BankEntity>().FirstOrDefault();
        var owned = new HashSet<string>(StringComparer.Ordinal);
        if (bank != null) foreach (var st in bank.Inventory.Stacks) if (st.Quantity > 0) owned.Add(st.Item.Id);
        foreach (Item it in eq.EquippedItems) owned.Add(it.Id);
        List<Item> all;
        try { all = g.Data.GetDataRegistryOutput<Item>().GetAllObjects().ToList(); }
        catch { all = new(); }
        Setup b = _s.Settings.B;

        string Note(bool met, bool own) => (own ? "已有" : "") + (met ? "" : (own ? ", " : "") + "还不能穿戴");
        bool Met(GamesByMalcs.Melvor2.Conditions.ConditionGroup? c) { try { return c?.AreMet ?? true; } catch { return false; } }

        var gear = all.Select(it => (it, cap: it.Capabilities.TryGet<EquipmentCapability>(out EquipmentCapability c) ? c : null)).Where(x => x.cap != null).ToList();
        foreach (EquipmentSlot slot in eq.Config.EquipmentSlots)
        {
            if (!eq.TryGetActiveSlot(slot, out IActiveEquipmentSlot? active)) continue;
            Item? wornItem = !active.IsEmpty && !active.IsOccupied ? active.Equipped.Item : null;
            string worn = wornItem?.DisplayName.ToString() ?? "无";
            var picker = new SearchPicker(240) { Placeholder = $"保持现状（{worn}）" };
            var list = new List<PickItem> { new("*", $"保持现状（{worn}）", Kit.Icon(wornItem?.Icon, 18)), new("", "无") };
            foreach (var (it, cap) in gear.Where(x => x.cap!.Type == slot.FitsType).OrderByDescending(x => owned.Contains(x.it.Id)).ThenBy(x => x.it.DisplayName.ToString()))
                list.Add(new PickItem(it.Id, it.DisplayName.ToString(), Kit.Icon(it.Icon, 18), !Met(cap!.Requirements), Note(Met(cap!.Requirements), owned.Contains(it.Id))));
            string slotId = slot.Id;
            picker.SetItems(list, b.Gear.TryGetValue(slotId, out string? have) ? have : "*");
            picker.Picked += p =>
            {
                if (p.Id == "*") _s.Settings.B.Gear.Remove(slotId); else _s.Settings.B.Gear[slotId] = p.Id;
                _s.Save();
                FillStances();
                SetupNote();
            };
            _slots.AddChild(Kit.Label(slot.DisplayName.ToString(), null, 14));
            _slots.AddChild(picker.Button);
        }

        List<Prayer> prayers;
        try { prayers = g.Data.GetDataRegistryOutput<Prayer>().GetAllObjects().ToList(); }
        catch { prayers = new(); }
        int pn = 0;
        foreach (var (slot, active) in combat.Prayer.ActiveSlots)
        {
            if (!Met(active.UnlockRequirements)) continue;
            string now = active.Selected?.Data.DisplayName.ToString() ?? "无";
            var picker = new SearchPicker(240) { Placeholder = $"保持现状（{now}）" };
            var list = new List<PickItem> { new("*", $"保持现状（{now}）"), new("", "无祝祭") };
            foreach (Prayer p in prayers.Where(q => q.FitsInSlot == active.FitsType))
                list.Add(new PickItem(p.Id, p.DisplayName.ToString(), Kit.Icon(p.Icon, 18), !Met(p.UnlockRequirements), Met(p.UnlockRequirements) ? "" : "未解锁"));
            string slotId = slot.Id;
            picker.SetItems(list, b.Prayers.TryGetValue(slotId, out string? have) ? have : "*");
            picker.Picked += p => { if (p.Id == "*") _s.Settings.B.Prayers.Remove(slotId); else _s.Settings.B.Prayers[slotId] = p.Id; _s.Save(); SetupNote(); };
            _prayerSlots.AddChild(Kit.Label($"祝祭 {++pn}", null, 14));
            _prayerSlots.AddChild(picker.Button);
        }
        var beltItems = all.Select(it => (it, cap: it.Capabilities.TryGet<ToolbeltCapability>(out ToolbeltCapability c) ? c : null)).Where(x => x.cap != null).ToList();
        foreach (ToolbeltSlot slot in combat.Toolbelt.Config.ToolbeltSlots)
        {
            if (!combat.Toolbelt.TryGetActiveSlot(slot, out IActiveToolbeltSlot? active)) continue;
            string now = active.Equipped?.Item.DisplayName.ToString() ?? "无";
            var picker = new SearchPicker(240) { Placeholder = $"保持现状（{now}）" };
            var list = new List<PickItem> { new("*", $"保持现状（{now}）", Kit.Icon(active.Equipped?.Item.Icon, 18)), new("", "无") };
            foreach (var (it, cap) in beltItems.Where(x => x.cap!.FitsInSlot == slot.FitsType).OrderByDescending(x => owned.Contains(x.it.Id)))
                list.Add(new PickItem(it.Id, it.DisplayName.ToString(), Kit.Icon(it.Icon, 18), !owned.Contains(it.Id), owned.Contains(it.Id) ? "已有" : ""));
            string slotId = slot.Id;
            picker.SetItems(list, b.Belt.TryGetValue(slotId, out string? have) ? have : "*");
            picker.Picked += p => { if (p.Id == "*") _s.Settings.B.Belt.Remove(slotId); else _s.Settings.B.Belt[slotId] = p.Id; _s.Save(); SetupNote(); };
            _beltSlots.AddChild(Kit.Label(slot.DisplayName.ToString(), null, 14));
            _beltSlots.AddChild(picker.Button);
        }

        FillStances();
        var spells = new List<PickItem> { new("*", "保持现状") };
        try
        {
            foreach (MagicSpell sp in g.Data.GetDataRegistryOutput<MagicSpell>().GetAllObjects())
                spells.Add(new PickItem(sp.Id, sp.DisplayName.ToString(), Kit.Icon(sp.Icon, 18), !Met(sp.UnlockRequirements), Met(sp.UnlockRequirements) ? "" : "未解锁"));
        }
        catch { }
        _spell.SetItems(spells, b.Spell.Length > 0 ? b.Spell : "*");
        var foods = new List<PickItem> { new("*", "保持现状") };
        foreach (Item it in all)
            if (it.Capabilities.TryGet<FoodCapability>(out FoodCapability? _))
                foods.Add(new PickItem(it.Id, it.DisplayName.ToString(), Kit.Icon(it.Icon, 18), false, owned.Contains(it.Id) ? "已有" : ""));
        _food.SetItems(foods, b.Food.Length > 0 ? b.Food : "*");
        _yourLevels.Clear();
        foreach (var e in g.LeveledEntities) _yourLevels[e.Id] = e.Experience.Level;
        foreach (var (id, spin) in _levels)
            spin.SetValueNoSignal(b.Levels.TryGetValue(id, out int lv) ? lv : _yourLevels.GetValueOrDefault(id, 1));
        _unlimited.SetPressedNoSignal(b.Unlimited);
        _saved.Clear();
        foreach (string n in _s.Settings.Saved.Keys.OrderBy(x => x)) _saved.AddItem(n);
        SetupNote();
    }

    void SetupNote()
    {
        Setup b = _s.Settings.B;
        _setupNote.Text = b.IsBlank ? "配装 B 与你现在完全一致。" : $"配装 B 的改动：{Changes(KitGame.Current, b)}。";
    }

    void FillStances()
    {
        _stance.Clear();
        _stanceList.Clear();
        _stance.AddItem("保持现状");
        if (KitGame.Current is not Game g || Targets.Combat(g) is not { } combat) return;
        // B's weapon: the one B puts on, else the one you hold.
        WeaponCapability? weapon = combat.Equipment.CurrentWeapon.Weapon;
        foreach (var (_, itemId) in _s.Settings.B.Gear)
            if (itemId.Length > 0 && g.Data.TryGetObject<Item>(itemId, out Item? it) && it.Capabilities.TryGet<WeaponCapability>(out WeaponCapability w)) weapon = w;
        if (weapon == null) return;
        _stanceList = weapon.Type.Stances.ToList();
        foreach (AttackStance st in _stanceList) _stance.AddItem(st.DisplayName.ToString());
        _stance.Select(_stanceList.FindIndex(x => x.Id == _s.Settings.B.Stance) + 1);
    }

    static string Changes(Game? g, Setup b)
    {
        var parts = new List<string>();
        foreach (var (_, item) in b.Gear) parts.Add(item.Length == 0 ? "空栏位" : ChartService.ItemName(g, item));
        foreach (var (_, p) in b.Prayers) parts.Add(p.Length == 0 ? "无祝祭" : "祝祭 " + Short(p));
        foreach (var (_, item) in b.Belt) parts.Add(item.Length == 0 ? "空工具带栏位" : ChartService.ItemName(g, item));
        if (b.Stance.Length > 0) parts.Add("姿态 " + Short(b.Stance));
        if (b.Spell.Length > 0) parts.Add("法术 " + Short(b.Spell));
        if (b.Food.Length > 0) parts.Add("食物 " + ChartService.ItemName(g, b.Food));
        foreach (var (skill, lv) in b.Levels) parts.Add($"{ZhSkill(Short(skill))} {lv}");
        return string.Join(", ", parts);
    }

    void FromWorn()
    {
        if (KitGame.Current is not Game g) return;
        Setup now = ChartService.Explicit(g);
        _s.Settings.B.Gear = now.Gear;
        _s.Settings.B.Prayers = now.Prayers;
        _s.Settings.B.Belt = now.Belt;
        _s.Save();
        FillSetup();
    }

    void SaveSetup()
    {
        string name = _saveName.Text.Trim();
        if (name.Length == 0 || name == "A" || name == "B") { _setupNote.Text = "请先为它输入一个名称（不能是 A 或 B）。"; return; }
        Setup c = _s.Settings.B.Copy();
        c.Name = name;
        _s.Settings.Saved[name] = c;
        _s.Save();
        FillSetup();
        FillCompare();
        _setupNote.Text = $"已保存为「{name}」。在「战斗」页的「对比」旁勾选它即可一并对比。";
    }

    void LoadSaved()
    {
        if (_saved.Selected < 0) return;
        string name = _saved.GetItemText(_saved.Selected);
        if (!_s.Settings.Saved.TryGetValue(name, out Setup? saved)) return;
        _s.Settings.B = saved.Copy();
        _s.Settings.B.Name = "B";
        _s.Save();
        FillSetup();
    }

    void DeleteSaved()
    {
        if (_saved.Selected < 0) return;
        _s.Settings.Saved.Remove(_saved.GetItemText(_saved.Selected));
        _s.Save();
        FillSetup();
        FillCompare();
    }

    void ToB(Setup? s)
    {
        if (s == null) return;
        Setup c = s.Copy();
        c.Name = "B";
        c.Unlimited = _s.Settings.B.Unlimited;
        _s.Settings.B = c;
        _s.Save();
        Show(1);
    }

    void FillStatTargets()
    {
        if (KitGame.Current is Game g && _s.Targets.Count == 0) _s.Refresh(g);
        string? keep = _statTarget.SelectedId ?? _s.CurrentTarget?.Key ?? _selected;
        _statTarget.SetItems(_s.Targets.Where(t => t.Kind == TargetKind.Enemy).Select(t => new PickItem(t.Key, t.Name, Icon(KitGame.Current, t), t.Locked, t.Group)), keep);
    }

    void Measure()
    {
        if (KitGame.Current is not Game g) return;
        Target? t = _s.Targets.FirstOrDefault(x => x.Key == _statTarget.SelectedId);
        if (t == null) { _statsNote.Text = "请选择要作为对手测量的敌人。"; return; }
        if (!_s.StartPreview(g, t)) _statsNote.Text = "海图正忙；等它完成后再试。";
    }

    void FillStats()
    {
        _statsNote.Text = _s.PreviewNote.Length > 0 ? _s.PreviewNote : _s.Preview.Count == 0 ? "请选择敌人并点「测量」。" : "直接取自游戏本身，不进行战斗。命中率以所选敌人为准。";
        var l = _s.Preview;
        if (l.Count < 2) { _stats.Clear(); return; }
        StatLine a = l[0], b = l[1];
        var rows = new (string Name, double A, double B, bool HighGood, string Fmt)[]
        {
            ("每秒伤害", a.Dps, b.Dps, true, "0.#"),
            ("你的命中率", Pct(a.HitChance), Pct(b.HitChance), true, "P1"),
            ("最大伤害", a.MaxHit, b.MaxHit, true, "0"),
            ("最小伤害", a.MinHit, b.MinHit, true, "0"),
            ("攻击间隔（秒）", Sec(a.Interval), Sec(b.Interval), false, "0.00"),
            ("命中评级", a.Accuracy, b.Accuracy, true, "N0"),
            ("它对您的命中率", Pct(a.EnemyHitChance), Pct(b.EnemyHitChance), false, "P1"),
            ("闪避评级", a.Evasion, b.Evasion, true, "N0"),
            ("最大生命值", a.MaxHp, b.MaxHp, true, "N0"),
            ("Armour", a.Armour, b.Armour, true, "N0"),
            ("Lifesteal", a.Lifesteal, b.Lifesteal, true, "0.##"),
            ("暴击率", a.Crit, b.Crit, true, "0.##"),
        };
        TreeItem[] items = Kit.Rows(_stats, rows.Length);
        for (int i = 0; i < rows.Length; i++)
        {
            var (name, va, vb, high, fmt) = rows[i];
            items[i].SetText(0, name);
            items[i].SetText(1, va.ToString(fmt));
            items[i].SetText(2, vb.ToString(fmt));
            double d = vb - va;
            items[i].SetText(3, Math.Abs(d) < 1e-9 ? "" : (d > 0 ? "+" : "") + d.ToString(fmt));
            items[i].SetCustomColor(3, Math.Abs(d) < 1e-9 ? Kit.Dim : (d > 0) == high ? Kit.Good : Kit.Bad);
        }
        static double Pct(double v) => v > 1 ? v / 100 : v;
        static double Sec(double v) => v > 50 ? v / 1000 : v;
    }

    // ---- best setup ----

    void FillBestTargets()
    {
        if (KitGame.Current is Game g && _s.Targets.Count == 0) _s.Refresh(g);
        string? keep = _bestTarget.SelectedId ?? _selected ?? _s.CurrentTarget?.Key;
        _bestTarget.SetItems(_s.Targets.Select(t => new PickItem(t.Key, t.Name, Icon(KitGame.Current, t), t.Locked, t.Group)), keep);
    }

    void FillDrops()
    {
        if (KitGame.Current is not Game g) return;
        Target? t = _s.Targets.FirstOrDefault(x => x.Key == _bestTarget.SelectedId);
        var items = t == null ? new List<PickItem>() : ChartService.Drops(g, t).Select(d => new PickItem(d.Id, d.Name, null, false, $"约 1/{ChartService.Num(1 / d.Chance)}")).ToList();
        _dropItem.SetItems(items, _s.Settings.DropItem.Length > 0 ? _s.Settings.DropItem : null);
    }

    void FindBest()
    {
        if (KitGame.Current is not Game g) return;
        Target? t = _s.Targets.FirstOrDefault(x => x.Key == _bestTarget.SelectedId);
        if (t == null) { _bestStatus.Text = "请先选择一场战斗。"; return; }
        if (_goal.Selected == s_goals.Length && _s.Settings.DropItem.Length == 0) { _bestStatus.Text = "请先选择你想要的掉落物。"; return; }
        Setup start = _from.Selected == 1 ? _s.Settings.B : new Setup { Name = "保持现状", Unlimited = _s.Settings.B.Unlimited };
        _s.StartSearch(g, t, start);
        Refresh();
    }

    void FillBest()
    {
        // A cancelled or failed search has no setup to show or act on, only what it found before it stopped.
        SearchAnswer? a = _s.Answer is { Problem.Length: 0 } done ? done : null;
        string problem = _s.Answer?.Problem ?? "";
        SearchRequest? q = _s.Asked;
        Game? g = KitGame.Current;
        _equipOwned.Disabled = a == null || (a.Owned ?? (a.Upgrades.Count == 0 ? a.Best : null)) == null;
        _bestToB.Disabled = a?.BestResult == null;
        _ownedToB.Disabled = a?.Owned == null;
        _ownedToB.TooltipText = a?.Owned == null ? "当最优配装需要你尚未拥有的物品时显示" : "把你已拥有装备中的最优配装复制到配装 B";
        _saferToB.Disabled = a?.Safer == null;
        _saferToB.TooltipText = a?.Safer == null ? "当最优配装死亡或生命值偏低时显示" : "把更稳妥的配装复制到配装 B";
        if (q == null) { _bestTable.Clear(); _bestText.Text = "选择一场战斗和一个目标，然后点「查找最佳配装」。每个栏位的所有选项都会先用游戏自身数值测量（不进行战斗）；在每项数值上都被压制的选项会被淘汰，其余选项用相同的随机种子竞争，耗时短的优先。只有当提升超过运气波动时才会更换该栏位的装备。"; FillUpgrades(null); return; }
        Setup shown = a?.Best ?? _s.LiveBest ?? q.Base;
        TreeItem[] rows = Kit.Rows(_bestTable, q.Slots.Count);
        for (int i = 0; i < q.Slots.Count; i++)
        {
            SlotChoices sl = q.Slots[i];
            rows[i].SetText(0, sl.SlotName);
            rows[i].SetTooltipText(0, sl.SlotName);
            SetChoice(rows[i], 1, g, q.Base, sl);
            SetChoice(rows[i], 2, g, shown, sl);
            bool changed = Value(q.Base, sl) != Value(shown, sl) || (sl.IsWeapon && q.Base.Stance != shown.Stance);
            rows[i].SetCustomColor(2, changed ? Kit.Gold : Kit.Text);
            if (a != null && a.SlotGain.TryGetValue(sl.SlotId, out double gain) && Math.Abs(gain) > 1e-9)
            {
                rows[i].SetText(3, (gain > 0 ? "+" : "") + ChartService.Num(gain));
                rows[i].SetCustomColor(3, gain > 0 ? Kit.Good : Kit.Bad);
            }
            else rows[i].SetText(3, "");
            if (a?.Owned != null) SetChoice(rows[i], 4, g, a.Owned, sl); else rows[i].SetText(4, "");
            string id = Value(shown, sl);
            SlotOption? opt = sl.Options.FirstOrDefault(o => o.ItemId == id);
            rows[i].SetTooltipText(2, opt == null ? "" : opt.UpgradeId.Length > 0 ? $"升级 {opt.UpgradeFrom}：{opt.Cost}" : opt.Owned ? "" : "你尚未拥有这个");
        }

        var sb = new StringBuilder();
        sb.Append($"[b]{q.Target.Name}[/b]，目标：最多{q.GoalName}{(q.MaxDeaths <= 0 ? "，且不会死亡" : "")}\n");
        if (a == null)
        {
            if (_s.Searching) sb.Append("搜索中。目前找到的最优配装会显示在表格中，与当前不同的项以金色标出。\n");
            else if (problem.Length > 0) sb.Append($"[color=#ec7f6c]{(problem == "Cancelled" ? "已取消。表格显示的是停止前找到的最优结果；再点「查找最佳配装」可重新搜索。" : problem)}[/color]\n");
            _bestText.Text = sb.ToString();
            FillUpgrades(null);
            return;
        }
        Line(sb, "当前", a.Current, null, q.Goal);
        Line(sb, "最佳", a.BestResult, a.Current, q.Goal);
        if (a.Owned != null) Line(sb, "你拥有的最优", a.OwnedResult, a.Current, q.Goal);
        if (a.Safer != null) Line(sb, "更稳妥", a.SaferResult, a.Current, q.Goal);
        if (_s.Settings.DropItem.Length > 0 && a.BestResult != null && g != null)
        {
            var drop = ChartService.Drops(g, q.Target).FirstOrDefault(d => d.Id == _s.Settings.DropItem);
            double per = q.Goal == Metric.Runs ? a.BestResult.RateOf(Metric.Runs).Value : a.BestResult.RateOf(Metric.Kills).Value;
            if (drop.Chance > 0 && per > 0) sb.Append($"{drop.Name}：使用最优配装时大约每 {ChartService.Duration(3600 / (per * drop.Chance))} 一个。\n");
        }
        if (a.Upgrades.Count > 0)
        {
            sb.Append("\n[b]值得获取[/b]（相比你拥有的最优配装，每小时提升）\n");
            foreach (Upgrade u in a.Upgrades.Take(10))
            {
                sb.Append($"{u.Name}（{u.SlotName}）：+{ChartService.Num(u.Gain)} [color=#a7a49b]（至少 +{ChartService.Num(u.GainLow)}）[/color]");
                if (u.UpgradeId.Length > 0) sb.Append($"\n  [color=#a7a49b]升级 {u.UpgradeFrom}：{u.Cost}{(u.CanAfford ? "" : "（材料还不够）")}[/color]");
                sb.Append('\n');
            }
        }
        if (a.CloseCalls.Count > 0)
        {
            sb.Append("\n[b]难分胜负[/b]（两者表现相当，差异在运气范围内）\n");
            foreach (string c in a.CloseCalls) sb.Append(c + "\n");
        }
        _bestText.Text = sb.ToString();
        FillUpgrades(a);
    }

    void FillUpgrades(SearchAnswer? a)
    {
        string? keep = _upgradePick.Selected >= 0 && _upgradePick.Selected < _upgradePick.ItemCount ? _upgradePick.GetItemMetadata(_upgradePick.Selected).AsString() : null;
        _upgradePick.Clear();
        var ups = a?.Upgrades.Where(u => u.UpgradeId.Length > 0).ToList() ?? new();
        foreach (Upgrade u in ups)
        {
            _upgradePick.AddItem($"{u.Name}{(u.CanAfford ? "" : "（材料还不够）")}");
            _upgradePick.SetItemMetadata(_upgradePick.ItemCount - 1, u.UpgradeId);
            if (u.UpgradeId == keep) _upgradePick.Select(_upgradePick.ItemCount - 1);
        }
        _upgradePick.Visible = _upgradeNow.Visible = ups.Count > 0;
    }

    static string Value(Setup s, SlotChoices sl) => sl.Kind switch
    {
        SlotKind.Gear => s.Gear.TryGetValue(sl.SlotId, out string? g) ? g : "",
        SlotKind.Prayer => s.Prayers.TryGetValue(sl.SlotId, out string? p) ? p : "",
        SlotKind.Belt => s.Belt.TryGetValue(sl.SlotId, out string? b) ? b : "",
        SlotKind.Spell => s.Spell,
        SlotKind.Food => s.Food,
        _ => "",
    };

    static void SetChoice(TreeItem row, int col, Game? g, Setup s, SlotChoices sl)
    {
        string id = Value(s, sl);
        SlotOption? opt = sl.Options.FirstOrDefault(o => o.ItemId == id && (!sl.IsWeapon || o.Stance == s.Stance))
                          ?? sl.Options.FirstOrDefault(o => o.ItemId == id);
        string text = id.Length == 0 ? "无" : opt?.Name ?? ChartService.ItemName(g, id);
        row.SetText(col, text);
        Texture2D? icon = null;
        if (g != null && id.Length > 0 && sl.Kind is SlotKind.Gear or SlotKind.Belt or SlotKind.Food && g.Data.TryGetObject<Item>(id, out Item? it)) icon = Kit.Icon(it.Icon, 20);
        else if (g != null && id.Length > 0 && sl.Kind == SlotKind.Prayer && g.Data.TryGetObject<Prayer>(id, out Prayer? pr)) icon = Kit.Icon(pr.Icon, 20);
        row.SetIcon(col, icon!);
    }

    static void Line(StringBuilder sb, string name, FightResult? r, FightResult? now, Metric goal)
    {
        if (r == null) return;
        if (r.Failed) { sb.Append($"{name}：[color=#ec7f6c]{r.Note}[/color]\n"); return; }
        Rate g = r.RateOf(goal);
        sb.Append($"{name}：[b]{ChartService.Num(g.Value)}[/b] {ChartService.MetricName(goal)}/时");
        if (now != null && !now.Failed)
        {
            double was = now.RateOf(goal).Value;
            if (was > 0) sb.Append($" ({(g.Value - was) / was:+0%;-0%;0%})");
        }
        sb.Append($"，击杀 {ChartService.Num(r.RateOf(Metric.Kills).Value)}，死亡 {r.RateOf(Metric.Deaths).Value:0.##} 次，最低生命值 {r.LowestHp:P0}\n");
    }

    void EquipOwned()
    {
        if (KitGame.Current is not Game g || _s.Answer is not { Problem.Length: 0 } a) return;
        Setup? s = a.Owned ?? (a.Upgrades.Count == 0 ? a.Best : null) ?? a.Best;
        _bestStatus.Text = ChartService.Equip(g, s);
    }

    void UpgradeNow()
    {
        if (KitGame.Current is not Game g || _upgradePick.Selected < 0) return;
        string id = _upgradePick.GetItemMetadata(_upgradePick.Selected).AsString();
        _bestStatus.Text = ChartService.UpgradeNow(g, id);
    }
}
