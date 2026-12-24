using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Agility;
using Godot;
using MelvorModLoader;
using Astrolabe.UI;

namespace Astrolabe.Course;

/// <summary>
/// The queue window. Tabs on top (add a step, plan an item, saved and shared queues, history, options), the steps
/// table in the middle (drag to reorder, double-click to edit), then the selected-step buttons, the idle action
/// and the status line.
/// </summary>
sealed partial class QueueWindow
{
    static readonly string[] s_tabNames = { "添加步骤", "规划物品", "保存与分享", "历史", "选项", "工具带", "屠杀者", "精通" };
    static readonly Color s_currentRow = new(0.18f, 0.43f, 0.18f, 0.35f);

    readonly Queue _queue;
    readonly KitWindow _win;
    readonly OptionButton _queuePick;
    readonly Button _run, _stop;
    readonly Button[] _tabs = new Button[8];
    readonly Control[] _panels = new Control[8];
    SlayerPanel _slayer = null!;
    MasteryPanel _mastery = null!;
    readonly BeltEditor _beltEditor;
    readonly OptionButton _belt;
    readonly HBoxContainer _beltRow, _goldRow, _fundRow, _rewardRow;
    readonly CheckBox _sellOut, _reward;
    readonly OptionButton _funding;
    int _tab;
    bool _tabPinned;   // the player opened a tab while the queue runs (otherwise tabs fold away to give the table room)

    // add a step
    readonly ActionPicker _do;
    readonly OptionButton _goal;
    readonly SpinBox _amount;
    // "time passes" as hours and minutes; _amount still holds the total in minutes.
    readonly SpinBox _hours, _minutes;
    bool _syncingTime;
    readonly SearchPicker _target;
    readonly Button _add, _cancelEdit;
    // The step is locked: what opens it goes in first (null when it isn't locked, or what's earlier opens it).
    List<Step>? _addOpens;
    bool _addBlocked;
    readonly Label _now, _keep, _untilLabel, _summary;
    readonly HBoxContainer _goalRow;
    HBoxContainer _addRow = null!;
    OptionButton _where = null!;
    Label _rewardHint = null!, _beltNone = null!;
    Button _beltEdit = null!, _beltMake = null!;
    // The step being edited, kept as the step itself (see _selected): Save changes goes to it wherever it is now.
    Step? _editStep;
    int _editing
    {
        get => _editStep == null ? -1 : _queue.State.Steps.IndexOf(_editStep);
        set => _editStep = value >= 0 && value < _queue.State.Steps.Count ? _queue.State.Steps[value] : null;
    }
    bool _loading;   // filling the form from a step: keep its values instead of suggesting new ones

    // plan an item
    readonly OptionButton _planMode;
    readonly SpinBox _planAmount;
    readonly SearchPicker _planItem;
    readonly Tree _planTable;
    readonly Label _planNote;
    readonly LinkButton _toolsLink;
    Label _planTotal = null!, _planKey = null!;
    OptionButton _planFrom = null!, _planWhere = null!;
    readonly Button _planAdd;
    Planner? _planner;
    List<PlanLine> _plan = new();


    // history and options
    readonly Tree _history;
    OptionButton _historyShow = null!, _historyKeep = null!;
    Button _historyClear = null!, _historySeeAll = null!, _historyFlags = null!;
    PopupMenu? _clearMenu, _flagMenu;
    readonly List<HistoryEntry> _historyRows = new();
    (int Count, DateTime Last, int Seen, int Flags) _badgeFor = (-1, default, 0, 0);
    readonly Dictionary<string, bool> _historyOpen = new();
    (int Count, DateTime Last, int Show) _historyShown;
    HistoryEntry? _historyNewest;   // the newest entry when the history list was last filled
    static readonly int[] s_historyKeep = { 500, 2000, 10000 };
    CheckBox _optGear = null!, _optGauntlet = null!, _optLight = null!, _optPrayers = null!, _optFinesseFood = null!;
    readonly OptionButton _gear, _weapon, _stance;
    readonly MenuButton _light;
    readonly HBoxContainer _gearRow, _lightRow, _prayerRow, _foodRow;
    readonly OptionButton _prayers, _food;
    readonly Label _combatNote;
    GridContainer _gearGrid = null!;
    Label _gearNote = null!;

    // table and below
    readonly Tree _table;
    readonly ActionPicker _idle;
    readonly Label _idleNote, _status, _finish;
    double _finishAt;
    // The selected and ticked steps are kept as the steps themselves, not row numbers, so they stay on the same
    // steps when the running queue takes finished ones off or puts refill, food or gather steps in. The row numbers
    // below are read from where those steps are now.
    Step? _selStep;
    int _selected
    {
        get => _selStep == null ? -1 : _queue.State.Steps.IndexOf(_selStep);
        set => _selStep = value >= 0 && value < _queue.State.Steps.Count ? _queue.State.Steps[value] : null;
    }
    /// <summary>Ticked rows: Up, Down, Remove and dragging work on all of them at once.</summary>
    readonly TickSet _ticked;

    public QueueWindow(Queue queue)
    {
        _queue = queue;
        _ticked = new TickSet(() => _queue.State.Steps);
        _win = new KitWindow("航线", "编排你的行动：先做这个，再做那个，再做那个", new Vector2(940, 0));
        _win.SetPage("tab0");   // each tab has its own size
        _win.SetHelp(Help.Text);

        // ---- header ----
        _queuePick = new OptionButton { CustomMinimumSize = new Vector2(190, 0), TooltipText = "载入已保存的队列" };
        _queuePick.ItemSelected += OnQueuePicked;
        _run = Kit.Btn("开始", () =>
        {
            if (_queue.State.Running) _queue.Pause();
            else if (_queue.CanResume) { _tabPinned = false; _queue.Resume(); }
            else { _tabPinned = false; _queue.Start(); }
        }, action: true);
        _run.CustomMinimumSize = new Vector2(100, 0);
        _win.HeaderExtras.AddChild(_queuePick);
        _stop = WithTip(Kit.Btn("停止步骤", () => _queue.StopStep(remove: false)), "结束队列当前所在的步骤及其动作，并进入下一步。撤销可恢复。若要同时把它从列表移除，请右键单击该步骤。");
        _stop.Visible = false;
        _win.HeaderExtras.AddChild(_stop);
        _win.HeaderExtras.AddChild(_run);

        // ---- tabs ----
        var tabRow = new HBoxContainer();
        for (int i = 0; i < _tabs.Length; i++)
        {
            int at = i;
            _tabs[i] = Kit.Btn(s_tabNames[i], () => { _tabPinned = true; ShowTab(at == _tab && _panels[at].Visible ? -1 : at); });
            _tabs[i].ThemeTypeVariation = "标签页";
            _tabs[i].ToggleMode = true;
            tabRow.AddChild(_tabs[i]);
        }
        tabRow.MoveChild(_tabs[5], 3);   // Toolbelts, Slayer and Mastery sit before History
        tabRow.MoveChild(_tabs[6], 4);
        tabRow.MoveChild(_tabs[7], 5);
        _foldTabs = WithTip(Kit.Btn("收起", () => { _tabPinned = true; ShowTab(-1); }), "收起此标签页以看到更多列表内容。点击任意标签页可再次展开（点击已展开的标签页也会收起）。");
        tabRow.AddChild(Kit.Spacer());
        tabRow.AddChild(_foldTabs);
        _win.Body.AddChild(tabRow);

        // ---- add a step ----
        var addBox = Panel(0);
        _do = new ActionPicker(allowSell: true, allowBest: true);
        _do.Changed += OnActionPicked;
        var copyNow = Kit.Btn("复制我正在做的", () => _do.UseCurrent());
        copyNow.TooltipText = "填入你角色当前正在进行的动作";
        HBoxContainer doRow = Kit.Row(Field("动作"), _do.SkillBox, _do.ActionPick.Button, copyNow);
        addBox.AddChild(doRow);

        _untilLabel = Field("直到");
        _goal = new OptionButton { CustomMinimumSize = new Vector2(230, 0) };
        _goal.ItemSelected += _ => { RefreshTargets(); Suggest(); };
        _keep = Kit.Label("保留", null, 13, "Dim");
        _amount = Kit.Spin(new SpinBox { MinValue = 1, MaxValue = 10_000_000, Value = 100, CustomMinimumSize = new Vector2(130, 0) });
        // Typing "20" goes through "2" first. With the minimum at the next level (6), each first digit would become 6,
        // so the box takes lower numbers while you type and goes up to the minimum when you leave it or press Enter.
        _amount.AllowLesser = true;
        _amount.GetLineEdit().FocusExited += RaiseAmountToMin;
        _amount.GetLineEdit().TextSubmitted += _ => RaiseAmountToMin();
        _amount.ValueChanged += _ =>
        {
            if (!_amount.GetLineEdit().HasFocus()) RaiseAmountToMin();   // the arrows or the mouse wheel
            SyncTimeFromAmount();
            UpdateSummary();
        };
        _hours = Kit.Spin(new SpinBox { MinValue = 0, MaxValue = 1666, Format = Kit.SpinText(suffix: "小时"), CustomMinimumSize = new Vector2(100, 0), Visible = false });
        _minutes = Kit.Spin(new SpinBox { MinValue = 0, MaxValue = 59, Format = Kit.SpinText(suffix: "分钟"), CustomMinimumSize = new Vector2(110, 0), Visible = false });
        _hours.ValueChanged += _ => SyncAmountFromTime();
        _minutes.ValueChanged += _ => SyncAmountFromTime();
        _target = new SearchPicker(240) { Placeholder = "选择物品" };
        _target.Button.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        _target.Picked += _ => { Suggest(); };
        _add = Kit.Btn("添加步骤", AddStep, action: true);
        _add.CustomMinimumSize = new Vector2(150, 0);
        _cancelEdit = Kit.Btn("取消", StopEditing);
        _cancelEdit.Visible = false;
        _goalRow = Kit.Row(_untilLabel, _goal, _keep, _amount, _hours, _minutes, _target.Button);
        addBox.AddChild(_goalRow);
        BuildMore(addBox, _goalRow);
        _gear = new OptionButton { CustomMinimumSize = new Vector2(230, 0), TooltipText = "此步骤要穿的战斗配装。可在游戏的装备界面中设置配装。" };
        _gear.ItemSelected += _ => RefreshCombat();
        _weapon = new OptionButton { CustomMinimumSize = new Vector2(260, 0), TooltipText = "武器决定你可用的姿态。「最佳」会用你拥有的该配装风格下的每把武器与此怪物逐一比较。" };
        _weapon.ItemSelected += _ => RefreshCombat();
        _stance = new OptionButton { CustomMinimumSize = new Vector2(190, 0), TooltipText = "戳刺、劈砍、打击等每种攻击分别对应怪物的不同防御加成。防御越低，命中越多。" };
        _stance.ItemSelected += _ => UpdateSummary();
        _gearRow = Kit.Row(Field("穿戴"), _gear, Kit.Label("武器", null, 13, "Dim"), _weapon, Kit.Label("姿态", null, 13, "Dim"), _stance);
        addBox.AddChild(_gearRow);
        _light = new MenuButton { Flat = false, CustomMinimumSize = new Vector2(260, 0), TooltipText = "黑暗区域中的光照。自动会穿上你拥有的光照，直到补足黑暗：先选永不消耗的，再选每次战斗最便宜的，且不超过所需。可勾选任意数量物品以始终一起使用（自动仍会补足缺口，除非勾选「仅勾选的」），或选择「无」。" };
        _light.GetPopup().HideOnCheckableItemSelection = false;
        _light.GetPopup().IdPressed += LightPicked;
        _lightRow = Kit.Row(Field("光照"), _light);
        addBox.AddChild(_lightRow);
        _prayers = new OptionButton { CustomMinimumSize = new Vector2(260, 0), TooltipText = "战斗用的祝祭。配装自带会保留配装的祝祭。对战斗最佳会让星盘海图针对该怪物尝试你已解锁的每个祝祭，并保留帮助最大的那些（未安装海图时，使用你战斗风格最强的祝祭加最强的通用祝祭）。无会关闭祝祭，从而节省骨头。祝祭点通过埋葬仓库中的骨头维持（选项）。" };
        _prayers.AddItem("配装自带"); _prayers.SetItemMetadata(0, "");
        _prayers.AddItem("对战斗最佳"); _prayers.SetItemMetadata(1, PrayerCare.Best);
        _prayers.AddItem("无"); _prayers.SetItemMetadata(2, PrayerCare.None);
        _prayers.ItemSelected += _ => UpdateSummary();
        _prayerRow = Kit.Row(Field("祝祭"), _prayers);
        addBox.AddChild(_prayerRow);
        _food = new OptionButton { CustomMinimumSize = new Vector2(260, 0), TooltipText = "战斗用的食物。保持现状会保留配装的食物。治疗量最大和每点生命值最便宜会从「用以下食物治疗」（选项：食物）下的食物中挑选。对战斗最佳会让星盘海图针对该怪物尝试你的战斗加成食物与治疗量最大的食物。安装海图后，当食物撑不过一小时时步骤也会警告。" };
        _food.AddItem("保持现状"); _food.SetItemMetadata(0, "");
        _food.AddItem("单次治疗量最大"); _food.SetItemMetadata(1, "*heal");
        _food.AddItem("每点生命值最便宜"); _food.SetItemMetadata(2, "*cheap");
        _food.AddItem("对战斗最佳"); _food.SetItemMetadata(3, "*best");
        _food.ItemSelected += _ => UpdateSummary();
        _foodRow = Kit.Row(Field("食物"), _food);
        addBox.AddChild(_foodRow);
        _belt = new OptionButton { CustomMinimumSize = new Vector2(300, 0), TooltipText = "此步骤开始时装备的工具带套装。可在「工具带」标签页中制作套装。" };
        _belt.ItemSelected += _ => UpdateSummary();
        _sellOut = new CheckBox { Text = "产出后立即出售（绝不触碰已锁定的仓库堆叠）", ButtonPressed = true };
        _sellOut.Toggled += _ => UpdateSummary();
        _goldRow = Kit.Row(Field("金色"), _sellOut);
        addBox.AddChild(_goldRow);
        _funding = new OptionButton { CustomMinimumSize = new Vector2(460, 0),
            TooltipText = "「最多金币」和「最快经验」可以使用的材料。「自行采集」会保留你原有的库存：当只剩原有库存时停止制作，先去采集更多。" };
        _funding.AddItem("使用仓库中现有的");
        _funding.AddItem("只使用不从仓库取用任何东西的动作");
        _funding.AddItem("自行采集材料（不动用你的仓库库存）");
        _funding.AddItem("使用仓库中现有的，用完再采集更多");
        _funding.ItemSelected += _ => UpdateSummary();
        _fundRow = Kit.Row(Field("材料"), _funding);
        addBox.AddChild(_fundRow);
        _reward = new CheckBox { Text = "使用献祭砧台" };
        _reward.Toggled += _ => UpdateSummary();
        _rewardHint = Kit.Label("", null, 12, "Dim");
        _rewardRow = Kit.Row(Field("模式"), _reward, _rewardHint);
        addBox.AddChild(_rewardRow);
        _beltEdit = WithTip(Kit.Btn("编辑套装", () => OpenBelts()), "打开「工具带」标签页并定位到此技能");
        _beltNone = Kit.Label("", null, 13, "Dim");
        _beltMake = WithTip(Kit.Btn("新建套装", () => OpenBelts()), "打开「工具带」标签页并为此技能新建套装");
        _beltRow = Kit.Row(Field("工具带"), _belt, _beltEdit, _beltNone, _beltMake);
        addBox.AddChild(_beltRow);
        _combatNote = Wrapped("");
        addBox.AddChild(_combatNote);
        _summary = Wrapped("");
        _summary.AddThemeFontSizeOverride("font_size", 14);
        addBox.AddChild(_summary);
        _now = Kit.Label("", null, 12, "Dim");
        _where = new OptionButton { CustomMinimumSize = new Vector2(230, 0), TooltipText = "新步骤的插入位置。未选中任何步骤时，「所选步骤之后」等同于末尾。" };
        _where.AddItem("列表末尾");
        _where.AddItem("所选步骤之后");
        _where.AddItem("列表顶部");
        // Where it goes decides what's before it, and so whether a locked step needs what opens it.
        _where.ItemSelected += _ => UpdateSummary();
        _addRow = Kit.Row(_now, Kit.Spacer(), _where, _cancelEdit, _add);
        addBox.AddChild(_addRow);

        // ---- plan an item ----
        var planBox = Panel(1);
        _planMode = new OptionButton { CustomMinimumSize = new Vector2(150, 0) };
        _planMode.AddItem("再获得这么多");
        _planMode.AddItem("总共拥有这么多");
        _planMode.ItemSelected += _ => MakePlan();
        _planAmount = Kit.Spin(new SpinBox { MinValue = 1, MaxValue = 10_000_000, Value = 100, CustomMinimumSize = new Vector2(110, 0) });
        _planAmount.ValueChanged += _ => MakePlan();
        _planItem = new SearchPicker(260) { Placeholder = "选择要规划的物品", AutoSelect = false };
        _planItem.Picked += _ => MakePlan();
        _planAdd = Kit.Btn("把这些步骤添加到队列", AddPlan, action: true);
        Control planWhat = Kit.Row(Field("规划"), _planMode, _planAmount, Kit.Label("个", null, 13, "Dim"), _planItem.Button);
        planBox.AddChild(planWhat);
        _planFrom = new OptionButton { CustomMinimumSize = new Vector2(380, 0),
            TooltipText = "全部采集会保留你仓库里已有的东西：每个步骤都在你的库存之上另行采集。" };
        _planFrom.AddItem("优先使用仓库中现有的");
        _planFrom.AddItem("全部采集（保留我的仓库库存不动）");
        _planFrom.ItemSelected += _ => MakePlan();
        Control planFrom = Kit.Row(Field("材料"), _planFrom);
        planBox.AddChild(planFrom);
        // Ways the plan doesn't use: Apple Pie by Cooking, not by thieving it from a chef.
        var avoidRow = Kit.Row(Field("避免"));
        foreach (var (key, label) in Planner.AvoidKinds)
        {
            string k = key;
            avoidRow.AddChild(Kit.Check(label, _queue.State.PlanAvoid.Contains(k), on =>
            {
                _queue.SetOption(qs => { if (on) qs.PlanAvoid.Add(k); else qs.PlanAvoid.Remove(k); });
                MakePlan();
            }, k switch
            {
                "扒窃" => "绝不通过扒窃获取材料：改用其他方式制作或采集",
                "Combat" => "绝不为怪物掉落而战斗",
                "商店" => "绝不从商店购买（也不添加「为商店赚取最多金币」的步骤）",
                _ => "绝不通过打开宝箱、卡包或矿团获取材料",
            }));
        }
        avoidRow.AddChild(Kit.Label("「先制作所需材料」同样使用这些选项", null, 12, "Dim"));
        planBox.AddChild(avoidRow);
        _planTable = MakeTable(new[] { "步骤", "直到仓库拥有", "仓库数量", "约需时间" }, new[] { 340, 210, 100, 130 }, 2, 150,
            expandCols: new[] { 0, 1 }, ratios: new[] { 3, 2, 0, 0 });
        planBox.AddChild(_planTable);
        _planTotal = Kit.Label("", null, 14);
        _planKey = Kit.Label("", null, 12, "Dim");
        _planKey.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _planKey.CustomMinimumSize = new Vector2(860, 0);
        _planNote = Wrapped("");
        planBox.AddChild(_planTotal);
        planBox.AddChild(_planKey);
        _planWhere = new OptionButton { CustomMinimumSize = new Vector2(230, 0), TooltipText = "步骤的插入位置。未选中任何步骤时，「所选步骤之后」等同于末尾。" };
        _planWhere.AddItem("列表末尾");
        _planWhere.AddItem("所选步骤之后");
        _planWhere.AddItem("列表顶部");
        // Astrolabe Tools is the separate desktop app that reads the save for your own rates: say so with a link.
        _toolsLink = new LinkButton { Text = "获取星盘工具", Uri = ToolsPage, Visible = false, TooltipText = "免费的桌面应用（不是模组）：读取你的存档，让规划器使用你自己的速率，而非游戏基础速率。" };
        _toolsLink.AddThemeColorOverride("font_color", Kit.Gold);
        // The note wraps over several lines; the link and buttons keep their own height, at the row's foot.
        _toolsLink.SizeFlagsVertical = Control.SizeFlags.ShrinkEnd;
        _planWhere.SizeFlagsVertical = Control.SizeFlags.ShrinkEnd;
        _planAdd.SizeFlagsVertical = Control.SizeFlags.ShrinkEnd;
        Control planAddRow = Kit.Row(_planNote, _toolsLink, Kit.Spacer(), _planWhere, _planAdd);
        planBox.AddChild(planAddRow);
        _planNote.CustomMinimumSize = new Vector2(420, 0);

        // ---- saved and shared ----
        BuildSaved(Panel(2));

        // ---- history ----
        _beltEditor = new BeltEditor(_queue, Panel(5));
        _slayer = new SlayerPanel(_queue, Panel(6));
        _mastery = new MasteryPanel(_queue, Panel(7));

        var historyBox = Panel(3);
        _history = new Tree
        {
            Columns = 2, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row,
            CustomMinimumSize = new Vector2(0, 220), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        _history.SetColumnExpand(0, false);
        _history.SetColumnCustomMinimumWidth(0, 96);
        _history.SetColumnExpand(1, true);
        // Days fold: click the day (or its arrow). Today and yesterday start open, older days folded.
        // Click a day to fold it; click a yellow line to mark it seen.
        _history.ItemSelected += () =>
        {
            TreeItem? it = _history.GetSelected();
            if (it == null) return;
            if (it.GetMetadata(0).VariantType == Variant.Type.String)
            {
                it.Collapsed = !it.Collapsed;
                Callable.From(() => _history.DeselectAll()).CallDeferred();
            }
            else if (it.GetMetadata(0).VariantType == Variant.Type.Int) SeeLine(it);
        };
        _history.ItemCollapsed += it =>
        {
            if (it.GetMetadata(0).VariantType == Variant.Type.String) _historyOpen[it.GetMetadata(0).AsString()] = !it.Collapsed;
        };
        _historyShow = new OptionButton { CustomMinimumSize = new Vector2(260, 0) };
        _historyShow.AddItem("全部内容");
        _historyShow.AddItem("仅高亮行");
        _historyShow.ItemSelected += _ => RefreshHistory(force: true);
        Control historyTop = Kit.Row(Kit.Label("显示", null, 13, "Dim"), _historyShow, Kit.Spacer(),
            _historySeeAll = WithTip(Kit.Btn("全部标为已读", () => { _queue.MarkSeen(_queue.History); RefreshHistory(force: true); }), "停止对高亮行计数"),
            _historyFlags = WithTip(Kit.Btn("高亮", HighlightMenu), "选择历史中用黄色高亮的内容"),
            WithTip(Kit.Btn("全部展开", () => FoldHistory(false)), "展开每一天"),
            WithTip(Kit.Btn("全部折叠", () => FoldHistory(true)), "折叠每一天"),
            WithTip(Kit.Btn("复制", CopyHistory), "复制当前显示的内容，便于粘贴到错误报告或消息中"));
        historyBox.AddChild(historyTop);
        historyBox.AddChild(_history);
        _historyKeep = new OptionButton { CustomMinimumSize = new Vector2(150, 0),
            TooltipText = "此角色保留多少历史记录。更早的行会从标签页与磁盘中删除。" };
        foreach (int n in s_historyKeep) _historyKeep.AddItem($"{n:N0} 行");
        _historyKeep.ItemSelected += i => _queue.SetHistoryLimit(s_historyKeep[(int)i]);
        _historyClear = WithTip(Kit.Btn("清空", HistoryClearMenu), "清除更早的天数，或清除全部");
        historyBox.AddChild(Kit.Row(Kit.Label("黄色行需要查看：点击可标为已读。保留最后", null, 12, "Dim"), _historyKeep, Kit.Spacer(), _historyClear));

        // ---- options ----
        BuildOptions(Panel(4));

        // ---- the steps ----
        // State grows with the window too (it holds the time left), so widening the window shows all of it.
        _table = MakeTable(new[] { "#", "动作", "直到", "状态" }, new[] { 62, 280, 260, 340 }, 1, 230, expandCols: new[] { 1, 2, 3 }, ratios: new[] { 1, 4, 4, 3 });
        _table.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _table.ItemSelected += () =>
        {
            TreeItem? it = _table.GetSelected();
            _selectedGroup = GroupOf(it);
            _selected = _selectedGroup.Length > 0 ? _queue.GroupRows(_selectedGroup).FirstOrDefault(-1) : it?.GetMetadata(0).AsInt32() ?? -1;
            if (_where.Selected == 1) UpdateSummary();   // "after the selected step" moved
        };
        // A click on a group's heading (its arrow or its line) folds or opens it.
        _table.GuiInput += OnTableInput;
        _table.ItemEdited += () =>
        {
            TreeItem? it = _table.GetEdited();
            if (it == null || it.GetMetadata(0).VariantType == Variant.Type.Nil) return;
            int i = it.GetMetadata(0).AsInt32();
            if (it.IsChecked(0)) _ticked.Add(i); else _ticked.Remove(i);
            UpdateTickHint();
        };
        _table.ItemActivated += () =>
        {
            TreeItem? it = _table.GetSelected();
            if (GroupOf(it).Length > 0) return;
            int i = it?.GetMetadata(0).AsInt32() ?? -1;
            if (i >= 0) Edit(i);
        };
        _table.AllowRmbSelect = true;
        _table.ItemMouseSelected += (at, button) => { if (button == (long)MouseButton.Right) RowMenu(); };
        SetUpDragging();
        _win.Body.AddChild(_table);

        _win.Body.AddChild(Kit.Row(
            WithTip(Kit.Btn("编辑", () => { if (_selectedGroup.Length == 0) WithStep(Edit); }), "修改所选步骤（也可双击它）"),
            WithTip(Kit.Btn("上移", () => MoveRows(-1)), "将已勾选的步骤（或所选步骤）上移一位。组内步骤在组内移动，越过首步或末步则移到组外；选中组标题行可移动整组"),
            WithTip(Kit.Btn("下移", () => MoveRows(1)), "将已勾选的步骤（或所选步骤）下移一位。组内步骤在组内移动，越过首步或末步则移到组外；选中组标题行可移动整组"),
            WithTip(Kit.Btn("移除", RemoveRows), "移除已勾选的步骤（或所选步骤）"),
            WithTip(Kit.Btn("复制", DuplicateRows), "在已勾选步骤（或所选步骤）之后紧接放一份副本"),
            WithTip(Kit.Btn("从此处开始", () => WithStep(i => { _tabPinned = false; _queue.Start(i); })), "从所选步骤开始运行队列；它上面的步骤会被略过（不运行，也不标记为已完成）"),
            _undo = Kit.Btn("撤销", () => _queue.Undo()),
            Kit.Spacer(),
            _stepHint = Kit.Label("", null, 12, "Dim"),
            WithTip(Kit.Btn("全部勾选", ToggleTicks), "勾选所有步骤，或清除所有勾选"),
            WithTip(Kit.Btn("移除已完成", _queue.RemoveDone), "将所有已完成或已跳过的步骤从列表中移除"),
            WithTip(Ask("移除全部", "再按一次即全部移除", _queue.Clear), "清空队列（撤销可恢复）")));
        var stepRow = (Control)_win.Body.GetChild(_win.Body.GetChildCount() - 1);

        // Naming a group (making one, or renaming): a line under the list, shown only while you type the name.
        _groupName = new LineEdit { CustomMinimumSize = new Vector2(420, 0), PlaceholderText = "分组名称" };
        _groupName.TextChanged += t => _groupNameOk.Disabled = t.Trim().Length == 0;
        _groupName.TextSubmitted += _ => GroupNameOk();
        _groupNameAsk = Kit.Label("", null, 13, "Dim");
        _groupNameOk = Kit.Btn("保存", GroupNameOk, action: true);
        _groupNameRow = Kit.Row(_groupNameAsk, _groupName, _groupNameOk, Kit.Btn("取消", () => { _groupNameRow.Visible = false; _groupNameDone = null; }));
        _groupNameRow.Visible = false;
        _win.Body.AddChild(_groupNameRow);

        _idle = new ActionPicker(allowNone: true);
        _idle.Changed += () => _queue.SetIdle(_idle.Selected);
        _win.Body.AddChild(Kit.Row(Kit.Label("当队列等待或结束时，执行", null, 13, "Dim"), _idle.SkillBox, _idle.ActionPick.Button,
            WithTip(Kit.Btn("复制我正在做的", () => _idle.UseCurrent()), "将空闲动作设为角色当前正在进行的动作")));
        var idleRow = (Control)_win.Body.GetChild(_win.Body.GetChildCount() - 1);
        _idleNote = Kit.Label("", null, 12, "Dim");
        _win.Body.AddChild(_idleNote);
        _status = Kit.Label("", Kit.Good, 14);
        _status.ClipText = true;
        _win.Body.AddChild(_status);
        _finish = Kit.Label("", null, 13, "Dim");
        _finish.TooltipText = "正在进行的步骤按目前的速度估算；其余步骤按规划器的速率（制作类技能用你自己的速率，其余为游戏基础速率或来自星盘工具的你自己的速率），"
            + "并逐步骤结转等级与仓库数量。使用基础速率时，你的加成会让它更快。";
        _finish.MouseFilter = Control.MouseFilterEnum.Pass;
        _win.Body.AddChild(_finish);

        _win.Opened += OnOpened;
        _queue.Changed += () => { if (_win.Visible) Rebuild(); };

        void Tab(int i) { _tabPinned = true; ShowTab(i); }
        void Opt(int i) { Tab(4); ShowOptPage(i); }
        Control addBoxCard = _panels[0];
        _win.SetTours(
            ("基础入门（从这里开始）", new[]
            {
                new TourStep("航线能做什么", "航线会按顺序执行你的动作：砍 500 根原木，然后把它们烧掉，再战斗到 40 级。建好列表，按 [b]开始[/b]，它就会在你游玩、空闲或离开时持续运行。"),
                new TourStep("标签页", "每个标签页都在列表上方展开。[b]添加步骤[/b] 和 [b]规划物品[/b] 用来创建步骤，[b]保存与分享[/b] 保存队列，[b]工具带[/b] 和 [b]屠杀者[/b] 用来配置装备与任务，[b]历史[/b] 显示发生过的事，[b]选项[/b] 改变它的行为。每个标签页在 [b]导览[/b] 按钮下都有各自的导览。", () => tabRow, () => Tab(0)),
                new TourStep("收起", "收起当前打开的标签页，让列表获得更多空间。点击任意标签页可再次展开；点击已展开的标签页也会收起。队列运行期间，标签页会自动收起，直到你手动展开一个。", () => _foldTabs, () => Tab(0)),
                new TourStep("创建步骤", "选择技能和动作，设定结束条件，然后按 [b]添加步骤[/b]。[b]添加步骤[/b] 导览会介绍所有选项。", () => addBoxCard, () => Tab(0)),
                new TourStep("步骤列表", "步骤从上到下依次运行。[b]状态[/b] 显示进度与剩余时间。拖动行可重新排序，双击可编辑，右键可编辑、复制、从此处开始、移动和移除。勾选复选框可同时操作多个步骤。", () => _table),
                new TourStep("编辑列表", "这些按钮作用于已勾选的步骤，若没有勾选则作用于所选步骤。[b]撤销[/b] 可撤回上一次更改，包括 [b]移除全部[/b] 或载入已保存的队列。[b]移除全部[/b] 需要再按一次确认。", () => stepRow),
                new TourStep("开始", "运行队列。运行时此按钮会暂停队列；按 [b]继续[/b] 后从同一步骤接着进行，保留计数与计时。[b]停止步骤[/b]（步骤进行时显示在旁边）会结束该步骤并进入下一步。[b]从此处开始[/b] 从所选步骤开始（对第 1 步使用时等于重新开始队列）。", () => _run),
                new TourStep("当它等待或结束时", "队列等待（食物、补充）期间或最后一步完成之后，你的角色要做什么，这样它永远不会闲着。", () => idleRow),
                new TourStep("你的队列", "显示队列名称；自保存以来有改动时会带有 *。在这里选择「保存更改」，或选择一个已保存的队列来载入。", () => _queuePick),
                new TourStep("就这些", "用快捷键可在任何地方打开航线（模组菜单可查看和修改快捷键）。[b]帮助[/b] 有详细说明，[b]导览[/b] 会逐个标签页带你走一遍。", null, () => Tab(0)),
            }),
            ("添加步骤", new[]
            {
                new TourStep("动作", "选择技能，再选择动作。除了单个动作，还有 [b]最快经验[/b] 和 [b]最多金币[/b]（它们会挑选最佳动作并随等级切换）、[b]从仓库出售[/b]，以及灵巧的每条路径或「（最佳路径）」。[b]复制我正在做的[/b] 会填入角色当前的动作。", () => doRow, () => Tab(0)),
                new TourStep("直到", "当步骤结束时：技能达到某等级、仓库拥有一定数量的物品、你获得一定数量、完成 N 次、经过一段时间、只剩一定数量的某物品，或者它自行停止。数量从你当前的状态起算。[b]+ 或[/b] 可再加一个目标：其中任一目标达成即结束步骤。[b]+ 仅当[/b] 可添加条件（等级、仓库数量、货币）：到该步骤轮到时若不满足，则跳过或等待。", () => _goalRow, () => Tab(0)),
                new TourStep("更多选项", "所选动作会显示对应的行：[b]穿戴[/b]（战斗的武器与姿态）；[b]材料[/b]（用于「最快经验」和「最多金币」：使用仓库现有、不动用仓库、全部采集，或先用仓库现有再采集更多）；[b]模式[/b]（献祭砧台或星象祭品）；[b]工具带[/b]（工具带标签页中的套装）。", () => addBoxCard, () => Tab(0)),
                new TourStep("摘要", "准确说明此步骤将做什么以及大约多快。黄色表示有内容需要先看一眼：你还没有的等级、仓库已经足够的数量、缺少的工具带物品。", () => _summary, () => Tab(0)),
                new TourStep("添加", "选择插入位置（末尾、所选步骤之后或顶部），然后按 [b]添加步骤[/b]。编辑步骤（双击它）时，这里会改为显示 [b]保存更改[/b] 和 [b]取消[/b]。", () => _addRow, () => Tab(0)),
            }),
            ("规划物品", new[]
            {
                new TourStep("规划什么", "再获得 N 个某物品，或总共拥有 N 个。航线会算出获取它的全部步骤：以你当前等级最省成本的制作方式，然后对每种材料依此类推。", () => planWhat, () => Tab(1)),
                new TourStep("材料", "[b]优先使用仓库中现有的[/b] 只采集缺少的部分。[b]全部采集[/b] 会保留你的库存，并在其上另行采集。", () => planFrom, () => Tab(1)),
                new TourStep("规划结果", "每个步骤一行，材料在前：做什么、直到仓库拥有多少、你现在有多少、约需多久。蓝色行会自行完成（农务、畜牧、磨坊）；黄色行需要你亲自处理，悬停可查看原因。", () => _planTable, () => Tab(1)),
                new TourStep("添加步骤", "一次把所有步骤放入队列中你选的位置。每个步骤都以「直到仓库拥有」计数，因此已完成的步骤会被快速跳过。", () => planAddRow, () => Tab(1)),
            }),
            ("保存与分享", new[]
            {
                new TourStep("当前", "你当前的队列：它的名称，以及它与已保存副本不同时显示的「保存后有改动」。[b]保存[/b] 会覆盖那个副本；[b]另存为新队列[/b] 会用另一个名称保留一份。", () => _curName.GetParent() as Control, () => Tab(2)),
                new TourStep("已保存的队列", "所有已保存的队列，含步骤数与保存时间。它们由你所有角色共享。点击一个可在右侧查看其步骤；双击即可载入。", () => _savedTable, () => Tab(2)),
                new TourStep("可执行的操作", "[b]载入[/b] 会替换你的队列（并停止它；撤销可恢复你的队列）。[b]添加到我的队列[/b] 保留你的队列并把它的步骤接在后面。[b]复制代码[/b] 生成分享代码。重命名和删除（需按两次）也在这里。", () => _savedButtons, () => Tab(2)),
                new TourStep("分享代码", "粘贴代码（来自朋友或 wiki 规划器），航线会在做任何改动之前显示其中的内容。然后可把它加入你的队列、用它替换你的队列，或另存为新队列。[b]把当前队列复制为代码[/b] 可生成一段用于分享的代码。", () => _codeEdit.GetParent() as Control, () => Tab(2)),
            }),
            ("工具带", new[]
            {
                new TourStep("套装", "工具带套装是某个技能应当装配的工具、服装与消耗品。选择技能，再选择一个套装，或从空白开始，或按当前配置开始。", () => _beltEditor.Top, () => Tab(5)),
                new TourStep("命名与保存", "给它起名并按 [b]保存套装[/b]（* 表示有未保存的更改）。它会显示有多少步骤使用该套装。[b]立即装上[/b] 会马上装备它。", () => _beltEditor.NameRow, () => Tab(5)),
                new TourStep("栏位", "每个栏位：装入什么（或保持原样）、当前状态（套装会改变的地方显示为黄色）、你有多少，以及消耗品的补满数量。补满的物品在步骤进行中用尽时，队列会从仓库再取或先制作它，然后继续。", () => _beltEditor.Grid, () => Tab(5)),
                new TourStep("使用套装", "在「添加步骤」中，于 [b]工具带[/b] 一栏选择套装。步骤开始时就会装上。选项里有穿戴装备的开关。", null, () => Tab(5)),
            }),
            ("屠杀者", new[]
            {
                new TourStep("大师", "每位屠杀者大师当前的任务、目前击杀数，以及延长或刷新的花费。点击某位大师以处理其任务。", () => _slayer.Table, () => Tab(6)),
                new TourStep("所选大师", "立即延长或刷新任务、在队列之外直接开打、让航线按规则延长该大师的任务，或切换游戏自带的自动屠杀者。", () => _slayer.Buttons, () => Tab(6)),
                new TourStep("规则", "[b]屠杀者任务[/b] 步骤会自动做什么：绝不花掉低于储备线的硬币、总是刷新你列出的怪物、刷新位于你无法进入区域的任务，以及（若勾选）即使在屠杀者任务步骤之外也应用这些规则。", () => _slayer.Rules, () => Tab(6)),
                new TourStep("屠杀者任务步骤", "在「添加步骤」中选择战斗，再选屠杀者任务。它会去打能接的最高阶大师的任务，完成一个后转向下一个，达到你设定的任务数后停止。开启护手选项（选项 > 装备与战斗）时会戴上你的屠杀者护手。", null, () => Tab(6)),
            }),
            ("历史", new[]
            {
                new TourStep("发生过的事", "每个步骤的开始、完成或跳过、进食、装备更换，最新的在前。每一天可折叠：点击即可。今天和昨天默认展开。黄色行需要查看：点击可标为已读。标签页上会显示剩余数量。", () => _history, () => Tab(3)),
                new TourStep("筛选与复制", "[b]高亮[/b] 选择哪些内容变黄（跳过的步骤、暂停、未成功的事情、耗尽、队列完成）。[b]全部标为已读[/b] 会清空计数。可只看高亮行、展开或折叠每一天，并复制显示的内容用于错误报告。", () => historyTop, () => Tab(3)),
                new TourStep("保留多少", "每个角色保留最后 500、2,000 或 10,000 行。[b]清除[/b] 可清除今天之前的天数、早于一周的天数，或全部内容。", () => _historyClear.GetParent() as Control, () => Tab(3)),
            }),
            ("选项", new[]
            {
                new TourStep("分页", "选项分为五个分区。在左侧选择一个。依赖其他选项的设置会位于其下方，并在其关闭时变暗。", () => _optNav[0].GetParent() as Control, () => Opt(0)),
                new TourStep("队列", "结束后重新开始、移除已完成步骤、仓库满时暂停，以及需要你处理时发出声音并闪烁任务栏。", () => _optPages[0], () => Opt(0)),
                new TourStep("装备与战斗", "步骤开始时穿上各步骤的装备。其下是：默认战斗配装、屠杀者护手、黑暗区域用的光照和祝祭点。以及弹药耗尽时补充。", () => _optPages[1], () => Opt(1)),
                new TourStep("扒窃与灵巧", "最佳经验装备与食物：保持加成食物（寿司、汤）选中，并在一次失败可能将你击倒前用普通食物治疗，触发阈值按你的设置。", () => _optPages[2], () => Opt(2)),
                new TourStep("食物", "战斗中：保持战斗加成食物选中并用普通食物治疗，在怪物一击可能将你击倒时治疗（或仅在低于设定的生命值百分比时），并在食物吃完时切换。之后是战斗、扒窃与灵巧共用的设置：进食顺序、治疗食物耗尽时步骤的处理方式（「制作一些」会显示将制作什么及如何制作），以及按分组折叠的食物列表；取消勾选某食物即可将其排除。", () => _optPages[3], () => Opt(3)),
                new TourStep("显示", "队列运行时显示当前步骤的小面板，以及游戏技能与战斗页面上的「队列」按钮。", () => _optPages[4], () => Opt(4)),
            }));
    }

    public void SetKeyLabel(string key) => _win.CloseText = key.Length > 0 ? $"关闭 ({key})" : "关闭";
    public void Toggle() => _win.Toggle();
    public void Open() => _win.Open();

    /// <summary>The goal of the step last added here, for <see cref="QuickAdd"/>.</summary>
    StepGoal? _lastGoal;

    /// <summary>
    /// Adds a step for this action to the end of the queue without opening the window (Shift+click on the game pages'
    /// Queue button): the last added step's goal where it fits, with an amount from where you are now. Returns what it
    /// added; "" when the action needs a look first (nothing picked, locked, a step being edited) and the form opened.
    /// </summary>
    public string QuickAdd(ActionRef r)
    {
        if (KitGame.Current is not Game game || _editing >= 0 || r.Target.Length == 0) { AddFrom(r); return ""; }
        _do.Fill(game);
        _do.Show(r);
        ClearMore();
        OnActionPicked();
        if (_do.Selected is not { } picked || picked.Entity != r.Entity || picked.Target != r.Target) { AddFrom(r); return ""; }
        if (_lastGoal is { } last && _goal.GetItemIndex((int)last.Goal) >= 0)
        {
            if (SelectedGoal != last.Goal) { SelectGoal(last.Goal); RefreshTargets(); Suggest(); }
            // These amounts mean the same for any action; a level or a bank count starts from yours.
            if (last.Goal is Goal.MoreItems or Goal.Times or Goal.Minutes) _amount.Value = last.Amount;
        }
        UpdateSummary();
        if (_addBlocked || _addOpens != null || BuildStep() is not { } step)
        {
            _win.Open();
            _tabPinned = true;
            ShowTab(0);
            return "";
        }
        int where = _where.Selected;
        _where.Select(0);   // the end
        try { AddStep(); }
        finally { _where.Select(where); }
        return $"已添加{Queue.Label(step)}，{step.GoalText()}";
    }

    /// <summary>Opens the Add a step tab with this action picked (the Queue button on the game's skill pages).</summary>
    public void AddFrom(ActionRef r)
    {
        _win.Open();
        if (_editing >= 0) StopEditing();
        _tabPinned = true;
        ShowTab(0);
        if (KitGame.Current is not Game game) return;
        _do.Fill(game);
        _do.Show(r);
        OnActionPicked();
    }

    /// <summary>Opens the planner on an item (sent by another mod, such as Spyglass). Item id: local or full.</summary>
    public void PlanFor(string item, int amount)
    {
        _win.Open();
        _tabPinned = true;
        ShowTab(1);
        if (_planItem.SelectedId == null || _planItem.SelectedId != Catalog.Local(item)) FillPlanItems();
        _planItem.Select(Catalog.Local(item));
        _planMode.Select(0);
        _planAmount.Value = Math.Max(1, amount);
        MakePlan();
    }

    // ---- building blocks ----

    VBoxContainer Panel(int index)
    {
        var card = new PanelContainer { ThemeTypeVariation = "Card", Visible = index == 0 };
        var box = new VBoxContainer();
        card.AddChild(box);
        _panels[index] = card;
        _win.Body.AddChild(card);
        return box;
    }

    static Label Field(string text)
    {
        var l = Kit.Label(text, null, 13, "Dim");
        l.CustomMinimumSize = new Vector2(82, 0);
        return l;
    }

    static Label Wrapped(string text)
    {
        var l = Kit.Label(text, null, 12, "Dim");
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.CustomMinimumSize = new Vector2(860, 0);
        return l;
    }

    static VBoxContainer Column(params Control[] items)
    {
        var v = new VBoxContainer();
        foreach (Control c in items) v.AddChild(c);
        return v;
    }

    CheckBox Option(string text, Func<QueueState, bool> get, Action<QueueState, bool> set)
    {
        var c = new CheckBox { Text = text };
        c.Toggled += on => _queue.SetOption(s => set(s, on));
        c.SetMeta("opt", text);
        _options.Add((c, get));
        return c;
    }
    readonly List<(CheckBox Box, Func<QueueState, bool> Get)> _options = new();

    static Tree MakeTable(string[] titles, int[] widths, int iconCol, int minHeight, int[]? expandCols = null, int[]? ratios = null)
    {
        var t = new Tree
        {
            Columns = titles.Length,
            ColumnTitlesVisible = true,
            HideRoot = true,
            SelectMode = Tree.SelectModeEnum.Row,
            CustomMinimumSize = new Vector2(0, minHeight),
        };
        for (int c = 0; c < titles.Length; c++)
        {
            t.SetColumnTitle(c, titles[c]);
            t.SetColumnTitleAlignment(c, HorizontalAlignment.Left);
            t.SetColumnCustomMinimumWidth(c, widths[c]);
            t.SetColumnExpand(c, expandCols?.Contains(c) ?? c < 2);
            if (ratios != null) t.SetColumnExpandRatio(c, ratios[c]);
        }
        return t;
    }

    void ShowTab(int which)
    {
        _tab = which < 0 ? _tab : which;
        for (int i = 0; i < _panels.Length; i++)
        {
            _panels[i].Visible = i == which;
            _tabs[i].SetPressedNoSignal(i == which);
        }
        _foldTabs.Visible = which >= 0;
        _win.SetPage(which < 0 ? "list" : which == 4 ? $"tab4.{_optPage}" : $"tab{which}");
        if (which == 1) { if (_planItem.SelectedId == null) FillPlanItems(); else MakePlan(); }
        if (which == 2) RefreshSaved();
        if (which == 3) RefreshHistory(force: true);
        if (which == 4) RefreshOptions();
        if (which == 5) _beltEditor.Refresh();
        if (which == 6) _slayer.Refresh();
        if (which == 7) _mastery.Refresh();
        if (which == 0) RefreshTargets();   // picks up gear and option changes made on other tabs
    }

    Button _undo = null!, _foldTabs = null!;
    PopupMenu? _rowMenu;
    Label _stepHint = null!;

    void WithStep(Action<int> act)
    {
        if (_selected >= 0 && _selected < _queue.State.Steps.Count) act(_selected);
    }

    void OnOpened()
    {
        Game? game = KitGame.Current;
        if (game != null)
        {
            _do.Fill(game);
            _idle.Fill(game);
            _idle.Show(_queue.State.Idle);
            PlanData.Get(_queue.Folder, _queue.Log);   // start loading the planner data early
        }
        ShowTab(_queue.State.Running && !_tabPinned ? -1 : _tab);
        if (game != null && _editing < 0 && _goal.ItemCount == 0) OnActionPicked(); else RefreshTargets();
        Rebuild();
    }

    // ---- add or edit a step ----
    //
    // Every choice narrows the next: the action decides which goals make sense, the goal decides what the
    // picker lists (only that action's products and drops, or only the skills it trains), and the amount
    // starts from where you are now. The line under the form says what the step will do before it is added.

    Goal SelectedGoal => _do.IsBank ? Goal.BankCount : _goal.Selected < 0 ? Goal.Minutes : (Goal)_goal.GetItemId(_goal.Selected);

    void SelectGoal(Goal g)
    {
        int i = _goal.GetItemIndex((int)g);
        if (i >= 0) _goal.Select(i);
    }

    static bool IsDungeon(Game game, ActionRef a) =>
        a.Area.Length > 0 && a.Area == a.Target && Catalog.Skills(game).Any(s => s.Id == a.Entity);

    /// <summary>The goals that make sense for the picked action, most useful first.</summary>
    List<(Goal Goal, string Text)> GoalsFor(Game game, ActionRef? a)
    {
        var list = OwnGoalsFor(game, a);
        if (a == null) return list;
        // Goals about what you have fit any action (Slayer Coins while fighting, GP while thieving).
        if (Uses(game, a) is not { Count: 0 }) list.Add((Goal.ItemLeft, GoalName(Goal.ItemLeft)));   // not for one that uses nothing up
        if (list.All(x => x.Goal != Goal.Gold)) list.Add((Goal.Gold, GoalName(Goal.Gold)));
        list.Add((Goal.Currency, GoalName(Goal.Currency)));
        return list;
    }

    List<(Goal Goal, string Text)> OwnGoalsFor(Game game, ActionRef? a)
    {
        var list = new List<(Goal Goal, string Text)>();
        if (a == null) return list;
        // A planned "until you observe" step keeps its goal while edited (it can't be made by hand).
        if (EditingStep is { Goal: Goal.Observed } obs && obs.Action.Target == a.Target)
            list.Add((Goal.Observed, $"我观测到{obs.ItemName}"));
        if (_do.IsSlayer)
        {
            list.Add((Goal.Times, "完成这么多任务"));
            list.Add((Goal.Level, "技能达到"));
            list.Add((Goal.Minutes, "经过一段时间"));
            return list;
        }
        if (_do.IsTech)
        {
            list.Add((Goal.Technique, "技巧达到"));
            list.Add((Goal.Level, "技能达到"));
            list.Add((Goal.Minutes, "经过一段时间"));
            return list;
        }
        if (_do.IsMastery)
        {
            list.Add((Goal.MasteryRank, "达到精通等级"));
            list.Add((Goal.Minutes, "经过一段时间"));
            return list;
        }
        if (_do.IsBest)
        {
            if (_do.IsGold) list.Add((Goal.Gold, "我拥有这么多金币"));
            if (!_do.IsAny) list.Add((Goal.Level, "技能达到"));
            list.Add((Goal.Minutes, "经过一段时间"));
            return list;
        }
        if (Catalog.Outputs(game, a).Count > 0)
        {
            list.Add((Goal.BankCount, "仓库中拥有"));
            list.Add((Goal.MoreItems, "获得"));
        }
        list.Add((Goal.Level, "技能达到"));
        // An agility course: the technique its paths train (Evade trains Evading).
        if (Finesse.CourseTechniques(game, a).Count > 0) list.Add((Goal.Technique, "技巧达到"));
        // Hunting an animal: its own journal level.
        if (Hunting.Animal(game, a) != null) list.Add((Goal.JournalLevel, "日志达到"));
        // Studying a constellation: its knowledge, or enough of it for the next minor node.
        if (Queue.Constellation(game, a) != null)
        {
            list.Add((Goal.MinorNodes, "可解锁次级节点"));
            list.Add((Goal.Knowledge, "知识达到"));
        }
        list.Add((Goal.Times, Step.TimesGoalLabel(IsDungeon(game, a), Gear.IsCombat(game, a.Entity))));
        list.Add((Goal.Minutes, "经过一段时间"));
        if (IsDungeon(game, a)) list.Add((Goal.UntilStops, "本轮地牢结束"));
        else if (Catalog.NeedsInput(game, a)) list.Add((Goal.UntilStops, "材料耗尽"));
        return list;
    }

    void FillGoals(Game game, Goal? want = null)
    {
        Goal? keep = want ?? (_goal.ItemCount > 0 ? SelectedGoal : null);
        var goals = GoalsFor(game, _do.Selected);
        _goal.Clear();
        foreach (var (g, text) in goals) _goal.AddItem(text, (int)g);
        if (_goal.ItemCount == 0) return;
        // Editing a step with a goal its action isn't offered (from a pasted code): it keeps it.
        if (_loading && want is Goal own && _goal.GetItemIndex((int)own) < 0) _goal.AddItem(GoalName(own), (int)own);
        if (keep is Goal k && _goal.GetItemIndex((int)k) >= 0) SelectGoal(k);
        else _goal.Select(0);
    }

    void OnActionPicked()
    {
        Game? game = KitGame.Current;
        if (game != null && !_do.IsBank) FillGoals(game, _do.IsTech ? Goal.Technique : _do.IsBest ? Goal.Level : null);
        if (game != null) ActionChanged(game);
        RefreshTargets();
        DropRepeats();
        Suggest();
    }

    /// <summary>Fills the target picker and shows only the fields the goal uses, in an order that reads as a sentence.</summary>
    void RefreshTargets(string? select = null)
    {
        // Sell and Open from bank read "sell/open [item] keep [n]".
        bool sell = _do.IsBank;
        Goal g = SelectedGoal;
        Game? game = KitGame.Current;
        ActionRef? a = _do.Selected;

        // "Only N left" starts from what the action uses; when it uses nothing, the item is yours to choose.
        _target.AutoSelect = sell || g != Goal.ItemLeft;
        string? leftWas = _leftFor;
        _leftFor = !sell && g == Goal.ItemLeft && a != null ? ActionKey(a) : null;

        _goal.Visible = !sell && _goal.ItemCount > 0;
        _untilLabel.Text = _do.IsOpen ? "打开" : _do.IsBury ? "埋葬" : sell ? "出售" : "直到";
        _keep.Visible = sell;
        _keep.Text = _do.IsBury ? "直到" : "保留";
        bool timed = !sell && g == Goal.Minutes;
        _amount.Visible = !timed && (sell || g is not (Goal.UntilStops or Goal.Observed or Goal.MasteryRank));
        _hours.Visible = _minutes.Visible = timed;
        bool courseTech = !sell && g == Goal.Technique && !_do.IsTech;
        _target.Visible = sell || g is Goal.BankCount or Goal.MoreItems or Goal.Level or Goal.MasteryRank or Goal.ItemLeft or Goal.Currency || courseTech;
        string unit = _do.IsBury ? "点" : sell ? "" : g switch { Goal.Minutes => "分钟", Goal.Times => Step.TimesUnit(_do.IsSlayer, a != null && game != null && IsDungeon(game, a)), Goal.Gold => "金币", Goal.Knowledge => "点", _ => "" };
        _amount.Format = Kit.SpinText(g is Goal.Level or Goal.Technique or Goal.JournalLevel && !sell ? "等级" : "", unit);
        // Room for the number beside a long unit ("12,500 points", "400 knowledge").
        _amount.CustomMinimumSize = new Vector2(unit.Length > 5 ? 200 : 130, 0);
        // "sell [item] keep [n]", "a skill reaches [skill] [level n]", "a technique reaches [technique] [level n]", "the bank holds [n] [item]"
        bool targetFirst = sell || g is Goal.Level or Goal.MasteryRank || courseTech;
        _goalRow.MoveChild(_target.Button, targetFirst ? 2 : 6);

        if (game != null && sell)
        {
            string? cur = select ?? _target.SelectedId;
            _target.Placeholder = _do.IsOpen ? "在仓库中选择宝箱或卡包" : _do.IsBury ? "在仓库中选择骨头" : "在仓库中选择物品";
            _target.SetItems(_do.IsBury ? BonePicks(game) : BankPicks(game, _do.IsOpen), _do.IsBury ? cur ?? PrayerCare.AnyBones : cur);
        }
        else if (game != null && a != null && g == Goal.Level)
        {
            string? cur = select ?? _target.SelectedId;
            var skills = Catalog.LevelSkills(game, a.Entity)
                .Select(e => new PickItem(e.Id, e.DisplayName.ToString(), e.Icon, Note: $"等级 {Queue.Level(game, e.Id)}")).ToList();
            _target.Placeholder = "选择技能";
            _target.SetItems(skills, skills.Any(x => x.Id == cur) ? cur : skills.FirstOrDefault()?.Id);
            _target.Disabled = skills.Count <= 1;
        }
        else if (game != null && a != null && g == Goal.MasteryRank && Mastery.Guild(game, a.Entity) is { } guild)
        {
            // The ranks still to reach, with the points each needs.
            string? cur = select ?? _target.SelectedId;
            var ranks = Mastery.Ranks(guild).Where(r => guild.GetPointsForRank(r) > guild.CurrentPoints)
                .Select(r => new PickItem(r.Id, r.DisplayName.ToString(), null, Note: $"{guild.GetPointsForRank(r):N0} 分")).ToList();
            _target.Placeholder = ranks.Count == 0 ? "已达最高等级" : "选择等级";
            _target.SetItems(ranks, ranks.Any(x => x.Id == cur) ? cur : ranks.FirstOrDefault()?.Id);
        }
        else if (game != null && a != null && courseTech)
        {
            string? cur = select ?? _target.SelectedId;
            var techs = Finesse.CourseTechniques(game, a)
                .Select(t => new PickItem(t.Technique.Id, t.Technique.DisplayName.ToString(), t.Technique.Icon, Note: $"等级 {t.Experience.Level}")).ToList();
            _target.Placeholder = "选择技巧";
            _target.SetItems(techs, techs.Any(x => x.Id == cur) ? cur : techs.FirstOrDefault()?.Id);
        }
        else if (game != null && a != null && g is Goal.BankCount or Goal.MoreItems)
        {
            string? cur = select ?? _target.SelectedId;
            var picks = Catalog.Outputs(game, a)
                .Select(i => new PickItem(i.Id, i.DisplayName.ToString(), Catalog.ItemIcon(game, i.Id), Note: $"现有 {Queue.BankCount(game, i.Id):N0}")).ToList();
            // A step saved before this list existed may point at something else; keep it so editing does not lose it.
            // A new step starts from what the action makes instead of carrying over the last pick.
            if (cur != null && IsEdited(a!, cur) && picks.All(x => x.Id != cur) && Catalog.FindItem(game, cur) is { } old)
                picks.Add(new PickItem(old.Id, old.DisplayName.ToString(), old.Icon, true, "此动作不会产出"));
            _target.Placeholder = "选择它产出的物品";
            _target.SetItems(picks, picks.Any(x => x.Id == cur) ? cur : picks.FirstOrDefault()?.Id);
        }
        else if (game != null && a != null && g is Goal.ItemLeft or Goal.Currency)
        {
            string? cur = select ?? _target.SelectedId;
            _target.Placeholder = g == Goal.Currency ? "选择货币" : "选择物品";
            var picks = g == Goal.Currency ? CurrencyPicks(game!, gp: false) : LeftPicks(game!, a!);
            // Another action or goal than before: the last pick was about that one, so start from what this action uses.
            if (g == Goal.ItemLeft && select == null && leftWas != _leftFor && !IsEdited(a!, cur))
            {
                var used = LeftUsed(game!, a!);
                if (used.All(i => i.Id != cur)) cur = used.FirstOrDefault()?.Id;
            }
            if (IsEdited(a!, cur) && EditingStep!.Goal == g) Offer(game!, _target, picks, cur, EditingStep!.ItemName);
            else _target.SetItems(picks, cur);
        }
        if (!(g == Goal.Level && !sell)) _target.Disabled = false;

        bool combat = !sell && game != null && a != null && Gear.IsCombat(game, a.Entity);
        _gearRow.Visible = _combatNote.Visible = combat;
        _lightRow.Visible = combat && game != null && a != null && CombatSetup.LightNeeded(game, a) > 0;
        _prayerRow.Visible = combat;
        _foodRow.Visible = combat;
        bool belted = !sell && !combat && game != null && a != null && !_do.IsBest && Belts.HasToolbelt(game, a.Entity);
        _beltRow.Visible = belted;
        _goldRow.Visible = !sell && _do.IsGold;
        _fundRow.Visible = !sell && _do.IsBest && !_do.IsTech;
        _rewardRow.Visible = false;
        // Sacrificial Anvil, Astral Offerings: a choice for steps that don't count items; Most GP uses the anvil anyway.
        if (!sell && game != null && a != null && !_do.IsGold && !_do.IsTech && !_do.IsMastery && g is not (Goal.BankCount or Goal.MoreItems) && !OrCountsItems)
        {
            var mode = _do.IsBest ? RewardModes.OfSkill(game, a.Entity) : RewardModes.Unlocked(game, a);
            if (mode != null && mode.UnlockRequirements.AreMet)
            {
                _rewardRow.Visible = true;
                _reward.Text = $"使用{RewardModes.Name(mode)}{(_do.IsBest ? " where it applies" : "")}";
                _rewardHint.Text = RewardModes.What(mode);
            }
        }
        if (belted) FillBelt(a!.Entity, _belt.ItemCount > 0 ? SelectedBelt : "");
        if (combat)
        {
            FillGear(game!, _gear.ItemCount > 0 ? SelectedGear : Gear.SkillDefault);
            FillWeapons(game!, _weapon.ItemCount > 0 ? SelectedWeapon : "");
            FillStances(game!, _stance.ItemCount > 0 ? SelectedStance : "");
            FillLight(game!, SelectedLight);
            UpdateCombatNote(game!);
        }

        RefreshMore(game);

        _add.Text = _editing >= 0 ? "保存更改" : "添加步骤";
        _cancelEdit.Visible = _editing >= 0;
        if (_where is not null) _where.Visible = _editing < 0;

        ActionRef? now = game == null ? null : Starter.Current(game);
        _now.Text = game == null ? "载入角色后才能选择动作。" : "当前正在做：" + (now?.Label ?? "无");
        UpdateSummary();
    }

    /// <summary>Starts the amount from where you are now. Skipped while a step is being loaded for editing.</summary>
    void Suggest()
    {
        Game? game = KitGame.Current;
        if (_loading || game == null) { UpdateSummary(); return; }
        Goal g = SelectedGoal;
        string? id = _target.SelectedId;
        if (_do.IsBury) { SetAmount(1, 10_000_000, (int)Math.Min(10_000_000, PrayerCare.Points(game) + 500)); return; }
        if (_do.IsBank) { SetAmount(0, 10_000_000, 0); return; }
        switch (g)
        {
            case Goal.Level or Goal.BankCount or Goal.ItemLeft or Goal.Currency when id == null: UpdateSummary(); break;
            case Goal.Level or Goal.BankCount or Goal.MoreItems or Goal.Times or Goal.Minutes or Goal.Gold or Goal.JournalLevel or Goal.ItemLeft or Goal.Currency:
                var (min, max, value) = AmountFor(game, g, id);
                SetAmount(min, max, value);
                break;
            case Goal.Technique when (_do.SelectedTech ?? (id != null ? Finesse.Technique(game, id) : null)) is { } tech:
                int tl = tech.Experience.Level, tc = tech.Experience.LevelCap;
                SetAmount(Math.Min(tl + 1, tc), tc, Math.Min(tl + 1, tc));
                break;
            case Goal.MinorNodes when _do.Selected is ActionRef sa && Queue.Constellation(game, sa) is { } con:
                int nodes = con.Constellation.MinorNodeUnlockKnowledge.Count;
                SetAmount(1, Math.Max(1, nodes), Math.Min(con.AvailableMinorNodeCount + 1, Math.Max(1, nodes)));
                break;
            case Goal.Knowledge when _do.Selected is ActionRef ka && Queue.Constellation(game, ka) is { } kc:
                // The knowledge that opens the next minor node, or a little more than now past the last one.
                int next = Queue.NodeKnowledge(kc.Constellation, kc.AvailableMinorNodeCount + 1);
                SetAmount(1, 100_000_000, next > 0 ? next : Math.Ceiling(kc.Knowledge) + 1000);
                break;
            default: UpdateSummary(); break;
        }
    }

    /// <summary>A goal's lowest and highest amount and where to start it, from where you are now.</summary>
    (double Min, double Max, double Value) AmountFor(Game game, Goal g, string? id)
    {
        switch (g)
        {
            case Goal.Level when id != null:
                int cur = Queue.Level(game, id), cap = Queue.LevelCap(game, id);
                return (Math.Min(cur + 1, cap), cap, Math.Min(cur + 1, cap));
            case Goal.BankCount when id != null: return (1, 10_000_000, Queue.BankCount(game, id) + 100);
            case Goal.Times when _do.IsSlayer: return (1, 10_000, 5);
            case Goal.Times when _do.Selected is ActionRef run && IsDungeon(game, run): return (1, 10_000_000, 10);
            case Goal.Minutes: return (1, 100_000, 60);
            case Goal.Gold: return (1, 2_000_000_000, Math.Min(2_000_000_000, ShopSource.Gp(game) + 100_000));
            case Goal.Currency when id != null: return (1, 2_000_000_000, Math.Min(2_000_000_000, Money.Have(game, id) + 100));
            // Never more than there is: that would be met at once.
            case Goal.ItemLeft when id != null: return (0, 10_000_000, Math.Min(100, Queue.Owned(game, id) / 2));
            case Goal.JournalLevel when _do.Selected is ActionRef ja && Hunting.Animal(game, ja) is { } jan:
                int jl = jan.JournalEntry.Experience.Level, jc = jan.JournalEntry.Experience.LevelCap;
                return (Math.Min(jl + 1, jc), jc, Math.Min(jl + 1, jc));
            default: return (1, 10_000_000, 100);
        }
    }

    void SyncTimeFromAmount()
    {
        if (_syncingTime) return;
        _syncingTime = true;
        int total = (int)_amount.Value;
        _hours.Value = total / 60;
        _minutes.Value = total % 60;
        _syncingTime = false;
    }

    void SyncAmountFromTime()
    {
        if (_syncingTime) return;
        _syncingTime = true;
        _amount.Value = (int)_hours.Value * 60 + (int)_minutes.Value;
        _syncingTime = false;
        SyncTimeFromAmount();   // 0 h 0 min goes back up to the 1 minute minimum
        UpdateSummary();
    }

    void RaiseAmountToMin()
    {
        if (_amount.Value < _amount.MinValue) _amount.Value = _amount.MinValue;
    }

    /// <summary>The goal amount, never under the box's minimum (it can be while you're still typing).</summary>
    int AmountValue() => (int)Math.Max(_amount.Value, _amount.MinValue);

    void SetAmount(double min, double max, double value)
    {
        _amount.MinValue = min;
        _amount.MaxValue = max;
        _amount.Value = Math.Clamp(value, min, max);
        UpdateSummary();
    }

    /// <summary>Bones in the bank that give prayer points, after "Any bones" (the cheapest per point first).</summary>
    static List<PickItem> BonePicks(Game game)
    {
        var bones = PrayerCare.Bones(game);
        var list = new List<PickItem> { new(PrayerCare.AnyBones, "任意骨头，优先每点最便宜的", null,
            Note: $"仓库中共有 {bones.Sum(b => b.Have * b.PointsEach):N0} 点") };
        list.AddRange(bones.Select(b => new PickItem(b.Item.Id, b.Item.DisplayName.ToString(), b.Item.Icon,
            Note: $"拥有 {b.Have:N0} 个，每个 {b.PointsEach:N0} 点")));
        return list;
    }

    /// <summary>Bank stacks to sell, or with openable only the chests and packs.</summary>
    List<PickItem> BankPicks(Game game, bool openable = false)
    {
        var list = new List<PickItem>();
        ActionComponent? any = Catalog.AnyAction(game);
        if (any == null) return list;
        foreach (var st in any.Inventory.Stacks)
        {
            if (st.Quantity <= 0 || (openable && !Starter.Openable(st.Item))) continue;
            int n = any.Inventory.GetQuantity(st.Item);
            list.Add(new PickItem(st.Item.Id, st.Item.DisplayName.ToString(), st.Item.Icon, st.IsLocked,
                st.IsLocked ? (openable ? "已锁定，不会打开" : "已锁定，不会出售") : $"现有 {n:N0}"));
        }
        return list.DistinctBy(x => x.Id).OrderBy(x => x.Text).ToList();
    }

    /// <summary>Says in plain words what the step will do, and anything that will stop it working.</summary>
    void UpdateSummary()
    {
        if (_summary is null || _gearRow is null) return;   // still building the window
        Game? game = KitGame.Current;
        _incomplete = null;
        Step? s = game == null ? null : BuildStep();
        _addOpens = null;
        _addBlocked = false;
        _add.Disabled = s == null;
        _add.Text = _editing >= 0 ? "保存更改" : "添加步骤";
        if (game == null) { _summary.Text = ""; return; }
        if (s == null)
        {
            _summary.Text = _incomplete ?? (_do.IsOpen ? "选择要打开的宝箱或卡包。" : _do.IsBury ? "选择要埋葬的骨头。" : _do.IsSell ? "选择要出售的物品。" : _do.Selected == null ? "选择要执行的动作。" : "请选择" + (SelectedGoal == Goal.Level ? "技能。" : SelectedGoal == Goal.Technique ? "技巧。" : SelectedGoal == Goal.Currency ? "货币。" : "物品。"));
            _summary.AddThemeColorOverride("font_color", Kit.Dim);
            return;
        }
        var warn = new List<string>();
        string text = $"{Queue.Label(s)}，{s.GoalText()}";
        if (!s.IsSell && !s.IsOpen && !s.IsBury && !s.IsBest && Finesse.RateNote(game, s.Action) is { Length: > 0 } rate) text += $"（{rate}）";
        if (s.IsBury)
        {
            long have = PrayerCare.Points(game);
            var keep = PrayerCare.Needed(game, _queue.State.Steps);
            long inBones = s.Item == PrayerCare.AnyBones ? PrayerCare.PointsInBones(game, keep)
                : PrayerCare.Bones(game, keep).Where(b => b.Item.Id == s.Item).Sum(b => b.Have * b.PointsEach);
            text = have >= s.Amount ? $"你已有 {have:N0} 祝祭点，因此不会埋葬任何东西。"
                : $"从仓库中埋葬 {(s.Item == PrayerCare.AnyBones ? "骨头（优先每点最便宜的）" : s.ItemName)}，直到拥有 {s.Amount:N0} 祝祭点（你目前有 {have:N0}）。绝不动用被锁定的堆叠或队列中步骤需要的骨头。";
            if (have < s.Amount && have + inBones < s.Amount) warn.Add($"仓库中的骨头可提供 {inBones:N0} 点，还差 {s.Amount - have - inBones:N0} 点，因此该步骤将被跳过。");
        }
        else if (s.IsOpen)
        {
            int have = Queue.BankCount(game, s.Item);
            text = $"运行时会打开 {Math.Max(0, have - s.Amount):N0} 个{s.ItemName}" + (s.Amount > 0 ? $"，保留 {s.Amount:N0} 个" : "")
                + "，库存不足则打开现有的。仓库满时停止。";
            if (_target.Selected?.Dim == true) warn.Add("该仓库堆叠已锁定，不会打开任何东西。");
        }
        else if (s.IsSell)
        {
            int have = Queue.BankCount(game, s.Item);
            text = $"现在出售 {Math.Max(0, have - s.Amount):N0} 个{s.ItemName}，保留 {Math.Min(have, s.Amount):N0} 个。";
            if (_target.Selected?.Dim == true) warn.Add("该仓库堆叠已锁定，不会出售任何东西。");
        }
        else
        {
            var belt = _do.Selected is ActionRef sel ? Toolbelt.Missing(game, sel) : new List<Toolbelt.Need>();
            foreach (var n in belt)
            {
                string what = $"{n.Skill}工具带中的{n.Condition.Item.DisplayName}";
                if (n.Have > 0) text += $"。会先放入{what}（你有 {n.Have:N0}）";
                else warn.Add($"需要{what}，但仓库里没有：请先准备一个。");
            }
            if (_do.Selected is ActionRef need && _queue.SetOf(s) is not null)
            {
                var keep = Toolbelt.Needs(game, need).Where(nb => nb.IsMet).ToList();
                if (keep.Count > 0)
                    text += $"。需要{keep[0].Component.Entity.DisplayName}工具带中的{string.Join(", ", keep.Select(nb => nb.Item.DisplayName.ToString()))}：戴上套装后它们会被放回，因此套装无法将其取下";
            }
            // Locked only by a toolbelt item the step will put in place is not really locked.
            bool lockedByBeltOnly = belt.Count > 0 && belt.All(n => n.Have > 0) && _do.SelectedChoice?.Key is object key && Toolbelt.OnlyBelt(key);
            if (s.IsGold)
            {
                text += "。会挑选每小时金币最多的动作" + s.Funding switch
                {
                    Funding.None => "（只限不从仓库取用任何东西的动作）",
                    Funding.Self => "（计入采集材料的时间，且会先自行采集，绝不动用你仓库里的这些材料）",
                    Funding.BankThenSelf => "先使用仓库中的材料（按出售价计），用完再采集更多（计入时间）",
                    _ => "（只限用仓库现有材料能做的动作）",
                } + "，并随等级提升而切换" + (s.SellOutput ? "；产出后立即出售" : "；保留产出（可用「货舱」出售或手动出售）");
                if (RewardModes.AnvilUnlocked(game, s.Action.Entity)) text += "；锻造会使用献祭砧台（直接获得金币，略多于出售）";
                if (PlanData.Get(_queue.Folder, _queue.Log) == null) warn.Add("规划器的数据尚未载入，因此无法按金币为动作排名。");
            }
            else if (s.IsBest && !s.IsTech && !s.IsMastery && s.Funding == Funding.Bank)
                text += "。只包含仓库备齐材料的动作";
            else if (s.IsBest && !s.IsTech && !s.IsMastery && s.Funding != Funding.Bank)
            {
                text += s.Funding == Funding.None ? "。只包含不使用仓库任何东西的动作"
                    : s.Funding == Funding.BankThenSelf ? "。先使用仓库中的材料，用完再采集更多；按每小时经验排名，并计入采集时间"
                      + (_queue.State.SelfBuys ? "；对于没有技能能制作的东西会从商店购买" : "")
                    : "。按每小时经验排名，计入采集材料的时间，且会先自行采集，绝不动用你仓库里的这些材料"
                      + (_queue.State.SelfBuys ? "；对于没有技能能制作的东西会从商店购买" : "");
                if (PlanData.Get(_queue.Folder, _queue.Log) == null) warn.Add("规划器的数据尚未载入，因此无法为动作排名。");
            }
            if (s.IsBest && !s.IsTech && !s.IsMastery) text += TopPicks(game, s);
            if (s.UseRewardMode) text += _do.IsBest ? "。会在适用处使用该技能的另一种模式（结束后恢复原状）" : "。" + _reward.Text.Split(':')[0] + "（结束后恢复原状）";
            else if (!s.IsGold && _do.Selected is ActionRef ra && RewardModes.For(game, ra, out var rr) is { } rm && rr?.CurrentRewardMode != null)
                text += s.CountsItems
                    ? $"。运行时关闭「{RewardModes.Name(rm)}」：它会消耗掉此步骤所要统计的物品"
                    : $"。运行时关闭「{RewardModes.Name(rm)}」（在上方勾选即可保留）";
            // Locked for you: never queued without what opens it. Steps before it in the queue count (a training
            // step to the level, a study step for the observation).
            if (EditingStep is { Group.Length: > 0 } ge)
                text += $"。属于分组「{ge.GroupName}」：动作与位置不可更改，只能修改数量、目标或装备";
            else if ((!s.IsBest || s.Action.Target == Starter.BestTarget) && !s.IsSlayer && !lockedByBeltOnly && Opener.IsShut(game, s.Action))
            {
                int at = _editing >= 0 ? _editing : InsertAt();
                string left = Opener.Uncovered(game, s.Action, _queue.State.Steps.Take(at));
                if (left.Length > 0)
                {
                    List<Step>? open = Opener.Steps(game, s.Action);
                    if (open is { Count: > 0 })
                    {
                        _addOpens = open;
                        _add.Text = (_editing >= 0 ? "保存" : "添加") + $"（含 {open.Count} 个用于解锁它的步骤）";
                        warn.Add($"已锁定：{left}。将先添加 {string.Join(", ", open.Select(o => $"{Queue.Label(o)} {o.GoalText()}"))}，再添加此步骤。");
                    }
                    else
                    {
                        _addBlocked = true;
                        _add.Disabled = true;
                        warn.Add($"已锁定：{left}。航线无法规划到达它的途径（任务，或你需要的某件物品），因此在解锁前无法添加。");
                    }
                }
            }
            if (s.Goal == Goal.Level && Queue.Level(game, s.Skill) >= s.Amount)
                warn.Add($"{s.SkillName}已经是 {Queue.Level(game, s.Skill)} 级，此步骤会被跳过。");
            if (s.Goal == Goal.BankCount && Queue.BankCount(game, s.Item) >= s.Amount)
                warn.Add($"仓库已有 {Queue.BankCount(game, s.Item):N0} 个{s.ItemName}，此步骤会被跳过。");
            foreach (StepGoal bank in s.Goals.Where(x => x.Goal == Goal.BankCount))
            {
                // Right behind the item it counts, as other goals can follow.
                string counted = $"仓库有 {bank.Amount:N0} 个{bank.ItemName}";
                int after = text.IndexOf(counted, StringComparison.Ordinal);
                if (after >= 0) text = text.Insert(after + counted.Length, $"（现有 {Queue.BankCount(game, bank.Item):N0}）");
            }
            if (PlanData.Loaded is { } sd && Queue.Shortfall(game, sd, s) is { Count: > 0 } sf)
                warn.Add($"仓库里的{string.Join(" 或 ", sf.Select(x => x.Name))}不足以完成全部（需要 {string.Join(", ", sf.Select(x => $"{x.Need:N0} 个{x.Name}，你有 {x.Have:N0} 个"))}），因此材料耗尽时步骤会停止。添加后右键单击它并选择「先制作所需材料」。");
            if (s.Goal == Goal.JournalLevel && Hunting.Animal(game, s.Action) is { } shunt)
            {
                var jx = shunt.JournalEntry.Experience;
                text += $"（日志当前 {jx.Level} 级）";
                double jrate = Hunting.JournalXpPerHour(game, shunt);
                if (jx.Level >= s.Amount) warn.Add($"它的日志已经是 {jx.Level} 级，此步骤会被跳过。");
                else if (jrate > 0)
                    text += $"。约需 {Duration(Math.Max(0, jx.Table.GetXpForLevel(Math.Min(s.Amount, jx.LevelCap)) - jx.Xp) / jrate)}（每小时 {jrate:N0} 日志经验）";
            }
            if (s.Goal == Goal.Technique && Finesse.Technique(game, s.Item) is { } stech && stech.Experience.Level >= s.Amount)
                warn.Add($"{s.ItemName}已经是 {stech.Experience.Level} 级，此步骤会被跳过。");
            if (s.Goal is Goal.Knowledge or Goal.MinorNodes && Queue.Constellation(game, s.Action) is { } scon)
            {
                int knowNeed = s.Goal == Goal.Knowledge ? s.Amount : Queue.NodeKnowledge(scon.Constellation, s.Amount);
                text += $"（现有 {scon.Knowledge:N0} 知识" + (s.Goal == Goal.MinorNodes && knowNeed > 0 ? $"，解锁次级节点 {s.Amount} 需要 {knowNeed:N0}" : "") + "）";
                if (knowNeed < 0) warn.Add($"{s.ItemName}共有 {scon.Constellation.MinorNodeUnlockKnowledge.Count} 个次级节点，此步骤会被跳过。");
                else if (scon.Knowledge >= knowNeed) warn.Add($"{s.ItemName}的知识已达该数量，此步骤会被跳过。");
                if (s.Goal == Goal.MinorNodes) text += "。次级节点需你在星象学页面自行解锁；达到条件后步骤即停止";
            }
            if (s.IsMastery && Mastery.Guild(game, s.Action.Entity) is { } mg)
            {
                // Points now and the time to the rank, the first few tasks it will do, and the ones that need the player.
                string mEnt = s.Action.Entity;
                text += $"（现有 {mg.CurrentPoints:N0} 分";
                if (s.Goal == Goal.MasteryRank)
                {
                    if (Mastery.HoursTo(game, mEnt, s.Item, s.Funding) is double mHours)
                    {
                        double mGather = Mastery.GatherTo(game, mEnt, s.Item, s.Funding);
                        if (mHours > 0) text += $"，任务大约还需 {Duration(mHours)}" + (mGather * 60 >= 1 ? $"，其中采集需 {Duration(mGather)}" : "");
                    }
                    else if (Mastery.ShortOf(game, mEnt, s.Item, s.Funding) is double mShort && mShort > 0)
                        text += $"；航线能估算的任务还差 {mShort:N0} 分，其余需你亲自完成或无法估算";
                }
                text += "）";
                text += s.Funding switch
                {
                    Funding.None => "。只包含其动作不从仓库取用任何东西的任务",
                    Funding.Self => "。会自行采集材料，绝不动用你仓库里的这些材料",
                    Funding.BankThenSelf => "。先使用仓库中的材料，用完再采集更多",
                    _ => "。只包含其动作所需材料仓库已备齐的任务",
                };
                var mPlan = Mastery.Plan(game, mEnt, s.Funding);
                if (mPlan.Count > 0)
                    text += "。优先做单位时间得分最高的：" + string.Join("，", mPlan.Take(3).Select((mp, mi) =>
                        $"{mi + 1}. {Mastery.Describe(mp.Task)}（{mp.Points} 分" + (Mastery.TimeText(mp) is { Length: > 0 } mTime ? ", " + mTime : "") + "）"));
                else warn.Add("按当前设置，没有航线能处理的开放任务。");
                if (_queue.State.MasteryTune && Catalog.Skills(game).FirstOrDefault(msk => msk.Id == mEnt)?.Actions.Any(mac => Mastery.FishSpot(game, mac.Ref) != null) == true)
                    text += "。会挑选有助于各任务的优先级鱼类与诱饵（结束后恢复原状）";
                if (_queue.State.HuntTune && Catalog.Skills(game).FirstOrDefault(msk => msk.Id == mEnt)?.Actions.Any(mac => Hunting.Animal(game, mac.Ref) != null) == true)
                    text += "。不使用陷阱或装上最佳陷阱，并为只统计诱饵捕获的任务启用诱饵（结束后恢复原状）";
                var mYours = Mastery.Yours(game, mEnt);
                if (mYours.Count > 0)
                    text += $"。需要你亲自完成的（{mYours.Count}）：" + string.Join("，", mYours.Take(4).Select(Mastery.YoursText))
                            + (mYours.Count > 4 ? $" 等另外 {mYours.Count - 4} 项" : "");
            }
            // Hunting one animal: how it will trap it, the chance, and about how many an hour.
            if (!s.IsBest && _do.Selected is ActionRef hRef && Hunting.Animal(game, hRef) is { } hAnimal)
            {
                if (Hunting.Best(game, hAnimal) is not { } hSet) warn.Add($"仓库里没有适合{hAnimal.Animal.DisplayName}的陷阱，且尚未解锁无陷阱方式：请先在制造中制作一些。");
                else
                {
                    double hPer = 1 / Math.Max(1e-9, Hunting.Pace(hAnimal, hSet.Chance).Hours);
                    string how = hSet.Trapless ? "无陷阱" : $"使用{hSet.Trap!.DisplayName}";
                    text += _queue.State.HuntTune
                        ? $"。狩猎方式：{how}（捕获概率 {hSet.Chance:P0}，每小时约 {hPer:N0} 只；结束后恢复原状）"
                        : $"。使用当前装着的陷阱，每小时约 {1 / Math.Max(1e-9, Hunting.Pace(hAnimal, hAnimal.Stats.TrappingSuccessChance.Value).Hours):N0} 只";
                }
            }
            if (_beltRow.Visible && _queue.SetOf(s) is BeltSet bset)
            {
                text += $"。会装上工具带套装「{bset.Name}」";
                var refills = bset.Slots.Where(b => b.Refill > 0).Select(b => $"{Catalog.FindItem(game, b.Item)?.DisplayName} 补满至 {b.Refill:N0}").ToList();
                if (refills.Count > 0) text += $"（用尽后补满：{string.Join(", ", refills)}）";
                if (!_queue.State.AutoGear) warn.Add("选项中的装备与工具带切换已关闭，因此不会装上该套装。");
            }
            if (_gearRow.Visible)
            {
                string? g = Gear.Wanted(game, _queue.State, s);
                if (!_queue.State.AutoGear) text += "。选项中的配装切换已关闭，装备保持不变";
                else if (g == null) text += "。装备保持不变";
                else
                {
                    Gear.Choice? c = Gear.Loadouts(game).FirstOrDefault(l => l.Id == g);
                    text += $"。会穿戴 {c?.Name ?? g}";
                    if (c is { Unlocked: false }) warn.Add($"配装「{c.Name}」已锁定，装备不会更换。");
                }
                if (_queue.State.AutoGear)
                {
                    if (s.Weapon == CombatSetup.Best) text += "，并使用你拥有的对此最佳武器与姿态";
                    else if (s.Weapon.Length > 0) text += $"，手持 {_weapon.GetItemText(_weapon.Selected)}";
                    if (s.Stance.Length > 0 && s.Weapon != CombatSetup.Best) text += $"，{_stance.GetItemText(_stance.Selected)}姿态";
                    if (s.Prayers == PrayerCare.Best) text += Messages.HasListener("chart.prayers") ? "，并使用海图找到的最佳祝祭" : "，并使用你风格最强的祝祭（安装海图以尝试全部）";
                    if (s.Food == "*heal") text += "，吃治疗量最大的"; else if (s.Food == "*cheap") text += "，吃每点生命值最便宜的食物"; else if (s.Food == "*best") text += Messages.HasListener("chart.food") ? "，吃海图找到的最佳食物" : "，食物保持现状（安装海图以获取最佳食物）";
                    if (s.Prayers == PrayerCare.None) text += "，不使用祝祭";
                }
            }
            DescribeMore(game, s, ref text, warn);
            text += ".";
        }
        if (s.IsErrand && s.OnlyIf.Count > 0)
        {
            text = text.TrimEnd('.');
            DescribeMore(game, s, ref text, warn);
            text += "。";
        }
        _summary.Text = warn.Count == 0 ? text : text + "  " + string.Join("  ", warn);
        _summary.AddThemeColorOverride("font_color", warn.Count == 0 ? Kit.Good : Kit.Gold);
    }

    Step? EditingStep => _editing >= 0 && _editing < _queue.State.Steps.Count ? _queue.State.Steps[_editing] : null;

    Step? BuildStep()
    {
        if (_do.IsBank)
        {
            PickItem? item = _target.Selected;
            if (item == null) return null;
            return WithMore(new Step
            {
                Action = _do.IsOpen
                    ? new ActionRef { Entity = Starter.OpenEntity, Label = $"从仓库打开：{item.Text}" }
                    : _do.IsBury ? new ActionRef { Entity = PrayerCare.Entity, Label = item.Id == PrayerCare.AnyBones ? "埋葬骨头" : $"埋葬{item.Text}" }
                    : new ActionRef { Entity = Starter.SellEntity, Label = $"从仓库出售：{item.Text}" },
                Goal = Goal.BankCount, Amount = AmountValue(), Item = item.Id, ItemName = item.Text,
            });
        }
        ActionRef? a = _do.Selected;
        if (a == null || _goal.ItemCount == 0) return null;
        bool fight = _gearRow.Visible;
        var s = new Step
        {
            Action = a, Goal = SelectedGoal, Amount = AmountValue(),
            Gear = fight ? SelectedGear : Gear.SkillDefault, Weapon = fight ? SelectedWeapon : "", Stance = fight ? SelectedStance : "", Light = fight && _lightRow.Visible ? SelectedLight : "", Prayers = fight ? SelectedPrayers : "", Food = fight ? SelectedFood : "",
            Belt = _beltRow.Visible ? SelectedBelt : "",
            SellOutput = !_goldRow.Visible || _sellOut.ButtonPressed,
            Funding = _fundRow.Visible ? (Funding)Math.Max(0, _funding.Selected) : Funding.Bank,
            UseRewardMode = _rewardRow.Visible && _reward.ButtonPressed,
        };
        if (s.Goal is Goal.Level or Goal.BankCount or Goal.MoreItems or Goal.MasteryRank or Goal.ItemLeft or Goal.Currency)
        {
            PickItem? t = _target.Selected;
            if (t == null) return null;
            if (s.Goal == Goal.Level) { s.Skill = t.Id; s.SkillName = t.Text; }
            else { s.Item = t.Id; s.ItemName = t.Text; }
        }
        if (s.Goal == Goal.Observed && EditingStep is { } was)
        {
            s.Item = was.Item;
            s.ItemName = was.ItemName;
            s.Opens = was.Opens;
            s.Amount = was.Amount;
        }
        if (s.Goal == Goal.Technique)
        {
            if (_do.SelectedTech is { } tech)
            {
                s.Item = tech.Technique.Id;
                s.ItemName = tech.Technique.DisplayName.ToString();
            }
            else if (_target.Selected is PickItem t)
            {
                s.Item = t.Id;
                s.ItemName = t.Text;
            }
            else return null;
        }
        if (s.Goal is Goal.Knowledge or Goal.MinorNodes)
        {
            if (KitGame.Current is not Game bg || Queue.Constellation(bg, a) is not { } con) return null;
            s.Item = a.Target;
            s.ItemName = con.Constellation.DisplayName.ToString();
        }
        return WithMore(s);
    }

    void AddStep()
    {
        // Check again against the queue as it is now: steps may have moved or finished since the line was written.
        var shown = (_addOpens?.Count ?? 0, _addBlocked);
        UpdateSummary();
        if ((_addOpens?.Count ?? 0, _addBlocked) != shown) return;   // the button and the line now say what it will do
        Step? s = BuildStep();
        if (s == null || _addBlocked) return;
        List<Step> opens = _addOpens?.Select(o => o.Copy()).ToList() ?? new();
        if (_editing >= 0 && _editing < _queue.State.Steps.Count)
        {
            int at = _editing;
            Step was = _queue.State.Steps[at];
            if (was.Group.Length > 0)
            {
                // In a group the action and its place stay; amounts, goal and gear can change.
                s.Action = was.Action;
                s.Group = was.Group;
                s.GroupName = was.GroupName;
                opens.Clear();
            }
            else if (opens.Count > 0) Queue.AsGroup(opens.Append(s), $"{Queue.Label(s)}，{s.GoalText()}");
            StopEditing();
            _queue.Replace(at, s);
            if (opens.Count > 0) _queue.Insert(at, opens);
            _selStep = s;
            return;
        }
        _lastGoal = s.First.Copy();
        int to = InsertAt();
        _queue.Insert(to, Queue.AsGroup(opens.Append(s), $"{Queue.Label(s)}，{s.GoalText()}"));
        _selStep = s;
        ClearMore();
        RefreshTargets();
    }

    void Edit(int i)
    {
        Game? game = KitGame.Current;
        if (game == null || i < 0 || i >= _queue.State.Steps.Count) return;
        Step s = _queue.State.Steps[i];
        if (s.IsShop) { _stepHint.Text = "商店步骤无法编辑：请移除它并重新规划该物品。"; return; }
        _stepHint.Text = "拖动行可重新排序，双击可编辑";
        _editing = i;
        _tabPinned = true;
        ShowTab(0);
        _loading = true;
        try
        {
            _do.Fill(game);
            _do.Show(s.Action);
            if (!s.IsSell && !s.IsOpen && !s.IsBury) FillGoals(game, s.Goal);
            LoadMore(s);
            FillGear(game, s.Gear);
            for (int p = 0; p < _prayers.ItemCount; p++) if (_prayers.GetItemMetadata(p).AsString() == s.Prayers) _prayers.Select(p);
            for (int p = 0; p < _food.ItemCount; p++) if (_food.GetItemMetadata(p).AsString() == s.Food) _food.Select(p);
            FillWeapons(game, s.Weapon);
            FillStances(game, s.Stance);
            FillLight(game, s.Light);
            if (!s.IsSell && !s.IsOpen && !s.IsBury) FillBelt(s.Action.Entity, s.Belt);
            _sellOut.ButtonPressed = s.SellOutput;
            _funding.Select((int)s.Funding);
            _reward.ButtonPressed = s.UseRewardMode;
            RefreshTargets(s.Goal == Goal.Level ? s.Skill : s.Item);
            _amount.MinValue = 0;
            _amount.MaxValue = Math.Max(10_000_000, s.Amount);   // a GP goal can be over 10 million
            _amount.Value = s.Amount;
        }
        finally { _loading = false; }
        RefreshTargets();
    }

    /// <summary>Where a new step goes: the end, after the selected step, or the top (Add a step's choice, or Plan's).</summary>
    int InsertAt(OptionButton? pick = null)
    {
        int n = _queue.State.Steps.Count;
        int at = (pick ?? _where).Selected switch
        {
            1 when _selectedGroup.Length > 0 => _queue.GroupRows(_selectedGroup).LastOrDefault(n - 1) + 1,
            1 when _selected >= 0 && _selected < n => _selected + 1,
            2 => 0,
            _ => n,
        };
        return Queue.Snap(_queue.State.Steps, at, up: false);   // never inside a group
    }

    void StopEditing()
    {
        _editing = -1;
        ClearMore();
        RefreshTargets();
    }

    // ---- plan an item ----

    void FillPlanItems()
    {
        Game? game = KitGame.Current;
        PlanData? data = PlanData.Get(_queue.Folder, _queue.Log);
        if (game == null) return;
        if (data == null) { _planNote.Text = $"规划器数据：{PlanData.State}。数据来自 {PlanData.Url}，并会保留供离线使用。"; return; }
        // Every item: made by a skill, dropped by a monster, from Farming or Ranching, or (dimmed) none of those.
        var makeable = new HashSet<string>(data.Rates.SelectMany(r => r.Out.Select(o => o.Item)));
        // Short id to the game's id, once (it searched every item for every item).
        var fullOf = Catalog.Items(game).GroupBy(i => Catalog.Local(i.Id)).ToDictionary(g => g.Key, g => g.First().Id);
        var picks = data.Items.OrderBy(kv => kv.Value)
            .Select(kv =>
            {
                string? full = fullOf.TryGetValue(kv.Key, out string? f) ? f : null;
                string? note = makeable.Contains(kv.Key) ? null
                    : Catalog.MonsterFor(game, kv.Key) != null ? "怪物掉落"
                    : full != null && Catalog.PassiveSource(game, full) is string p ? p.Replace("the ", "")
                    : "仅来自任务、商店或宝箱";
                return new PickItem(kv.Key, kv.Value, full == null ? null : Catalog.ItemIcon(game, full), note == "仅来自任务、商店或宝箱", note ?? "");
            }).ToList();
        _planItem.SetItems(picks);
        MakePlan();
    }

    void MakePlan()
    {
        _planTable.Clear();
        _plan = new();
        _planAdd.Disabled = true;
        _planAdd.Text = "把这些步骤添加到队列";
        _planTotal.Text = _planKey.Text = "";
        _planNote.AddThemeColorOverride("font_color", Kit.Dim);
        Game? game = KitGame.Current;
        PlanData? data = PlanData.Get(_queue.Folder, _queue.Log);
        if (game == null || data == null || _planItem.SelectedId == null)
        {
            TreeItem empty = _planTable.CreateItem(_planTable.CreateItem());
            empty.SetText(0, game == null ? "载入角色后才能规划。"
                : data == null ? "规划器的数据仍在载入。它每天下载一次，请稍后再试。"
                : "在上方选择一个物品，查看获取它的全部步骤（材料在前）。");
            empty.SetCustomColor(0, Kit.Dim);
            for (int c = 0; c < 4; c++) empty.SetSelectable(c, false);
            if (data != null) _planNote.Text = "";
            _toolsLink.Visible = false;
            _planKey.Visible = false;
            return;
        }

        _planner = new Planner(data, game, selfFunded: _planFrom.Selected == 1, avoid: _queue.State.PlanAvoid);
        bool more = _planMode.Selected == 0;
        int amount = (int)_planAmount.Value;
        _plan = _planner.Plan(_planItem.SelectedId, amount, more);
        _planner.ResolveIds(_plan);
        List<Step> steps = _planner.ToSteps(_plan);

        TreeItem root = _planTable.CreateItem();
        double hours = 0;
        int n = 0;
        bool bring = false, passive = false, shopProblem = false;
        foreach (Step train in steps.Where(s => s.IsBest && s.Goal == Goal.Level))
        {
            TreeItem row = _planTable.CreateItem(root);
            row.SetText(0, $"{++n}. {train.Action.Label} 直到 {train.Amount} 级");
            row.SetIcon(0, Kit.Icon(Catalog.ActionIcon(game, train.Action)));
            row.SetText(1, "（先升级）");
            row.SetCustomColor(0, Kit.Link);
        }
        foreach (Step watch in steps.Where(s => s.Goal == Goal.Observed))
        {
            TreeItem row = _planTable.CreateItem(root);
            row.SetText(0, $"{++n}. {watch.Action.Label} 直到观测到{watch.ItemName}");
            row.SetIcon(0, Kit.Icon(Catalog.ActionIcon(game, watch.Action)));
            row.SetText(1, watch.Opens != null ? $"（解锁{watch.Opens.Label}）" : "");
            row.SetText(3, "看运气");
            row.SetTooltipText(0, "观测是在你研究星座时随机出现的。看到它之后步骤即结束。");
            row.SetCustomColor(0, Kit.Link);
        }
        foreach (PlanLine l in _plan)
        {
            TreeItem row = _planTable.CreateItem(root);
            if (l.Box.Length > 0)
            {
                row.SetText(0, $"{++n}. 从仓库打开{l.BoxName}");
                row.SetIcon(0, Kit.Icon(Catalog.ItemIcon(game, l.Box)));
                row.SetText(1, $"{l.Target:N0} 个{l.ItemName}");
                row.SetText(2, l.Have.ToString("N0"));
                row.SetText(3, "立即");
                continue;
            }
            if (l.Gold || l.Shop.Length > 0)
            {
                // Earn GP for the shop, then buy: both are queue steps.
                row.SetText(0, l.Gold ? $"{++n}. 最多金币：任意技能（为商店赚取）" : $"{++n}. {l.Action!.Label}（{l.Cost}）");
                row.SetIcon(0, Kit.Icon(l.Gold ? null : Catalog.ItemIcon(game, Planner.FullIdOf(l))));
                row.SetText(1, l.Gold ? $"{l.Target:N0} 金币" : $"{l.Target:N0} 个{l.ItemName}");
                row.SetText(2, l.Have.ToString("N0"));
                row.SetText(3, l.Gold ? (l.Have >= l.Target ? "就绪" : "直到拥有") : "立即");
                if (l.Problem.Length > 0) { for (int c = 0; c < 4; c++) row.SetCustomColor(c, Kit.Gold); row.SetTooltipText(0, l.Problem); shopProblem = true; }
                continue;
            }
            string? from = l.Rate == null && !l.Drop ? Catalog.PassiveSource(game, l.Item) : null;
            if (l.Rate == null && from == null && !l.Drop) bring = true;
            if (from != null) passive = true;
            string what = from != null ? $"来自{from}（被动）：{l.ItemName}"
                : l.Drop && l.Action != null ? $"{++n}. {l.Action.Label}（掉落）"
                : l.Rate == null ? $"请自备{l.ItemName}" + (l.Problem.Contains("避免") || l.Problem.StartsWith("尚未解锁") ? $"（{l.Problem}）" : "") : $"{++n}. {l.Rate.Skill}：{l.Rate.Name}";
            row.SetText(0, l.Rate != null && l.Unlock is { Count: > 0 } ? $"{what}（打开后）"
                : l.Rate != null && l.LevelNeeded > 0 ? $"{what}（练到 {l.LevelNeeded} 级后）" : what);
            if (l.Problem.Length > 0) row.SetTooltipText(0, l.Problem);
            if (l.Action != null) row.SetIcon(0, Kit.Icon(Catalog.ActionIcon(game, l.Action)));
            else if (l.Rate == null) row.SetIcon(0, Kit.Icon(Catalog.ItemIcon(game, l.Item)));
            row.SetText(1, $"{l.Target:N0} 个{l.ItemName}");
            row.SetText(2, l.Have.ToString("N0"));
            row.SetText(3, from != null ? (l.Have >= l.Target ? "就绪" : "游玩期间") : l.Drop ? "看运气" : l.Rate == null ? "" : Duration(l.Hours));
            if (from != null) for (int c = 0; c < 4; c++) row.SetCustomColor(c, Kit.Link);
            else if (l.Drop) { if (l.Problem.Length > 0) for (int c = 0; c < 4; c++) row.SetCustomColor(c, Kit.Gold); }
            else if (l.Rate == null || (l.Action == null && l.LevelNeeded == 0)) for (int c = 0; c < 4; c++) row.SetCustomColor(c, Kit.Gold);
            hours += l.Hours;
        }
        string mode = more ? $"再获得 {amount:N0} 个" : $"总共拥有 {amount:N0} 个";
        _planTotal.Text = _plan.Count == 0
            ? "你已经拥有足够的数量。"
            : $"{mode}：{steps.Count} 个步骤，约 {Duration(hours)} 的动作"
              + (steps.Any(x => x.IsBest && x.Goal == Goal.Level) ? "，外加先升级" : "")
              + (steps.Any(x => x.Goal == Goal.Observed) ? "，外加研究星象学直到观测出现" : "") + "。";
        var key = new List<string>();
        if (passive) key.Add("蓝色：游玩期间由农务、畜牧或磨坊产出；不是队列步骤。");
        if (bring) key.Add("黄色：没有动作能制作它，请自备。");
        if (shopProblem) key.Add("黄色商店行：暂时无法购买；悬停可查看原因。");
        foreach (PlanLine b in _plan.Where(x => x.PerBatch > 0))
            key.Add($"{b.Rate!.Skill}每次整批制作：一批酿好后，其 {b.Rate.Batch} 瓶都值得装满，因此{b.ItemName}会按每批 {b.PerBatch:N0} 个来规划（按没有双倍产出的一批计）。");
        if (_planFrom.Selected == 1) key.Add("全部采集；你的仓库库存保持不变。");
        _planKey.Text = string.Join("  ", key);
        _planKey.Visible = key.Count > 0;
        bool baseRates = !PlanData.Source.StartsWith("星盘工具");
        _planNote.Text = LiveRates.Count == 0
            ? $"正在使用{PlanData.Source}。" + (baseRates ? "如需使用你自己的速率，请运行星盘工具桌面应用：" : "")
            : $"正在使用你自己的速率（{LiveRates.Skills}，来自游戏）；其他技能使用{PlanData.Source}。"
              + (baseRates ? "如需在那里也使用你自己的速率，请运行星盘工具桌面应用：" : "");
        _toolsLink.Visible = baseRates;
        _planAdd.Disabled = steps.Count == 0;
        if (steps.Count > 0) _planAdd.Text = $"将 {steps.Count} 个步骤添加到队列";
    }

    const string ToolsPage = "https://github.com/Astrolabe-Melvor/tools/releases/latest";

    internal static string Duration(double h) =>
        double.IsInfinity(h) || double.IsNaN(h) ? "？" : h < 1.0 / 60 ? "< 1 分钟" : h < 1 ? $"{Math.Round(h * 60)} 分钟" : h < 48 ? $"{(int)Math.Round(h * 60) / 60} 小时 {(int)Math.Round(h * 60) % 60} 分钟" : $"{h / 24:0.#} 天";

    void AddPlan()
    {
        if (_planner == null) return;
        var steps = _planner.ToSteps(_plan);
        if (steps.Count == 0) return;
        int to = InsertAt(_planWhere);
        string item = _planItem.Selected?.Text ?? "该物品";
        _queue.Insert(to, Queue.AsGroup(steps, (_planMode.Selected == 0 ? $"再获得 {(int)_planAmount.Value:N0} 个" : $"总共拥有 {(int)_planAmount.Value:N0} 个") + item));
        _selStep = steps[^1];
        _planNote.Text = $"已将 {steps.Count} 个步骤添加到队列。";
        _toolsLink.Visible = false;
        _planNote.AddThemeColorOverride("font_color", Kit.Good);
    }

    // ---- saved and shared ----

    // ---- history and options ----

    IEnumerable<HistoryEntry> ShownHistory() =>
        Enumerable.Reverse(_queue.History).Where(e => _historyShow.Selected != 1 || _queue.Flagged(e));

    void RefreshHistory(bool force = false)
    {
        var shown = (_queue.History.Count, _queue.History.Count > 0 ? _queue.History[^1].Time : default, _historyShow.Selected);
        if (!force && shown == _historyShown && _history.GetRoot() != null) return;   // nothing new: keep the scroll
        // Only new lines since the last look (the usual case while the queue runs): put them in at the top of the list
        // instead of building the whole tree again for every line.
        if (!force && shown.Item3 == _historyShown.Item3 && _history.GetRoot() is { } hroot && _historyRows.Count > 0 && _historyNewest != null)
        {
            int at = _queue.History.FindLastIndex(x => ReferenceEquals(x, _historyNewest));
            if (at >= 0 && at < _queue.History.Count - 1)
            {
                foreach (HistoryEntry e in _queue.History.Skip(at + 1).Where(x => _historyShow.Selected != 1 || _queue.Flagged(x)))
                {
                    string key = e.Time.Date.ToString("yyyy-MM-dd");
                    TreeItem? day = hroot.GetFirstChild();
                    if (day == null || day.GetMetadata(0).AsString() != key)
                    {
                        day = _history.CreateItem(hroot, 0);
                        day.SetMetadata(0, key);
                        day.SetSelectable(0, false);
                        day.Collapsed = _historyOpen.TryGetValue(key, out bool open) && !open;
                    }
                    TreeItem r = _history.CreateItem(day, 0);
                    r.SetMetadata(0, _historyRows.Count);
                    _historyRows.Add(e);
                    r.SetText(0, e.Time.ToString("HH:mm"));
                    r.SetCustomColor(0, Kit.Dim);
                    r.SetText(1, e.Text);
                    LineLook(r, e);
                    DayLook(day);
                }
                _historyShown = shown;
                _historyNewest = _queue.History[^1];
                return;
            }
        }
        _historyShown = shown;
        _historyNewest = _queue.History.Count > 0 ? _queue.History[^1] : null;
        int keep = Array.IndexOf(s_historyKeep, _queue.State.HistoryLimit);
        _historyKeep.Select(keep >= 0 ? keep : 1);

        _history.Clear();
        _historyRows.Clear();
        TreeItem root = _history.CreateItem();
        var days = ShownHistory().GroupBy(e => e.Time.Date).ToList();
        foreach (var day in days)
        {
            string key = day.Key.ToString("yyyy-MM-dd");
            TreeItem d = _history.CreateItem(root);
            d.SetMetadata(0, key);
            d.SetSelectable(0, false);
            foreach (HistoryEntry e in day)
            {
                TreeItem r = _history.CreateItem(d);
                r.SetMetadata(0, _historyRows.Count);
                _historyRows.Add(e);
                r.SetText(0, e.Time.ToString("HH:mm"));
                r.SetCustomColor(0, Kit.Dim);
                r.SetText(1, e.Text);
                LineLook(r, e);
            }
            DayLook(d);
            d.Collapsed = !(_historyOpen.TryGetValue(key, out bool open) ? open : day.Key >= DateTime.Today.AddDays(-1));
        }
        if (days.Count == 0)
        {
            TreeItem r = _history.CreateItem(root);
            r.SetText(1, _historyShow.Selected == 1 ? "没有高亮的内容。将「显示」切回「全部内容」可查看其余行，或更改「高亮」的选项。" : "还没有任何记录。启动队列后，它做过的事会显示在这里。");
            r.SetCustomColor(1, Kit.Dim);
        }
    }

    static readonly Color s_seenGold = new(Kit.Gold, 0.5f);

    /// <summary>A line's colour and tooltip: yellow when it needs a look, faded once seen.</summary>
    void LineLook(TreeItem r, HistoryEntry e)
    {
        bool flagged = _queue.Flagged(e), seen = flagged && _queue.Seen(e);
        r.SetCustomColor(1, flagged ? (seen ? s_seenGold : Kit.Gold) : e.Text.StartsWith("队列") ? Kit.Link : Kit.Text);
        r.SetTooltipText(1, flagged && !seen ? e.Text + "\n（点击标为已读）" : e.Text);
    }

    /// <summary>A day's line: how many lines, and how many still need a look.</summary>
    void DayLook(TreeItem d)
    {
        var lines = d.GetChildren().Select(c => c.GetMetadata(0).AsInt32()).Where(i => i < _historyRows.Count).Select(i => _historyRows[i]).ToList();
        int look = lines.Count(_queue.NeedsLook);
        DateTime day = lines.Count > 0 ? lines[0].Time.Date : DateTime.Today;
        string name = day == DateTime.Today ? "今天" : day == DateTime.Today.AddDays(-1) ? "昨天" : day.ToString("M月d日");
        d.SetText(1, $"{name}  （{lines.Count:N0} 条记录{(look > 0 ? $"，{look} 条待查看" : "")}）");
        d.SetCustomColor(1, look > 0 ? Kit.Gold : Kit.Parchment);
    }

    void SeeLine(TreeItem it)
    {
        int i = it.GetMetadata(0).AsInt32();
        if (i < 0 || i >= _historyRows.Count || !_queue.NeedsLook(_historyRows[i])) return;
        _queue.MarkSeen(new[] { _historyRows[i] });
        LineLook(it, _historyRows[i]);
        if (it.GetParent() is TreeItem d) DayLook(d);
        UpdateHistoryBadge();
    }

    /// <summary>The History tab says how many lines need a look: "History (2)".</summary>
    void UpdateHistoryBadge()
    {
        var h = _queue.History;
        var key = (h.Count, h.Count > 0 ? h[^1].Time : default(DateTime), _queue.State.HistorySeen.Count, string.Join(",", _queue.State.HistoryFlags.OrderBy(f => f)).GetHashCode());
        if (key == _badgeFor) return;
        _badgeFor = key;
        int n = h.Count(_queue.NeedsLook);
        _tabs[3].Text = n > 0 ? $"{s_tabNames[3]} ({n})" : s_tabNames[3];
        _tabs[3].TooltipText = n > 0 ? $"{n} 条高亮记录你尚未查看" : "";
        _historySeeAll.Disabled = n == 0;
    }

    void HighlightMenu()
    {
        if (_flagMenu == null)
        {
            _flagMenu = new PopupMenu { Theme = Kit.Theme, HideOnCheckableItemSelection = false };
            _flagMenu.IdPressed += id =>
            {
                int i = (int)id;
                if (i < 0 || i >= Queue.HistoryKinds.Length) return;
                bool on = !_flagMenu.IsItemChecked(i);
                _flagMenu.SetItemChecked(i, on);
                _queue.SetHistoryFlag(Queue.HistoryKinds[i].Id, on);
                RefreshHistory(force: true);
            };
            _historyFlags.AddChild(_flagMenu);
        }
        _flagMenu.Clear();
        for (int i = 0; i < Queue.HistoryKinds.Length; i++)
        {
            _flagMenu.AddCheckItem(Queue.HistoryKinds[i].Name, i);
            _flagMenu.SetItemChecked(i, _queue.State.HistoryFlags.Contains(Queue.HistoryKinds[i].Id));
        }
        _flagMenu.Position = (Vector2I)(_historyFlags.GetScreenPosition() + new Vector2(0, _historyFlags.Size.Y * _historyFlags.GetGlobalTransformWithCanvas().Scale.Y));
        _flagMenu.Popup();
    }

    void FoldHistory(bool fold)
    {
        TreeItem? root = _history.GetRoot();
        if (root == null) return;
        foreach (TreeItem d in root.GetChildren())
            if (d.GetMetadata(0).VariantType == Variant.Type.String) d.Collapsed = fold;
    }

    void HistoryClearMenu()
    {
        if (_clearMenu == null)
        {
            _clearMenu = new PopupMenu { Theme = Kit.Theme };
            _clearMenu.IdPressed += id =>
            {
                DateTime? before = id switch { 0 => DateTime.Today, 1 => DateTime.Today.AddDays(-6), _ => null };
                _queue.ClearHistory(before);
                RefreshHistory(force: true);
            };
            _historyClear.AddChild(_clearMenu);
        }
        _clearMenu.Clear();
        _clearMenu.AddItem("今天之前的全部", 0);
        _clearMenu.AddItem("早于一周的全部", 1);
        _clearMenu.AddSeparator();
        _clearMenu.AddItem("全部内容", 2);
        _clearMenu.Position = (Vector2I)(_historyClear.GetScreenPosition() + new Vector2(0, _historyClear.Size.Y * _historyClear.GetGlobalTransformWithCanvas().Scale.Y));
        _clearMenu.Popup();
    }

    void CopyHistory()
    {
        var lines = ShownHistory().Select(e => $"{e.Time:yyyy-MM-dd HH:mm}  {e.Text}").ToList();
        DisplayServer.ClipboardSet(string.Join("\n", lines));
        _status.Text = $"已复制 {lines.Count} 条历史记录。";
    }

    // ---- options ----
    // Four sections picked from a list on the left; only the picked one shows.

    static readonly string[] s_optNames = { "队列", "装备与战斗", "扒窃与灵巧", "食物", "显示" };
    readonly Button[] _optNav = new Button[5];
    readonly VBoxContainer[] _optPages = new VBoxContainer[5];
    int _optPage;
    Control _gearKids = null!, _foodBox = null!, _makeBox = null!;

    void BuildOptions(VBoxContainer panel)
    {
        var split = new HBoxContainer();
        split.AddThemeConstantOverride("separation", 18);
        panel.AddChild(split);
        var nav = new VBoxContainer { CustomMinimumSize = new Vector2(170, 0) };
        split.AddChild(nav);
        var pages = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        split.AddChild(pages);
        for (int i = 0; i < s_optNames.Length; i++)
        {
            int at = i;
            Button b = Kit.Btn(s_optNames[i], () => ShowOptPage(at));
            b.ThemeTypeVariation = "标签页";
            b.ToggleMode = true;
            b.Alignment = HorizontalAlignment.Left;
            b.SetPressedNoSignal(i == 0);
            nav.AddChild(b);
            _optNav[i] = b;
            var page = new VBoxContainer { Visible = i == 0, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            page.AddThemeConstantOverride("separation", 10);
            page.AddChild(Kit.Label(s_optNames[i], null, 15, "Heading"));
            pages.AddChild(page);
            _optPages[i] = page;
        }

        // Queue
        VBoxContainer q = _optPages[0];
        Setting(q, "此队列结束后重新开始", "随队列一起保存，因此每个已保存的队列都有自己的设置。", s => s.Loop, (s, v) => s.Loop = v);
        // Taking finished steps off: this queue's own choice (saved with it), or the default for every queue.
        _removeHere = new OptionButton { CustomMinimumSize = new Vector2(260, 0) };
        _removeHere.AddItem("默认");
        _removeHere.AddItem("是");
        _removeHere.AddItem("否");
        _removeHere.ItemSelected += i => _queue.SetOption(st => st.RemoveHere = i == 1 ? true : i == 2 ? false : null);
        q.AddChild(Kit.Row(Kit.Label("此队列自动移除已完成步骤：", null, 14), _removeHere));
        Setting(q, "默认：移除已完成步骤", "适用于上方未单独选择的队列。队列循环期间会保留。已跳过的步骤会留下，方便你查看。", s => s.RemoveFinished, (s, v) => s.RemoveFinished = v);
        // Then another saved queue (a maintenance queue after a to-do queue, say), before the idle action.
        _thenPick = new OptionButton { CustomMinimumSize = new Vector2(260, 0) };
        _thenPick.ItemSelected += i => _queue.SetOption(st => st.Then = i <= 0 ? "" : _thenPick.GetItemText((int)i));
        var thenBox = new VBoxContainer();
        thenBox.AddThemeConstantOverride("separation", 0);
        thenBox.AddChild(Kit.Row(Kit.Label("此队列结束后，载入并开始：", null, 14), _thenPick));
        thenBox.AddChild(Indent(Hint("一个已保存的队列。随此队列一起保存；空闲动作会等到队列链中最后一个队列结束后才执行。上方的「重新开始」优先于此项。"), 0));
        q.AddChild(thenBox);
        Setting(q, "仓库满时暂停", "", s => s.BankGuard, (s, v) => s.BankGuard = v);
        // Deaths: each one loses an equipped item (or 10% of a stack), so a step that keeps killing you is stopped.
        _deathLimit = Kit.Spin(new SpinBox { MinValue = 0, MaxValue = 20, Value = _queue.State.DeathLimit, CustomMinimumSize = new Vector2(80, 0),
            TooltipText = "同一步骤中的死亡次数（战斗、扒窃或灵巧）。0：不因死亡采取任何处理。" });
        _deathLimit.ValueChanged += v => _queue.SetOption(st => st.DeathLimit = (int)v);
        _deathDo = new OptionButton { CustomMinimumSize = new Vector2(220, 0) };
        _deathDo.AddItem("跳过该步骤");
        _deathDo.AddItem("暂停队列");
        _deathDo.ItemSelected += i => _queue.SetOption(st => st.DeathPause = i == 1);
        var deathBox = new VBoxContainer();
        deathBox.AddThemeConstantOverride("separation", 0);
        deathBox.AddChild(Kit.Row(Kit.Label("同一步骤死亡", null, 14), _deathLimit, Kit.Label("次后，", null, 14), _deathDo));
        deathBox.AddChild(Indent(Hint("每次死亡都会损失一件已装备物品或一组物品的一部分。跳过会继续执行下一步骤；暂停会等你更换装备或食物，按「继续」后该步骤重新计数。0：从不处理。"), 0));
        q.AddChild(deathBox);
        Setting(q, "显示步骤开始的技能", "队列开始执行某步骤的动作时，游戏会切换到该技能的页面，如同点击侧边栏的当前动作按钮。关闭：停留在你正在查看的页面。", s => s.FollowView, (s, v) => s.FollowView = v);
        Setting(q, "「最快经验」可购买没有技能能制作的材料", "在它自行采集材料时：从商店购买这些材料（如寿司醋饭），并先赚取金币。「最多金币」从不这样做。", s => s.SelfBuys, (s, v) => s.SelfBuys = v);
        Setting(q, "为正在训练的技能开启稀有事件", "光环咒语等技能稀有事件会等待技能稀有事件面板中的「立即激活」；此选项会在步骤训练该技能时将其开启。其时间只在你训练该技能时才会流逝。", s => s.RareEvents, (s, v) => s.RareEvents = v);
        Setting(q, "声音与任务栏闪烁", "在队列完成、跳过步骤或暂停时提醒。", s => s.Alerts, (s, v) => s.Alerts = v);
        Setting(q, "精通等级步骤挑选优先级鱼类与诱饵", "为精通等级任务钓鱼时：以最常见的鱼作为优先级（增加捕获）或选用任务要求的鱼，并选择仓库中最有帮助的诱饵。步骤结束时恢复原状。", s => s.MasteryTune, (s, v) => s.MasteryTune = v);
        Setting(q, "狩猎步骤挑选最佳陷阱", "在已解锁且捕获概率更好的地方不使用陷阱（不消耗陷阱），否则使用仓库中适合该动物的最佳陷阱；对于只统计诱饵捕获的精通等级任务会启用诱饵。步骤结束时恢复原状。", s => s.HuntTune, (s, v) => s.HuntTune = v);
        Setting(q, "自动完成精通等级装备任务", "队列运行期间：物品在仓库中的开放「装备此物品」任务会通过短暂穿上物品来完成，随后立刻把你自己原来的装备放回。", s => s.MasteryEquip, (s, v) => s.MasteryEquip = v);
        Setting(q, "当海图判定某件装备是升级时保留它", "需要安装海图。完成装备任务后，海图会模拟你当前战斗带上与不带该物品的情况；当该物品的优势超出运气波动时，会重新穿上它。仅在你战斗时生效。", s => s.KeepUpgrades, (s, v) => s.KeepUpgrades = v);

        // Gear and combat: the gear switch, with what depends on it under it.
        VBoxContainer g = _optPages[1];
        _optGear = Setting(g, "步骤开始时穿上该步骤的装备", "战斗配装、武器与姿态，以及带补充的工具带套装。", s => s.AutoGear, (s, v) => s.AutoGear = v);
        _optGear.Toggled += _ => RefreshGearGrid();
        var kids = new VBoxContainer();
        kids.AddThemeConstantOverride("separation", 8);
        kids.AddChild(Kit.Label("默认战斗配装", null, 13));
        _gearNote = Hint("");
        kids.AddChild(_gearNote);
        _gearGrid = new GridContainer { Columns = 4 };
        _gearGrid.AddThemeConstantOverride("h_separation", 10);
        kids.AddChild(_gearGrid);
        _optGauntlet = Setting(kids, "屠杀者任务时戴上屠杀者护手", "当战斗步骤的怪物属于你的屠杀者任务时。事后会换回你原来的手套。", s => s.SlayerGauntlet, (s, v) => s.SlayerGauntlet = v);
        _optLight = Setting(kids, "为黑暗区域备好光照", "你拥有的光照会穿上，直到补足黑暗区域的需求（每缺 1 点，命中和闪避降低 5%），结束后取下。", s => s.Light, (s, v) => s.Light = v, "在黑暗区域中，每缺少 1 点光照，你的命中和闪避就会降低 5%（最多按缺少 20 点计）。战斗前会穿上你拥有的光照直到补足黑暗，且不超过所需：先穿空闲栏位中永不消耗的光照（矿工头盔、辉石戒指、鬼火提灯），再穿空闲栏位中消耗型的光照（罐装萤火虫、点亮提灯），优先每次战斗成本最低的，然后是发光食物，再是有祝祭点时的光辉祝祭，最后才是替换栏位中的装备（绝不在双手武器旁替换副手）。取下的装备会在结束后穿回。战斗中每 15 秒会再次检查，提灯或罐子用完时会换上下一个来源。无法补足黑暗，或所用之物即将耗尽时，历史记录和提醒会说明。每个战斗步骤还可以勾选始终一起使用的光照物品（其余部分可自动补足或仅用勾选物品），或选择不使用。");
        _optPrayers = Setting(kids, "用骨头维持祝祭点", "战斗中祝祭点偏低时埋葬仓库中的骨头，优先每点最便宜的。", s => s.BuryBones, (s, v) => s.BuryBones = v, "战斗中祝祭开启时，当祝祭点低于约一刻钟的用量时，会埋葬仓库中的骨头，最多补到半小时的用量：优先按售价折算每点最便宜的骨头，绝不动用被锁定的堆叠或队列中步骤需要的骨头。祝祭点或骨头用尽后祝祭会关闭，重新有骨头时再开启。当祝祭点和骨头撑不过一小时时，历史记录和提醒会说明。每个战斗步骤还会选择其祝祭：配装自带、对战斗最佳（安装海图后会进行尝试）或无。");
        _gearKids = Indent(kids, 28);
        g.AddChild(_gearKids);
        Setting(g, "弹药耗尽后装上更多弹药", "从仓库取用武器可发射的箭矢或弩矢，对怪物伤害最高的优先。关闭，或用完时，步骤会停止。", s => s.AmmoSwap, (s, v) => s.AmmoSwap = v);

        BuildFinesseOptions(_optPages[2], _optPages[3]);

        // Display
        VBoxContainer d = _optPages[4];
        Setting(d, "在小面板中显示当前步骤", "队列运行期间显示。可拖动到任意位置；按「–」将其折叠。", s => s.Hud, (s, v) => s.Hud = v);
        d.AddChild(Indent(Kit.Row(Kit.Btn("将面板放回初始位置", () => _queue.SetOption(s => { s.HudX = s.HudY = s.HudFx = s.HudFy = -1; s.HudMin = false; }))), 28));
        Setting(d, "技能与战斗页面上的「队列」按钮", "显示在页面右上角。点击会打开「添加步骤」并预选该页面的动作；按住 Shift 点击会立即添加该步骤，目标沿用你上次的设置。", s => s.PageButton, (s, v) => s.PageButton = v);
    }

    void BuildFinesseOptions(VBoxContainer t, VBoxContainer food)
    {
        Setting(t, "穿上经验加成最高的装备", "穿上你拥有的、对该目标经验加成最高的装备，然后是收益最高的战利品（扒窃）或受伤最少（灵巧）。不适用于有自己工具带套装的步骤。", s => s.FinesseGear, (s, v) => s.FinesseGear = v);
        _optFinesseFood = Setting(t, "自动管理食物", "保持该技能的加成食物（寿司、汤）选中，并在一次失败可能将你击倒之前先行治疗。", s => s.FinesseFood, (s, v) => s.FinesseFood = v);
        _optFinesseFood.Toggled += on => { _foodBox.Modulate = on ? Colors.White : new Color(1, 1, 1, 0.45f); RefreshFood(); };

        var floor = Kit.Spin(new SpinBox { MinValue = 0, MaxValue = 90, Format = Kit.SpinText(suffix: "%"), Value = _queue.State.FinesseFloor, CustomMinimumSize = new Vector2(100, 0) });
        floor.ValueChanged += v => _queue.SetOption(s => s.FinesseFloor = (int)v);
        floor.TooltipText = "生命值低于此比例时治疗；另外，当两次失败可能达到游戏自动进食的阈值时也会治疗。";
        _foodBox = Indent(Kit.Row(Kit.Label("此外，低于此比例也治疗", null, 13, "Dim"), floor, Kit.Label("生命值", null, 13, "Dim")), 28);
        t.AddChild(_foodBox);
        t.AddChild(Indent(Hint("治疗食物、进食顺序以及食物耗尽时的处理方式位于「食物」下。"), 28));

        // Food: fights first, then what fights, thieving and agility share (the food list, eating order, running out).
        food.AddChild(Kit.Label("战斗中", null, 13));
        Setting(food, "保持战斗加成食物选中，用普通食物治疗", "与扒窃类似：该场战斗的加成食物（提供光照的发光食物、伤害食物）保持选中，治疗时使用下方「用以下食物治疗」中的食物。", s => s.FightKeepBonus, (s, v) => s.FightKeepBonus = v,
            "当航线在战斗中为你治疗且当前选中的食物有战斗加成时，会换上「用以下食物治疗」中的第一种食物（按「优先吃」顺序）吃到接近全满，然后再换回加成食物。游戏自身的自动进食仍会吃当前选中的食物，但航线提前治疗通常不会让它掉到那一步。没有普通食物时，为避免你倒下会改吃加成食物。");
        Setting(food, "战斗中治疗", "只在需要时吃战斗食物，而不是每次受击后都吃：手动进食会重置你的攻击。", s => s.FightHeal, (s, v) => s.FightHeal = v, "游戏只会在生命值降到自动进食线时才自动进食，所以最大伤害高于该线的怪物可能先将你击倒。手动进食会重置你的攻击，因此航线会尽可能少吃：吃到接近全满，触发条件为怪物的某次最大伤害可能在游戏自动进食前将你击倒（绝不在半血以上吃；攻击力超过此界限的怪物改为给出警告），或者只在低于你选择的生命值百分比时进食。关闭：仅使用游戏自身的自动进食。它会吃你为该场战斗选择的食物；下方的「切换食物」会保持补给。");
        var fightWhen = new OptionButton { CustomMinimumSize = new Vector2(330, 0), TooltipText = "航线在战斗中何时进食。在一次攻击可能将你击倒前：仅当怪物的一次重击可能在游戏自动进食前将你的生命值打到 0 时。低于生命值百分比：仅在不高于你设定的百分比时。" };
        fightWhen.AddItem("在怪物一击可能将我击倒前");
        fightWhen.AddItem("仅在低于此生命值百分比时");
        fightWhen.Select(_queue.State.FightHealBelow ? 1 : 0);
        var fightFloor = Kit.Spin(new SpinBox { MinValue = 1, MaxValue = 95, Format = Kit.SpinText(suffix: "%"), Value = _queue.State.FightFloor > 0 ? _queue.State.FightFloor : 50, CustomMinimumSize = new Vector2(100, 0), TooltipText = "在生命值不高于此百分比时于战斗中治疗。" });
        fightFloor.Editable = _queue.State.FightHealBelow;
        fightWhen.ItemSelected += i => { _queue.SetOption(s => s.FightHealBelow = i == 1); fightFloor.Editable = i == 1; };
        fightFloor.ValueChanged += v => _queue.SetOption(s => s.FightFloor = (int)v);
        food.AddChild(Indent(Kit.Row(Kit.Label("进食", null, 13, "Dim"), fightWhen, fightFloor), 28));
        Setting(food, "战斗食物吃完后切换食物", "会换上仓库中的其他食物：先换该场战斗的加成食物，再选治疗量最大的。", s => s.FoodGuard, (s, v) => s.FoodGuard = v, "会换上仓库中的其他食物：先换该场战斗的加成食物，再选治疗量最大的（绝不使用扒窃或灵巧的加成食物，或被游戏食物列表隐藏的食物）。都没有时，由「扒窃与灵巧」下的「步骤耗尽时」决定；「继续」会停止该步骤。");
        food.AddChild(Kit.Label("食物列表、进食顺序与耗尽处理", null, 13));
        food.AddChild(Hint("适用于战斗、扒窃与灵巧。"));
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        food.AddChild(Indent(box, 28));
        _foodSummary = Hint("");
        box.AddChild(_foodSummary);

        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 12);
        grid.AddThemeConstantOverride("v_separation", 6);
        _eatOrder = new OptionButton { CustomMinimumSize = new Vector2(400, 0) };
        _eatOrder.AddItem("每点生命值最便宜（损失金币最少）");
        _eatOrder.AddItem("单次治疗量最大");
        _eatOrder.ItemSelected += i => { _queue.SetOption(s => s.HealBiggestFirst = i == 1); _queue.FoodChanged(); RefreshFood(); };
        grid.AddChild(Kit.Label("优先吃", null, 13, "Dim"));
        grid.AddChild(_eatOrder);
        _foodOut = new OptionButton { CustomMinimumSize = new Vector2(400, 0),
            TooltipText = "适用于队列中的步骤，以及战斗步骤在没有其他食物剩余时。治疗食物是指「治疗用」组中的食物。" };
        _foodOut.AddItem("继续（由游戏吃掉加成食物）");
        _foodOut.AddItem("停止该步骤并进入下一步");
        _foodOut.AddItem("先制作更多治疗食物，然后回来");
        _foodOut.AddItem("执行空闲动作直到有治疗食物，然后回来");
        _foodOut.ItemSelected += i => { _queue.SetOption(s => s.FoodOut = (FoodOut)(int)i); RefreshMake(); };
        grid.AddChild(Kit.Label("步骤耗尽时", null, 13, "Dim"));
        grid.AddChild(_foodOut);
        box.AddChild(grid);

        // Make more: what, how many, where the ingredients come from, and what that means next time.
        var make = new GridContainer { Columns = 2 };
        make.AddThemeConstantOverride("h_separation", 12);
        make.AddThemeConstantOverride("v_separation", 6);
        _makeAmount = Kit.Spin(new SpinBox { MinValue = 1, MaxValue = 100_000, Value = _queue.State.FoodMakeAmount, CustomMinimumSize = new Vector2(110, 0) });
        _makeAmount.ValueChanged += v => { _queue.SetOption(s => s.FoodMakeAmount = (int)v); RefreshMakePreviewLater(); };
        _makeFood = new OptionButton { CustomMinimumSize = new Vector2(330, 0) };
        _makeFood.ItemSelected += i => { _queue.SetOption(s => s.FoodMake = _makeFood.GetItemMetadata((int)i).AsString()); RefreshMakePreview(); };
        make.AddChild(Kit.Label("制作", null, 13, "Dim"));
        make.AddChild(Kit.Row(_makeAmount, _makeFood));
        _makeFrom = new OptionButton { CustomMinimumSize = new Vector2(330, 0) };
        _makeFrom.AddItem("优先使用仓库中现有的");
        _makeFrom.AddItem("全部采集（保留我的仓库库存不动）");
        _makeFrom.ItemSelected += i => { _queue.SetOption(s => s.FoodSelfFund = i == 1); RefreshMakePreview(); };
        make.AddChild(Kit.Label("材料", null, 13, "Dim"));
        make.AddChild(_makeFrom);
        var makeBox = new VBoxContainer();
        makeBox.AddThemeConstantOverride("separation", 6);
        makeBox.AddChild(make);
        _makePreview = Hint("");
        makeBox.AddChild(_makePreview);
        _makeBox = Indent(makeBox, 28);
        box.AddChild(_makeBox);

        // The food list: groups fold (click the group), and unticked food folds away under Kept out.
        box.AddChild(Kit.Label("你的食物", null, 13));
        box.AddChild(Hint("取消勾选某种食物即可将其排除；它会移到最底部的「已排除」。点击组标题可折叠。"));
        _foodTable = MakeTable(new[] { "用途", "食物", "治疗量", "仓库数量", "每点生命值金币", "备注" }, new[] { 70, 180, 60, 70, 80, 170 }, 1, 150,
            expandCols: new[] { 1, 5 }, ratios: new[] { 0, 2, 0, 0, 0, 3 });
        _foodTable.ItemEdited += () =>
        {
            TreeItem? it = _foodTable.GetEdited();
            if (it == null || it.GetMetadata(0).VariantType == Variant.Type.Nil) return;
            string[] m = it.GetMetadata(0).AsString().Split('|');
            if (m.Length != 2) return;
            string id = m[0];
            bool on = it.IsChecked(0), other = m[1] == nameof(Finesse.FoodKind.Other);
            _queue.SetOption(s =>
            {
                if (other) { if (on) s.FoodAllow.Add(id); else s.FoodAllow.Remove(id); }
                else if (on) s.FoodSkip.Remove(id); else s.FoodSkip.Add(id);
            });
            _queue.FoodChanged();
            _foodFocus = id;
            Callable.From(() => RefreshFood()).CallDeferred();   // not while the table is mid-edit
        };
        _foodTable.ItemSelected += () =>
        {
            TreeItem? it = _foodTable.GetSelected();
            if (it == null || !it.GetMetadata(0).AsString().StartsWith('#')) return;
            it.Collapsed = !it.Collapsed;
            Callable.From(() => _foodTable.DeselectAll()).CallDeferred();
        };
        _foodTable.ItemCollapsed += it =>
        {
            string key = it.GetMetadata(0).AsString();
            if (!key.StartsWith('#')) return;
            _foodFolded[key] = it.Collapsed;
            SizeFoodTable();
        };
        box.AddChild(_foodTable);
    }

    void ShowOptPage(int at)
    {
        _optPage = at;
        if (_panels[4].Visible) _win.SetPage($"tab4.{at}");
        for (int i = 0; i < _optPages.Length; i++)
        {
            _optPages[i].Visible = i == at;
            _optNav[i].SetPressedNoSignal(i == at);
        }
        if (at == 2) RefreshFood();
    }

    /// <summary>A checkbox as wide as its text, with a short dim line under it.</summary>
    /// <summary>A ticked option with a one-line hint under it; <paramref name="more"/> (the full story) shows on hover.</summary>
    CheckBox Setting(VBoxContainer to, string text, string hint, Func<QueueState, bool> get, Action<QueueState, bool> set, string more = "")
    {
        CheckBox c = Option(text, get, set);
        c.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        if (more.Length > 0) c.TooltipText = more;
        if (hint.Length == 0) { to.AddChild(c); return c; }
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 0);
        box.AddChild(c);
        Label h = Hint(more.Length > 0 ? hint + " 悬停查看更多。" : hint);
        if (more.Length > 0) { h.TooltipText = more; h.MouseFilter = Control.MouseFilterEnum.Pass; }
        box.AddChild(Indent(h, 28));
        to.AddChild(box);
        return c;
    }

    // Kit has both; these short names stay for the many calls in this window.
    static Label Hint(string text) => Kit.Hint(text);
    static Control Indent(Control c, int px) => Kit.Indent(c, px);

    OptionButton _removeHere = null!, _thenPick = null!, _deathDo = null!;
    SpinBox _deathLimit = null!;

    void RefreshOptions()
    {
        foreach (var (box, get) in _options) box.SetPressedNoSignal(get(_queue.State));
        QueueState qs = _queue.State;
        _removeHere.Select(qs.RemoveHere == true ? 1 : qs.RemoveHere == false ? 2 : 0);
        _removeHere.SetItemText(0, $"默认（{(qs.RemoveFinished ? "yes" : "no")}）");
        _deathLimit.SetValueNoSignal(qs.DeathLimit);
        _deathDo.Select(qs.DeathPause ? 1 : 0);
        _thenPick.Clear();
        _thenPick.AddItem("不载入队列（执行空闲动作）");
        foreach (string n in _queue.SavedNames().Where(x => x != qs.Name)) _thenPick.AddItem(n);
        if (qs.Then.Length > 0 && !_queue.SavedNames().Contains(qs.Then)) _thenPick.AddItem(qs.Then);
        int at = 0;
        for (int i = 1; i < _thenPick.ItemCount; i++) if (_thenPick.GetItemText(i) == qs.Then) at = i;
        _thenPick.Select(at);
        ShowOptPage(_optPage);
        RefreshGearGrid();
        if (_optPage != 2) RefreshFood();
    }

    OptionButton _foodOut = null!, _makeFood = null!, _eatOrder = null!, _makeFrom = null!;
    SpinBox _makeAmount = null!;
    Label _foodSummary = null!, _makePreview = null!;
    Tree _foodTable = null!;
    string _foodFocus = "";
    bool _previewQueued;
    /// <summary>Which food groups are folded; Saved for combat and Kept out start folded.</summary>
    readonly Dictionary<string, bool> _foodFolded = new() { ["#heal"] = false, ["#here"] = false, ["#combat"] = true, ["#out"] = true };

    /// <summary>The thieving and agility section: summary line, choices, the make-more panel and the food list.</summary>
    void RefreshFood()
    {
        QueueState st = _queue.State;
        Finesse.FoodRules rules = st.FoodRules;
        _foodBox.Modulate = st.FinesseFood ? Colors.White : new Color(1, 1, 1, 0.45f);
        _eatOrder.Select(st.HealBiggestFirst ? 1 : 0);
        _foodOut.Select((int)st.FoodOut);
        _makeAmount.SetValueNoSignal(st.FoodMakeAmount);
        _makeFrom.Select(st.FoodSelfFund ? 1 : 0);
        Game? game = KitGame.Current;
        _makeFood.Clear();
        _makeFood.AddItem("我能制作的每点生命值最便宜的食物");
        _makeFood.SetItemMetadata(0, "");
        if (game == null) { _makeFood.Select(0); _foodSummary.Text = "载入角色后才能选择食物。"; _foodTable.Clear(); RefreshMake(); return; }

        List<Finesse.FoodInfo> all = Finesse.AllFoods(game);
        foreach (var f in all.Where(f => f.Kind == Finesse.FoodKind.Plain).OrderBy(f => f.PerHp))
        {
            _makeFood.AddItem($"{f.Item.DisplayName}（治疗 {f.Heal}，每点生命值 {f.PerHp:0.00} 金币）");
            _makeFood.SetItemMetadata(_makeFood.ItemCount - 1, f.Item.Id);
        }
        int at = 0;
        for (int i = 0; i < _makeFood.ItemCount; i++) if (_makeFood.GetItemMetadata(i).AsString() == st.FoodMake) at = i;
        _makeFood.Select(at);
        RefreshMake();

        // What's in the bank, plus food you changed from its default and have none of now (so it can be changed back).
        var rows = Finesse.BankFoods(game).ToList();
        foreach (var f in all)
            if ((st.FoodSkip.Contains(f.Item.Id) || st.FoodAllow.Contains(f.Item.Id)) && rows.All(r => r.Food.Item.Id != f.Item.Id))
                rows.Add((f, 0));
        int BankOf(Finesse.FoodInfo f) => rows.First(r => r.Food.Item.Id == f.Item.Id).Count;
        var heals = rules.Order(rows.Where(r => r.Count > 0).Select(r => r.Food).Where(rules.Heals)).ToList();
        var here = rows.Where(r => r.Count > 0 && r.Food.Kind == Finesse.FoodKind.Here && !st.FoodSkip.Contains(r.Food.Item.Id)).Select(r => r.Food).ToList();
        int saved = rows.Count(r => r.Count > 0 && r.Food.Kind == Finesse.FoodKind.Other && !st.FoodAllow.Contains(r.Food.Item.Id));

        // One line that says what it will do.
        var parts = new List<string>();
        parts.Add(heals.Count == 0 ? "仓库中没有可用于治疗的食物。"
            : "治疗顺序：" + string.Join("，然后 ", heals.Take(3).Select(f => f.Item.DisplayName.ToString())) + (heals.Count > 3 ? $"，以及另外 {heals.Count - 3} 种。" : "。"));
        if (here.Count > 0) parts.Add("保持加成食物：" + string.Join("，", here.Select(f => $"{f.Item.DisplayName}（{f.Skill}）")) + "。");
        if (saved > 0) parts.Add($"已为战斗保留 {saved} 种食物。");
        _foodSummary.Text = st.FinesseFood ? string.Join(" ", parts) : "已关闭：航线把扒窃与灵巧的食物交给你自己处理。";
        _foodSummary.AddThemeColorOverride("font_color", heals.Count == 0 && st.FinesseFood ? Kit.Gold : Kit.Dim);

        // Groups: what it heals with (plain food and any combat food you ticked), bonus food kept on here,
        // combat food saved for combat, and the food you unticked.
        Game gm = game;
        Tree table = _foodTable;
        table.Clear();
        TreeItem root = table.CreateItem();
        TreeItem? focus = null;
        TreeItem Group(string key, string title, int count)
        {
            TreeItem g = table.CreateItem(root);
            g.SetMetadata(0, key);
            g.SetText(1, $"{title}（{count}）");
            g.SetCustomColor(1, Kit.Gold);
            for (int c = 0; c < 6; c++) g.SetSelectable(c, c == 1);
            g.Collapsed = _foodFolded[key];
            return g;
        }
        void Row(TreeItem g, Finesse.FoodInfo f, bool on, string note, bool best)
        {
            TreeItem r = table.CreateItem(g);
            r.SetMetadata(0, f.Item.Id + "|" + f.Kind);
            r.SetCellMode(0, TreeItem.TreeCellMode.Check);
            r.SetEditable(0, true);
            r.SetChecked(0, on);
            r.SetIcon(1, Kit.Icon(Catalog.ItemIcon(gm, f.Item.Id)));
            r.SetText(1, f.Item.DisplayName.ToString());
            r.SetText(2, f.Heal.ToString());
            r.SetText(3, BankOf(f).ToString("N0"));
            r.SetText(4, f.PerHp == double.MaxValue ? "" : f.PerHp.ToString("0.00"));
            for (int c = 2; c <= 4; c++) r.SetTextAlignment(c, HorizontalAlignment.Right);
            r.SetText(5, note);
            r.SetTooltipText(5, note);
            Color text = on ? Kit.Text : Kit.Dim;
            for (int c = 1; c <= 5; c++) r.SetCustomColor(c, text);
            if (best) r.SetCustomColor(4, Kit.Good);
            if (f.Item.Id == _foodFocus) focus = g.Collapsed ? g : r;
        }

        Finesse.FoodInfo? first = heals.FirstOrDefault();
        var healRows = rules.Order(rows.Select(r => r.Food).Where(rules.Heals)).ToList();
        var hereRows = rows.Select(r => r.Food).Where(f => f.Kind == Finesse.FoodKind.Here && !st.FoodSkip.Contains(f.Item.Id))
            .OrderBy(f => f.Skill).ThenByDescending(f => f.Heal).ToList();
        var combatRows = rows.Select(r => r.Food).Where(f => f.Kind == Finesse.FoodKind.Other && !st.FoodAllow.Contains(f.Item.Id)).OrderBy(f => f.PerHp).ToList();
        var outRows = rows.Select(r => r.Food).Where(f => f.Kind != Finesse.FoodKind.Other && st.FoodSkip.Contains(f.Item.Id))
            .OrderBy(f => f.Kind).ThenBy(f => f.PerHp).ToList();

        TreeItem hg = Group("#heal", st.HealBiggestFirst ? "治疗用（优先治疗量最大）" : "治疗用（优先每点生命值最便宜）", healRows.Count);
        foreach (var f in healRows)
            Row(hg, f, true, (f == first ? "最先吃。" : "") + (f.Kind == Finesse.FoodKind.Other ? "战斗食物：" + f.Bonus : ""), f == first);
        if (hereRows.Count > 0)
        {
            TreeItem g = Group("#here", "此处加成食物：保持选中以获得加成，绝不用于治疗", hereRows.Count);
            foreach (var f in hereRows) Row(g, f, true, f.Bonus, false);
        }
        if (combatRows.Count > 0)
        {
            TreeItem g = Group("#combat", "为战斗保留（勾选后也可用于治疗）", combatRows.Count);
            foreach (var f in combatRows) Row(g, f, false, f.Bonus, false);
        }
        if (outRows.Count > 0)
        {
            TreeItem g = Group("#out", "已排除（勾选后重新使用）", outRows.Count);
            foreach (var f in outRows) Row(g, f, false, f.Kind == Finesse.FoodKind.Here ? f.Bonus : "", false);
        }
        SizeFoodTable();
        if (focus != null) { TreeItem to = focus; Callable.From(() => table.ScrollToItem(to)).CallDeferred(); }
        _foodFocus = "";
    }

    /// <summary>The food list as tall as its open rows, up to a point (it scrolls past that).</summary>
    void SizeFoodTable()
    {
        TreeItem? root = _foodTable.GetRoot();
        int rows = 0;
        if (root != null)
            foreach (TreeItem g in root.GetChildren()) rows += 1 + (g.Collapsed ? 0 : g.GetChildCount());
        _foodTable.CustomMinimumSize = new Vector2(0, Math.Clamp(34 + rows * 28, 120, 400));
    }

    void RefreshMake()
    {
        _makeBox.Visible = _queue.State.FoodOut == FoodOut.MakeMore;
        RefreshMakePreview();
    }

    /// <summary>Typing an amount changes it on every key: plan once, after the last one.</summary>
    void RefreshMakePreviewLater()
    {
        if (_previewQueued) return;
        _previewQueued = true;
        Callable.From(() => { _previewQueued = false; RefreshMakePreview(); }).CallDeferred();
    }

    /// <summary>What making more would do if a step ran out now, planned the same way the queue will plan it.</summary>
    void RefreshMakePreview()
    {
        if (!_makeBox.Visible) return;
        Game? game = KitGame.Current;
        if (game == null) { _makePreview.Text = ""; return; }
        Queue.FoodPlan? p = _queue.PlanFood(game, out string why);
        if (p == null)
        {
            _makePreview.Text = "目前没有可制作的东西" + (why.Length > 0 ? $"（{why}）" : "") + "，因此该步骤会停止，队列继续前进。";
            _makePreview.AddThemeColorOverride("font_color", Kit.Gold);
            return;
        }
        var what = new List<string>();
        foreach (PlanLine l in p.Lines)
            what.Add(l.Gold ? "为商店赚取金币"
                : l.Shop.Length > 0 ? $"购买{l.ItemName}"
                : l.Box.Length > 0 ? $"打开{l.BoxName}"
                : l.Drop && l.Action != null ? $"{l.Action.Label}获取{l.ItemName}"
                : l.Rate == null ? $"等待{l.ItemName}"
                : $"{l.Rate.Skill}：{l.Rate.Name}");
        string from = _queue.State.FoodSelfFund ? "全部采集材料；你的仓库库存保持不变。" : "优先使用仓库中的材料。";
        _makePreview.Text = $"如果某个步骤现在耗尽：制作 {p.Amount:N0} 个{p.Food.DisplayName}，依次为：{string.Join("、", what)}。"
            + $"约需 {Duration(p.Hours)}，然后回到该步骤。{from}30 分钟内最多 3 次；之后该步骤会停止。";
        _makePreview.AddThemeColorOverride("font_color", Kit.Dim);
    }

    // ---- gear ----

    string SelectedGear => _gear.Selected < 0 ? Gear.SkillDefault : _gear.GetItemMetadata(_gear.Selected).AsString();

    void FillGear(Game game, string select)
    {
        _gear.Clear();
        void Add(string text, string id) { _gear.AddItem(text); _gear.SetItemMetadata(_gear.ItemCount - 1, id); }
        List<Gear.Choice> loadouts = Gear.Loadouts(game);
        string? def = Gear.CombatId(game) is string cid && _queue.State.SkillGear.TryGetValue(cid, out string? d) ? d : null;
        string defName = def == null ? "保持原样" : loadouts.FirstOrDefault(l => l.Id == def)?.Name ?? "保持原样";
        Add($"战斗默认（{defName}）", Gear.SkillDefault);
        Add("保持原样", Gear.Keep);
        foreach (Gear.Choice l in loadouts)
        {
            Add(l.Unlocked ? l.Name : l.Name + "（已锁定）", l.Id);
            _gear.SetItemDisabled(_gear.ItemCount - 1, !l.Unlocked);
        }
        int at = 0;
        for (int i = 0; i < _gear.ItemCount; i++) if (_gear.GetItemMetadata(i).AsString() == select && !_gear.IsItemDisabled(i)) at = i;
        _gear.Select(at);
        _gear.Disabled = !_queue.State.AutoGear;
        _gear.TooltipText = _queue.State.AutoGear
            ? "此步骤要穿的战斗配装。可在游戏的装备界面中设置并命名配装。"
            : "配装切换已关闭。请在「选项」中开启。";
    }

    string SelectedWeapon => _weapon.Selected < 0 ? "" : _weapon.GetItemMetadata(_weapon.Selected).AsString();
    string SelectedStance => _stance.Selected < 0 ? "" : _stance.GetItemMetadata(_stance.Selected).AsString();
    string SelectedLight => _lightValue;
    string SelectedPrayers => _prayers.Selected < 0 ? "" : _prayers.GetItemMetadata(_prayers.Selected).AsString();
    string SelectedFood => _food.Selected < 0 ? "" : _food.GetItemMetadata(_food.Selected).AsString();

    /// <summary>The step's light choice: automatic, none, or one of the light items (and prayers) you have.</summary>
    // The step's light: "" automatic, "*off" none, else the ticked items (comma separated), "*only:" first when
    // nothing is to be added automatically.
    string _lightValue = "";
    List<(string Name, string Id)> _lightChoices = new();
    const int LightAuto = 0, LightNone = 1, LightOnly = 2, LightItem = 100;

    void FillLight(Game game, string select)
    {
        _lightValue = select;
        _lightChoices = CombatSetup.LightChoices(game);
        var (ids, _) = CombatSetup.LightSetting(select);
        foreach (string id in ids)
            if (_lightChoices.All(x => x.Id != id))
                _lightChoices.Add(((Catalog.FindItem(game, id)?.DisplayName.ToString() ?? id) + "（已用完）", id));
        ShowLight();
    }

    // The menu's ticks and the button's text, from _lightValue.
    void ShowLight()
    {
        var (ids, only) = CombatSetup.LightSetting(_lightValue);
        bool off = _lightValue == CombatSetup.NoLight;
        PopupMenu pop = _light.GetPopup();
        pop.Clear();
        pop.AddRadioCheckItem("自动：仅需的光照，优先最便宜的", LightAuto);
        pop.AddRadioCheckItem("无", LightNone);
        pop.AddSeparator("始终使用");
        for (int i = 0; i < _lightChoices.Count; i++) pop.AddCheckItem(_lightChoices[i].Name, LightItem + i);
        pop.AddSeparator();
        pop.AddCheckItem("仅勾选的（不补充其他）", LightOnly);
        pop.SetItemChecked(pop.GetItemIndex(LightAuto), !off && !only);
        pop.SetItemChecked(pop.GetItemIndex(LightNone), off);
        for (int i = 0; i < _lightChoices.Count; i++) pop.SetItemChecked(pop.GetItemIndex(LightItem + i), ids.Contains(_lightChoices[i].Id));
        pop.SetItemChecked(pop.GetItemIndex(LightOnly), only);
        pop.SetItemDisabled(pop.GetItemIndex(LightOnly), ids.Count == 0);
        var names = _lightChoices.Where(x => ids.Contains(x.Id)).Select(x => x.Name).ToList();
        _light.Text = off ? "无"
            : names.Count == 0 ? "自动"
            : string.Join(" + ", names) + (only ? "" : "，然后自动补足");
    }

    void LightPicked(long id)
    {
        var (ids, only) = CombatSetup.LightSetting(_lightValue);
        if (id == LightAuto) { ids.Clear(); only = false; }
        else if (id == LightNone) { _lightValue = CombatSetup.NoLight; ShowLight(); LightChanged(); return; }
        else if (id == LightOnly) only = !only && ids.Count > 0;
        else if (id >= LightItem && id - LightItem < _lightChoices.Count)
        {
            string pick = _lightChoices[(int)(id - LightItem)].Id;
            if (!ids.Remove(pick)) ids.Add(pick);
            if (ids.Count == 0) only = false;
        }
        _lightValue = CombatSetup.LightValue(ids, only);
        ShowLight();
        LightChanged();
    }

    void LightChanged()
    {
        if (KitGame.Current is { } g) UpdateCombatNote(g);
        UpdateSummary();
    }

    /// <summary>The loadout this step would wear, as a loadout id ("" = whatever is on now).</summary>
    string LoadoutInEffect(Game game)
    {
        string g = SelectedGear;
        if (!_queue.State.AutoGear || g == Gear.Keep) return "";
        if (g == Gear.SkillDefault)
            return Gear.CombatId(game) is string cid && _queue.State.SkillGear.TryGetValue(cid, out string? d) ? d : "";
        return g;
    }

    void FillWeapons(Game game, string select)
    {
        _weapon.Clear();
        void Add(string text, string id, bool off = false)
        {
            _weapon.AddItem(text);
            _weapon.SetItemMetadata(_weapon.ItemCount - 1, id);
            _weapon.SetItemDisabled(_weapon.ItemCount - 1, off);
        }
        CombatSetup.LoadoutWeapon(game, LoadoutInEffect(game), out string own);
        Add($"配装自带（{own}）", "");
        Add("我拥有的对其最佳", CombatSetup.Best);
        foreach (CombatSetup.Weapon w in CombatSetup.Owned(game))
            Add($"{w.Item.DisplayName}（{(w.Usable ? w.Stances : w.Why)}）", w.Item.Id, !w.Usable);
        int at = 0;
        for (int i = 0; i < _weapon.ItemCount; i++) if (_weapon.GetItemMetadata(i).AsString() == select && !_weapon.IsItemDisabled(i)) at = i;
        _weapon.Select(at);
        _weapon.Disabled = !_queue.State.AutoGear;
    }

    void FillStances(Game game, string select)
    {
        _stance.Clear();
        void Add(string text, string id) { _stance.AddItem(text); _stance.SetItemMetadata(_stance.ItemCount - 1, id); }
        string w = SelectedWeapon;
        if (w == CombatSetup.Best)
        {
            Add("随武器决定", "");
            _stance.Select(0);
            _stance.Disabled = true;
            return;
        }
        Add("保持原样", "");
        Add("此武器最佳", CombatSetup.Best);
        var type = w.Length > 0
            ? CombatSetup.Owned(game).FirstOrDefault(x => x.Item.Id == w)?.W.Type
            : CombatSetup.LoadoutWeapon(game, LoadoutInEffect(game), out _)?.Type;
        if (type != null) foreach (var st in type.Stances) Add(st.DisplayName.ToString(), st.Id);
        int at = 0;
        for (int i = 0; i < _stance.ItemCount; i++) if (_stance.GetItemMetadata(i).AsString() == select) at = i;
        _stance.Select(at);
        _stance.Disabled = !_queue.State.AutoGear;
    }

    /// <summary>After the loadout or weapon changes: the other lists depend on it.</summary>
    void RefreshCombat()
    {
        Game? game = KitGame.Current;
        if (game == null || !_gearRow.Visible) { UpdateSummary(); return; }
        FillWeapons(game, SelectedWeapon);
        FillStances(game, SelectedStance);
        UpdateCombatNote(game);
        UpdateSummary();
    }

    /// <summary>The monster's defence per stance and the best weapon and stance you own for it.</summary>
    void UpdateCombatNote(Game game)
    {
        ActionRef? a = _do.Selected;
        _combatNote.TooltipText = "";
        if (a?.Target == Slayer.Target)
        {
            _combatNote.Text = Slayer.Summary(game) + " 步骤会去打能接的最高阶大师的任务，完成一个后转向下一个，并遵循屠杀者标签页的刷新与延长规则。武器与姿态按怪物分别挑选。";
            return;
        }
        var enemies = a == null ? new List<GamesByMalcs.Melvor2.Entities.Combat.Enemy>() : CombatSetup.Enemies(game, a);
        if (enemies.Count == 0) { _combatNote.Text = ""; return; }
        _combatNote.TooltipText = CombatSetup.DefenceText(game, enemies);
        _combatNote.MouseFilter = Control.MouseFilterEnum.Pass;
        string text = CombatSetup.WeakestText(game, enemies);
        string task = Slayer.TaskNote(game, enemies);
        if (task.Length > 0) text = task + " " + text;
        if (a != null && CombatSetup.LightText(game, a, SelectedLight) is { Length: > 0 } dark) text += "\n" + dark;
        var lw = CombatSetup.LoadoutWeapon(game, LoadoutInEffect(game), out string own);
        if (lw != null)
        {
            var style = lw.Type.Stances[0].CombatStyle;
            var best = CombatSetup.BestWeapon(game, enemies, style);
            if (best?.Weapon != null)
                text += $"\n以你当前装备使用{style.DisplayName}最佳：{best.Weapon.Item.DisplayName}"
                    + (best.Offhand != null ? $"，副手 {best.Offhand.DisplayName}" : "")
                    + $"，{best.Stance.DisplayName}姿态，每秒约 {best.Dps:0.#} 点伤害。";
            else if (style.MaxHitFormula is not GamesByMalcs.Melvor2.Entities.Combat.StrengthBonusMaxHitFormula)
                text += "\n魔法伤害来自法术，因此不会为魔法排名武器。";
        }
        _combatNote.Text = text;
    }

    void RefreshGearGrid()
    {
        foreach (Node n in _gearGrid.GetChildren()) { _gearGrid.RemoveChild(n); n.QueueFree(); }
        bool on = _queue.State.AutoGear;
        _gearKids.Modulate = on ? Colors.White : new Color(1, 1, 1, 0.45f);
        _optGauntlet.Disabled = !on;
        _optLight.Disabled = !on;
        _optPrayers.Disabled = !on;
        Game? game = KitGame.Current;
        if (game == null) return;
        List<Gear.Choice> loadouts = Gear.Loadouts(game);
        string? combatId = Gear.CombatId(game);
        _gearNote.Text = loadouts.Count == 0
            ? "此角色还没有配装。"
            : "战斗步骤会穿戴此配装，除非该步骤另选配装（例如对某个怪物用近战，对下一个用魔法）。";
        foreach (SkillChoice sk in Catalog.Skills(game).Where(k => k.Id == combatId))
        {
            var name = Kit.Label(sk.Name, null, 13);
            var pick = new OptionButton { CustomMinimumSize = new Vector2(190, 0) };
            pick.AddItem("保持原样");
            pick.SetItemMetadata(0, "");
            foreach (Gear.Choice l in loadouts)
            {
                pick.AddItem(l.Unlocked ? l.Name : l.Name + "（已锁定）");
                pick.SetItemMetadata(pick.ItemCount - 1, l.Id);
                pick.SetItemDisabled(pick.ItemCount - 1, !l.Unlocked);
            }
            pick.Disabled = !_queue.State.AutoGear;
            string cur = _queue.State.SkillGear.TryGetValue(sk.Id, out string? id) ? id : "";
            for (int i = 0; i < pick.ItemCount; i++) if (pick.GetItemMetadata(i).AsString() == cur) pick.Select(i);
            string skill = sk.Id;
            pick.ItemSelected += i =>
            {
                string chosen = pick.GetItemMetadata((int)i).AsString();
                _queue.SetOption(st => { if (chosen.Length == 0) st.SkillGear.Remove(skill); else st.SkillGear[skill] = chosen; });
            };
            if (sk.Icon != null) _gearGrid.AddChild(new TextureRect { Texture = Kit.Icon(sk.Icon), StretchMode = TextureRect.StretchModeEnum.KeepCentered });
            else _gearGrid.AddChild(new Control());
            _gearGrid.AddChild(name);
            _gearGrid.AddChild(pick);
            _gearGrid.AddChild(new Control { CustomMinimumSize = new Vector2(16, 0) });
        }
    }

    // ---- the table ----

    // Ticked rows if any, else the selected one.
    List<int> Rows() => _ticked.Count > 0 ? _ticked.Where(i => i < _queue.State.Steps.Count).OrderBy(i => i).ToList()
        : _selectedGroup.Length > 0 ? _queue.GroupRows(_selectedGroup)
        : _selected >= 0 && _selected < _queue.State.Steps.Count ? new List<int> { _selected } : new List<int>();

    // ---- groups ----

    string _selectedGroup = "";
    string _pressedGroup = "";
    readonly GroupFold _groups = new();
    QueueState? _groupsFor;

    HBoxContainer _groupNameRow = null!;
    Label _groupNameAsk = null!;
    LineEdit _groupName = null!;
    Button _groupNameOk = null!;
    Action<string>? _groupNameDone;

    /// <summary>Shows the name line under the list, filled with <paramref name="start"/> and selected to type over.</summary>
    void AskGroupName(string ask, string ok, string start, Action<string> done)
    {
        _groupNameAsk.Text = ask;
        _groupNameOk.Text = ok;
        _groupName.Text = start;
        _groupNameOk.Disabled = start.Trim().Length == 0;
        _groupNameDone = done;
        _groupNameRow.Visible = true;
        _groupName.GrabFocus();
        _groupName.SelectAll();
    }

    void GroupNameOk()
    {
        string n = _groupName.Text.Trim();
        if (n.Length == 0 || _groupNameDone == null) return;
        Action<string> done = _groupNameDone;
        _groupNameDone = null;
        _groupNameRow.Visible = false;
        done(n);
    }

    /// <summary>The group a list row heads ("" for a step row).</summary>
    static string GroupOf(TreeItem? it) =>
        it != null && it.GetMetadata(0).VariantType == Variant.Type.Nil && it.GetMetadata(1).VariantType == Variant.Type.String ? it.GetMetadata(1).AsString() : "";

    void ToggleFold(string g)
    {
        _groups.Toggle(g);
        Rebuild();
    }

    /// <summary>
    /// A plain left-click released on the heading it was pressed on folds or opens the group. Handled on release so a
    /// drag (which clears the press) still moves the group; the second press of a double-click is ignored, so a
    /// double-click folds or opens once, as it used to.
    /// </summary>
    void OnTableInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left } mb) { if (e is InputEventMouseButton { Pressed: true }) _pressedGroup = ""; return; }
        bool plain = !mb.ShiftPressed && !mb.CtrlPressed && !mb.AltPressed && !mb.MetaPressed;
        if (mb.Pressed)
        {
            _pressedGroup = plain && !mb.DoubleClick ? GroupOf(_table.GetItemAtPosition(mb.Position)) : "";
            return;
        }
        string pressed = _pressedGroup;
        _pressedGroup = "";
        if (pressed.Length > 0 && GroupOf(_table.GetItemAtPosition(mb.Position)) == pressed)
            Callable.From(() => ClickGroup(pressed)).CallDeferred();
    }

    void ClickGroup(string g)
    {
        var rows = _queue.GroupRows(g);
        if (rows.Count == 0) return;
        _selectedGroup = g;
        _selected = rows[0];
        if (_where.Selected == 1) UpdateSummary();
        ToggleFold(g);
    }

    /// <summary>A group's heading row: its name, how far it is, and the arrow that shows whether it is folded.</summary>
    void GroupRow(TreeItem row, string g, Game? game, HashSet<Step> current)
    {
        var steps = _queue.State.Steps.Where(x => x.Group == g).ToList();
        bool folded = _groups.IsFolded(g);
        row.SetCellMode(0, TreeItem.TreeCellMode.String);
        row.SetEditable(0, false);
        row.SetText(0, "");
        row.SetMetadata(0, default(Variant));
        row.SetMetadata(1, g);
        Texture2D arrow = _table.GetThemeIcon(folded ? "arrow_collapsed" : "arrow", "Tree");
        if (row.GetButtonCount(0) == 0) row.AddButton(0, arrow, 0, false, "点击折叠或展开它包含的步骤");
        else row.SetButton(0, 0, arrow);
        row.SetText(1, steps.FirstOrDefault()?.GroupName is { Length: > 0 } n ? n : "一起添加的步骤");
        row.SetCustomColor(1, Kit.Parchment);
        row.SetTooltipText(1, "保持在一起、按顺序执行的步骤。点击可展开或折叠其步骤（初始为折叠；队列运行到该组时会自动展开）。拖动此行，或选中后用上移、下移，可整体移动它们。把步骤拖到此行或组内步骤之间即可加入，拖到组外则移出。在组内使用「从此处开始」会从第一步开始。右键可重命名或取消分组。");
        int done = steps.Count(x => x.Done && !x.PassedOver);
        row.SetTooltipText(2, "");
        row.SetText(2, $"{steps.Count} 个步骤，已完成 {done} 个");
        row.SetCustomColor(2, Kit.Dim);
        Step? now = steps.FirstOrDefault(current.Contains);
        string state = now != null ? $"第 {_queue.State.Steps.IndexOf(now) + 1} 步：{StateText(game, now, true)}" : done == steps.Count ? "已完成" : "";
        row.SetText(3, state);
        row.SetTooltipText(3, state);
        row.SetCustomColor(3, now != null ? StateColor(now) : Kit.Dim);
        if (g == _selectedGroup) row.Select(0); else row.Deselect(0);
    }

    void MoveRows(int by)
    {
        var rows = Rows();
        if (rows.Count == 0) return;
        bool ticked = _ticked.Count > 0;
        // One step of a group (not its heading): it moves inside the group. The heading moves the whole group.
        if (!ticked && rows.Count == 1 && _selectedGroup.Length == 0 && _queue.State.Steps[rows[0]].Group is { Length: > 0 } mg)
        {
            // At the group's top (Up) or bottom (Down) it steps out of the group, just past its edge.
            int row = rows[0];
            var gr = _queue.GroupRows(mg);
            int at = by < 0 && row == gr[0] ? _queue.PlaceStep(row, gr[0], "")
                : by > 0 && row == gr[^1] ? _queue.PlaceStep(row, gr[^1] + 1, "")
                : _queue.MoveInGroup(row, by < 0 ? row - 1 : row + 2);
            AfterMove(new List<int> { at }, false);
            return;
        }
        var moved = _queue.MoveMany(rows, by);
        AfterMove(moved, ticked);
    }

    void AfterMove(List<int> moved, bool ticked)
    {
        if (moved.Count == 0) return;
        _selected = moved[0];
        string g = _queue.State.Steps[moved[0]].Group;
        _selectedGroup = !ticked && g.Length > 0 && _queue.GroupRows(g).SequenceEqual(moved) ? g : "";
        if (ticked) _ticked.Set(moved); else _ticked.Clear();
        Rebuild();
    }

    void DuplicateRows()
    {
        var rows = Rows();
        if (rows.Count == 0) return;
        bool ticked = _ticked.Count > 0;
        AfterMove(_queue.Duplicate(rows), ticked);
    }

    /// <summary>Right-click a step: what the buttons below do, for that step (or every ticked one).</summary>
    void RowMenu()
    {
        if (_selected < 0 || _selected >= _queue.State.Steps.Count) return;
        if (_ticked.Count > 0 && !_ticked.Contains(_selected)) _ticked.Clear();
        int n = Rows().Count;
        string them = n > 1 ? (_ticked.Count > 0 ? $"（已勾选 {n} 个）" : $"（全部 {n} 个步骤）") : "";
        if (_rowMenu == null)
        {
            _rowMenu = new PopupMenu { Theme = Kit.Theme };
            _rowMenu.IdPressed += id =>
            {
                switch (id)
                {
                    case 0: WithStep(Edit); break;
                    case 1: DuplicateRows(); break;
                    case 2: WithStep(i => { _tabPinned = false; _queue.Start(i); }); break;
                    case 3: AfterMove(_queue.MoveManyTo(Rows(), 0), _ticked.Count > 0); break;
                    case 4: { var r = Rows(); AfterMove(_queue.MoveManyTo(r, _queue.State.Steps.Count - r.Count), _ticked.Count > 0); break; }
                    case 5: RemoveRows(); break;
                    case 16: _queue.StopStep(remove: false); break;
                    case 17: _queue.StopStep(remove: true); break;
                    case 6: WithStep(MoveAfterOpeners); break;
                    case 7: WithStep(AddOpeners); break;
                    case 15: WithStep(MakeNeedsFirst); break;
                    case 8: _queue.Ungroup(Rows()); _selectedGroup = ""; break;
                    case 9: if (_queue.State.Steps[_selected].Group is { Length: > 0 } fg) ToggleFold(fg); break;
                    case 10:
                        {
                            // Kept as steps, not rows: the list can change while you type (a finished step taken off).
                            var picked = Rows().Select(r => _queue.State.Steps[r]).ToList();
                            AskGroupName($"为这 {picked.Count} 个步骤的分组命名", "创建分组", Queue.DefaultGroupName(picked), name =>
                            {
                                var still = picked.Select(st => _queue.State.Steps.IndexOf(st)).Where(r => r >= 0).ToList();
                                if (still.Count >= 2) AfterMove(_queue.GroupTogether(still, name), false);
                            });
                            break;
                        }
                    case 12:
                        {
                            string g = _queue.State.Steps[_selected].Group;
                            if (g.Length > 0) AskGroupName("重命名分组", "重命名", _queue.State.Steps[_selected].GroupName, name => _queue.RenameGroup(g, name));
                            break;
                        }
                    case 11: { int at = _queue.TakeOut(_selected); _selectedGroup = ""; AfterMove(new List<int> { at }, false); break; }
                    case 13:
                        {
                            // Into the group right above: at its end.
                            string ga = _selected > 0 ? _queue.State.Steps[_selected - 1].Group : "";
                            if (ga.Length > 0) AfterMove(new List<int> { _queue.PlaceStep(_selected, _selected, ga) }, false);
                            break;
                        }
                    case 14:
                        {
                            // Into the group right below: at its start.
                            string gb = _selected + 1 < _queue.State.Steps.Count ? _queue.State.Steps[_selected + 1].Group : "";
                            if (gb.Length > 0) AfterMove(new List<int> { _queue.PlaceStep(_selected, _selected + 1, gb) }, false);
                            break;
                        }
                }
            };
            _table.AddChild(_rowMenu);
            _groupMenu = new PopupMenu { Theme = Kit.Theme };
            _groupMenu.IdPressed += id =>
            {
                // Into a group anywhere in the list: at its end.
                int k = (int)id - MoveIntoBase;
                if (k >= 0 && k < _menuGroups.Count && _selected >= 0 && _queue.GroupRows(_menuGroups[k]) is { Count: > 0 } gr)
                    AfterMove(new List<int> { _queue.PlaceStep(_selected, gr[^1] + 1, _menuGroups[k]) }, false);
            };
            _rowMenu.AddChild(_groupMenu);
        }
        _rowMenu.Clear();
        _rowMenu.AddItem("编辑", 0);
        _rowMenu.SetItemDisabled(0, n > 1 || _selectedGroup.Length > 0);
        _rowMenu.AddItem("复制" + them, 1);
        _rowMenu.AddItem("从此处开始", 2);
        _rowMenu.SetItemDisabled(_rowMenu.GetItemIndex(2), n > 1);
        if (n == 1 && CanStop && _queue.CurrentSteps().First() == _queue.State.Steps[_selected])
        {
            _rowMenu.AddItem("停止此步骤", 16);
            _rowMenu.AddItem("停止此步骤并移除", 17);
        }
        _rowMenu.AddSeparator();
        _rowMenu.AddItem("移至顶部" + them, 3);
        _rowMenu.AddItem("移至底部" + them, 4);
        string grp = _queue.State.Steps[_selected].Group;
        var rows = Rows();
        // Ticked steps that aren't already exactly one group can become one.
        bool oneGroup = rows.Count > 1 && _queue.State.Steps[rows[0]].Group is { Length: > 0 } rg && _queue.GroupRows(rg).SequenceEqual(rows);
        // A step on its own next to a group can join it.
        var steps = _queue.State.Steps;
        string above = n == 1 && grp.Length == 0 && _selected > 0 ? steps[_selected - 1].Group : "";
        string below = n == 1 && grp.Length == 0 && _selected + 1 < steps.Count ? steps[_selected + 1].Group : "";
        if (grp.Length > 0 || (_ticked.Count > 1 && !oneGroup) || above.Length > 0 || below.Length > 0) _rowMenu.AddSeparator();
        if (_ticked.Count > 1 && !oneGroup) _rowMenu.AddItem($"将已勾选的 {_ticked.Count} 个步骤成组", 10);
        if (above.Length > 0) _rowMenu.AddItem($"放入上方的分组（{Clip(steps[_selected - 1].GroupName)}）", 13);
        if (below.Length > 0) _rowMenu.AddItem($"放入下方的分组（{Clip(steps[_selected + 1].GroupName)}）", 14);
        // One step: put it in any group, wherever that group is (at its end), with no dragging.
        _menuGroups.Clear();
        if (n == 1 && _selectedGroup.Length == 0)
            foreach (Step s in steps)
                if (s.Group.Length > 0 && s.Group != grp && !_menuGroups.Contains(s.Group)) _menuGroups.Add(s.Group);
        if (_menuGroups.Count > 0)
        {
            if (grp.Length == 0 && _ticked.Count <= 1 && above.Length == 0 && below.Length == 0) _rowMenu.AddSeparator();
            _groupMenu.Clear();
            for (int k = 0; k < _menuGroups.Count; k++) _groupMenu.AddItem(Clip(GroupTitle(_menuGroups[k])), MoveIntoBase + k);
            _rowMenu.AddSubmenuNodeItem("移入分组", _groupMenu);
        }
        if (grp.Length > 0)
        {
            _rowMenu.AddItem("重命名分组", 12);
            _rowMenu.AddItem(_groups.IsFolded(grp) ? "展开分组的步骤" : "折叠分组", 9);
            if (n == 1 && _selectedGroup.Length == 0) _rowMenu.AddItem("将此步骤移出分组", 11);
            _rowMenu.AddItem("取消分组（步骤重新独立移动）", 8);
        }
        if (n == 1 && KitGame.Current is Game mg && PlanData.Loaded is { } md && Queue.Shortfall(mg, md, _queue.State.Steps[_selected]) is { Count: > 0 } shortfall)
        {
            _rowMenu.AddSeparator();
            _rowMenu.AddItem("先制作所需材料（" + string.Join("，", shortfall.Select(x => $"{x.Name} {x.Need - x.Have:N0} 个")) + "）", 15);
        }
        if (n == 1 && _outOfOrder.TryGetValue(_queue.State.Steps[_selected], out var lk))
        {
            _rowMenu.AddSeparator();
            if (lk.After >= 0) _rowMenu.AddItem($"移到第 {lk.After + 1} 步之后（该步骤解锁它）", 6);
            else if (lk.CanOpen) _rowMenu.AddItem("把解锁它的步骤放到它前面", 7);
        }
        _rowMenu.AddSeparator();
        _rowMenu.AddItem("移除" + them, 5);
        _rowMenu.Position = (Vector2I)(_table.GetScreenTransform() * _table.GetLocalMousePosition());
        _rowMenu.Popup();
    }

    const int MoveIntoBase = 1000;   // "移入分组" ids: MoveIntoBase + index in _menuGroups
    readonly List<string> _menuGroups = new();
    PopupMenu _groupMenu = null!;

    static string Clip(string t) => t.Length > 40 ? t[..39].TrimEnd() + "…" : t;

    void RemoveRows()
    {
        var rows = Rows();
        if (rows.Count == 0) return;
        _selected = -1;
        _ticked.Clear();
        _queue.RemoveMany(rows);
    }

    void ToggleTicks()
    {
        int n = _queue.State.Steps.Count;
        if (_ticked.Count == n) _ticked.Clear(); else _ticked.Set(Enumerable.Range(0, n));
        Rebuild();
    }

    ActionRef? _idleShownFor;

    static bool SameAction(ActionRef? a, ActionRef? b) =>
        a == null || b == null ? a == b : a.Entity == b.Entity && a.Target == b.Target && a.Area == b.Area;

    void UpdateTickHint() =>
        _stepHint.Text = _ticked.Count > 0 ? $"已勾选 {_ticked.Count} 个：上移、下移、移除与拖动会同时作用于它们" : "勾选步骤可同时移动或移除多个；拖动可排序；双击可编辑";

    bool _dragOne;   // one step dragged on its own (not ticked, not a heading): it can join or leave a group

    void SetUpDragging()
    {
        _table.SetDragForwarding(
            Callable.From((Vector2 at) =>
            {
                _pressedGroup = "";
                TreeItem? item = _table.GetItemAtPosition(at);
                if (item == null) return default(Variant);
                string g = GroupOf(item);
                if (g.Length == 0 && item.GetMetadata(0).VariantType == Variant.Type.Nil) return default(Variant);
                int i = g.Length > 0 ? -1 : item.GetMetadata(0).AsInt32();
                // A ticked row drags every ticked row with it, and a group's heading drags the group. One step on its own
                // goes where it's dropped: into a group when dropped among its steps or on its heading, out of one when
                // dropped outside it.
                _dragOne = g.Length == 0 && !_ticked.Contains(i) && i >= 0 && i < _queue.State.Steps.Count;
                IEnumerable<int> picked = g.Length > 0 ? _queue.GroupRows(g) : _ticked.Contains(i) ? _ticked.ToArray() : new[] { i };
                int[] rows = _dragOne ? new[] { i } : _queue.WithGroups(picked).ToArray();
                if (rows.Length == 0) return default(Variant);
                string group = _queue.State.Steps[rows[0]].Group;
                // The preview names what's dragged, and its second line says where the drop would put it (updated as
                // the mouse moves), since the list's own line can't show "into this group" apart from "below it".
                var lines = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                var preview = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                preview.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                {
                    BgColor = new Color(0.07f, 0.07f, 0.08f, 0.95f),
                    BorderColor = new Color(Kit.Gold.R, Kit.Gold.G, Kit.Gold.B, 0.6f),
                    BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
                    CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
                    ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 4, ContentMarginBottom = 4,
                });
                preview.AddChild(lines);
                lines.AddChild(Kit.Label(!_dragOne && group.Length > 0 && rows.All(r => _queue.State.Steps[r].Group == group) ? _queue.State.Steps[rows[0]].GroupName
                    : rows.Length > 1 ? $"{rows.Length} 个步骤" : item.GetText(1).Trim(), Kit.Text));
                _dragNote = Kit.Label("", Kit.Gold);
                lines.AddChild(_dragNote);
                _table.SetDragPreview(preview);
                _table.DropModeFlags = (int)Tree.DropModeFlagsEnum.Inbetween | (_dragOne ? (int)Tree.DropModeFlagsEnum.OnItem : 0);
                return Variant.From(rows);
            }),
            Callable.From((Vector2 at, Variant data) =>
            {
                if (data.VariantType != Variant.Type.PackedInt32Array) return false;
                ShowDropPlace(at, data.AsInt32Array());
                return true;
            }),
            Callable.From((Vector2 at, Variant data) =>
            {
                // Which part of the row it landed on is read while the drop mode is still set: with the mode cleared
                // first, every drop read as the row's top edge (onto a heading went above the group, below a group's
                // first step went to its top, under a folded group did nothing).
                TreeItem? item = _table.GetItemAtPosition(at);
                int section = _table.GetDropSectionAtPosition(at);
                _table.DropModeFlags = 0;
                int[] rows = data.AsInt32Array();
                if (rows.Length == 0) { EndDrag(""); return; }
                if (_dragOne && rows.Length == 1)
                {
                    _dragOne = false;
                    var (place, joins) = DropPlace(item, section);
                    EndDrag(joins);   // groups opened by hovering fold again, except the one it joined
                    AfterMove(new List<int> { _queue.PlaceStep(rows[0], place, joins) }, false);
                    return;
                }
                // Where the drop lands in the list, then without the moved rows above it.
                int to = ManyPlace(item, section);
                EndDrag("");
                bool up = to < rows[0];
                to -= rows.Count(r => r < to);
                bool ticked = _ticked.Count > 0 && rows.All(_ticked.Contains);
                AfterMove(_queue.MoveManyTo(rows, to, up), ticked);
            }));
    }

    Label? _dragNote;    // the drag preview's second line: where the drop would go; set while a drag is on
    TreeItem? _tinted;   // the group heading a drop would put the step into, tinted while dragging

    // Holding a dragged step on a folded group's heading opens the group after a second, so it can be dropped at an
    // exact place inside. Groups opened that way fold again when the drag ends, except the one the step went into.
    const double HoverOpenSeconds = 1.0;
    string _hoverGroup = "";
    double _hoverSince;
    readonly HashSet<string> _hoverOpened = new();
    VScrollBar? _tableScroll;
    ulong _scrollAt;

    /// <summary>Ends a drag's extras: the tint, the preview line, and groups opened by hovering (all but
    /// <paramref name="keepOpen"/>). Returns true when a group was folded again.</summary>
    bool EndDrag(string keepOpen)
    {
        Tint(null);
        _dragNote = null;
        _hoverGroup = "";
        _scrollAt = 0;
        bool folded = false;
        foreach (string g in _hoverOpened)
            if (g != keepOpen && _groups.IsOpen(g)) { _groups.Fold(g); folded = true; }
        _hoverOpened.Clear();
        return folded;
    }

    /// <summary>While dragging, every frame: opens a folded group held on long enough, and scrolls the list when the
    /// pointer is near its top or bottom edge (faster the closer it gets).</summary>
    void DragFrame()
    {
        if (_dragNote == null) return;
        if (!_table.GetViewport().GuiIsDragging())
        {
            if (EndDrag("")) Rebuild();   // a drag let go outside the list, or cancelled
            return;
        }
        double now = Time.GetTicksMsec() / 1000.0;
        if (_hoverGroup.Length > 0 && now - _hoverSince >= HoverOpenSeconds && _groups.IsFolded(_hoverGroup))
        {
            _groups.Open(_hoverGroup);
            _hoverOpened.Add(_hoverGroup);
            _hoverGroup = "";
            _tinted = null;   // the rows are refilled, which clears the tint
            Rebuild();
        }
        ulong ms = Time.GetTicksMsec();
        double dt = _scrollAt == 0 ? 0 : Math.Min(0.1, (ms - _scrollAt) / 1000.0);
        _scrollAt = ms;
        Vector2 m = _table.GetLocalMousePosition();
        if (m.X < 0 || m.X > _table.Size.X || dt <= 0) return;
        const float edge = 48;
        float push = m.Y < edge ? -(edge - Math.Max(m.Y, -edge)) : m.Y > _table.Size.Y - edge ? Math.Min(m.Y - (_table.Size.Y - edge), 2 * edge) : 0;
        if (push == 0) return;
        _tableScroll ??= _table.GetChildren(true).OfType<VScrollBar>().FirstOrDefault();
        if (_tableScroll is not { Visible: true }) return;
        _tableScroll.Value += push * 12 * dt;   // up to about 1,150 px a second at the very edge
    }

    /// <summary>Where ticked steps or a group land: the row to put them before (below the last row: the end).</summary>
    int ManyPlace(TreeItem? item, int section)
    {
        int to = _queue.State.Steps.Count;
        bool below = section > 0;
        if (item != null && GroupOf(item) is { Length: > 0 } dg)
        {
            var gr = _queue.GroupRows(dg);
            if (gr.Count > 0) to = below ? gr[^1] + 1 : gr[0];
        }
        else if (item != null && item.GetMetadata(0).VariantType != Variant.Type.Nil)
            to = item.GetMetadata(0).AsInt32() + (below ? 1 : 0);
        return to;
    }

    string GroupTitle(string g) =>
        _queue.State.Steps.FirstOrDefault(x => x.Group == g)?.GroupName is { Length: > 0 } n ? n : "一起添加的步骤";

    /// <summary>"before X" for the row a move puts things in front of, naming a group by its heading.</summary>
    string BeforeText(int to)
    {
        var steps = _queue.State.Steps;
        if (to >= steps.Count) return "列表末尾";
        Step n = steps[to];
        return n.Group.Length > 0 && (to == 0 || steps[to - 1].Group != n.Group) ? $"分组「{GroupTitle(n.Group)}」之前" : $"{Queue.Label(n)}之前";
    }

    /// <summary>While dragging: says in the preview where the drop would go, and tints the heading of a group it would join.</summary>
    void ShowDropPlace(Vector2 at, int[] rows)
    {
        if (_dragNote == null) return;
        var steps = _queue.State.Steps;
        TreeItem? item = _table.GetItemAtPosition(at);
        // One step: over a heading the row has three parts (above it, into the group, below it); over a step only two
        // (before it, after it), so the line is always where it lands and each part is half a row, not a quarter.
        if (_dragOne)
            _table.DropModeFlags = (int)Tree.DropModeFlagsEnum.Inbetween | (GroupOf(item).Length > 0 ? (int)Tree.DropModeFlagsEnum.OnItem : 0);
        int section = _table.GetDropSectionAtPosition(at);
        string text, into = "";
        if (_dragOne && rows.Length == 1 && rows[0] >= 0 && rows[0] < steps.Count)
        {
            int row = rows[0];
            Step s = steps[row];
            var (to, g) = DropPlace(item, section);
            into = g;
            if (s.Group == g && (to == row || to == row + 1)) text = "保持原位";
            else if (g.Length > 0)
            {
                var gr = _queue.GroupRows(g).Where(r => r != row).ToList();
                string where = gr.Count == 0 || to <= gr[0] ? "，顶部" : to > gr[^1] ? "，末尾" : $"，{BeforeText(to)}";
                text = $"移入分组「{GroupTitle(g)}」{where}";
            }
            else if (s.Group.Length > 0)
            {
                var gr = _queue.GroupRows(s.Group);
                text = to <= gr[0] ? $"移出分组「{GroupTitle(s.Group)}」，置于组上方"
                    : to > gr[^1] ? $"移出分组「{GroupTitle(s.Group)}」，{BeforeText(to)}" : $"移出分组「{GroupTitle(s.Group)}」";
            }
            else text = BeforeText(to);
        }
        else
        {
            int to = ManyPlace(item, section);
            bool together = rows.Length > 0 && rows[^1] - rows[0] == rows.Length - 1;
            text = together && to >= rows[0] && to <= rows[^1] + 1 ? "保持原位" : BeforeText(Queue.Snap(steps, to, to < rows[0]));
        }
        // Held on a folded heading's middle: say it will open, and time the hold (DragFrame opens it).
        string held = item != null && GroupOf(item) is { Length: > 0 } hh && section == 0 && _groups.IsFolded(hh) ? hh : "";
        if (held != _hoverGroup) { _hoverGroup = held; _hoverSince = Time.GetTicksMsec() / 1000.0; }
        if (held.Length > 0) text += "（按住此处可展开）";
        _dragNote.Text = "\u2192 " + text;
        TreeItem? heading = null;
        if (into.Length > 0)
            for (TreeItem? it = _table.GetRoot()?.GetFirstChild(); it != null && heading == null; it = it.GetNext())
                if (GroupOf(it) == into) heading = it;
        Tint(heading);
    }

    void Tint(TreeItem? heading)
    {
        if (heading == _tinted) return;
        if (_tinted != null && GodotObject.IsInstanceValid(_tinted)) for (int c = 0; c < _table.Columns; c++) _tinted.ClearCustomBgColor(c);
        _tinted = heading;
        if (heading != null) for (int c = 0; c < _table.Columns; c++) heading.SetCustomBgColor(c, new Color(Kit.Gold.R, Kit.Gold.G, Kit.Gold.B, 0.22f));
    }

    /// <summary>
    /// Where one dragged step lands: the row to put it before (in the list as it is now) and the group it joins ("" for
    /// none). Inside a group means on its heading (to the end), just under its heading, or among its steps; above the
    /// heading or below its last step is outside it.
    /// </summary>
    (int To, string Group) DropPlace(TreeItem? item, int section)
    {
        var steps = _queue.State.Steps;
        if (item == null) return (steps.Count, "");
        if (GroupOf(item) is { Length: > 0 } hg)
        {
            var gr = _queue.GroupRows(hg);
            if (gr.Count == 0) return (steps.Count, "");
            // Above the heading: before the group. On it: into the group, at its end. Below it: at the group's top
            // when its steps show; when it's folded, the line under it means after the group.
            if (section < 0) return (gr[0], "");
            if (section == 0) return (gr[^1] + 1, hg);
            return _groups.IsFolded(hg) ? (gr[^1] + 1, "") : (gr[0], hg);
        }
        if (item.GetMetadata(0).VariantType == Variant.Type.Nil) return (steps.Count, "");
        int t = item.GetMetadata(0).AsInt32();
        if (t < 0 || t >= steps.Count) return (steps.Count, "");
        string g = steps[t].Group;
        if (section < 0) return (t, g);
        // Below a step: inside its group, except below the group's last step, which is outside it.
        bool last = g.Length > 0 && (t + 1 >= steps.Count || steps[t + 1].Group != g);
        return (t + 1, last ? "" : g);
    }

    // Steps whose action is locked with nothing before them that opens it: the queue would skip them where they are.
    // After: the step that, once run, opens it (to move it below), or -1. CanOpen: Course can plan what opens it.
    readonly Dictionary<Step, (string Left, int After, bool CanOpen)> _outOfOrder = new();
    double _orderAt;
    int _orderSig;   // the steps the order was last checked for

    void CheckOrder(Game? game)
    {
        _outOfOrder.Clear();
        _orderAt = Time.GetTicksMsec() / 1000.0 + 5;
        if (game == null) return;
        var steps = _queue.State.Steps;
        for (int i = 0; i < steps.Count; i++)
        {
            Step s = steps[i];
            if (s.Done || s.PassedOver || (s.IsBest && s.Action.Target != Starter.BestTarget) || s.IsSlayer || s.IsSell || s.IsShop || s.IsOpen || s.IsBury) continue;
            if (!Opener.IsShut(game, s.Action)) continue;
            string left = Opener.Uncovered(game, s.Action, steps.Take(i));
            if (left.Length == 0) continue;
            int after = -1;
            for (int j = i + 1; j < steps.Count && after < 0; j++)
                if (Opener.Uncovered(game, s.Action, steps.Take(j + 1).Where(x => x != s)).Length == 0) after = j;
            _outOfOrder[s] = (left, after, after < 0 && Opener.Steps(game, s.Action) is { Count: > 0 });
        }
    }

    /// <summary>Moves a locked step to just after the step that opens it.</summary>
    void MoveAfterOpeners(int i)
    {
        if (!_outOfOrder.TryGetValue(_queue.State.Steps[i], out var lk) || lk.After < 0) return;
        // Taken out first, the opener moves up one: its old index is the place right after it.
        AfterMove(_queue.MoveManyTo(new[] { i }, lk.After), false);
    }

    /// <summary>Puts the steps that open a locked step right before it.</summary>
    void MakeNeedsFirst(int i)
    {
        if (KitGame.Current is not Game game) return;
        Step step = _queue.State.Steps[i];
        int added = _queue.MakeNeedsFirst(game, step);
        if (added == 0) return;
        _selected = _queue.State.Steps.IndexOf(step);
        Rebuild();
    }

    void AddOpeners(int i)
    {
        Game? game = KitGame.Current;
        if (game == null) return;
        Step step = _queue.State.Steps[i];
        List<Step>? open = Opener.Steps(game, step.Action);
        if (open is not { Count: > 0 }) return;
        if (step.Group.Length > 0)
        {
            // Inside its group, right before it (a plain insert would land after the group).
            foreach (Step o in open) { o.Group = step.Group; o.GroupName = step.GroupName; }
            _queue.InsertInGroup(i, open);
            _selStep = step;
        }
        else
        {
            Step grouped = step.Copy();
            Queue.AsGroup(open.Append(grouped), $"{Queue.Label(step)}，{step.GoalText()}");
            _queue.Replace(i, grouped);
            _queue.Insert(i, open);
            _selStep = grouped;
        }
        Rebuild();
    }

    /// <summary>The queue is on a step (running, or paused part way), so there is one to stop.</summary>
    bool CanStop => (_queue.State.Running || _queue.CanResume) && _queue.CurrentSteps().Any();

    void Rebuild()
    {
        var st = _queue.State;
        _run.Text = st.Running ? "暂停" : _queue.CanResume ? "继续" : "开始";
        _run.TooltipText = st.Running ? "停在当前位置。按「继续」会以同一步骤继续，保留其计数与计时。"
            : _queue.CanResume ? "从暂停处继续。要从头开始，请对第 1 步使用「从此处开始」。"
            : "从顶部开始运行这些步骤。";
        _stop.Visible = CanStop;
        _undo.Disabled = _queue.UndoWhat.Length == 0;
        _undo.TooltipText = _queue.UndoWhat.Length == 0 ? "没有可撤销的操作" : "撤销：" + _queue.UndoWhat;
        RefreshQueuePick();
        // Loading a queue or Undo can change the idle action: show it.
        if (KitGame.Current is Game ig && !SameAction(_idleShownFor, st.Idle))
        {
            _idleShownFor = st.Idle;
            if (!SameAction(_idle.Selected, st.Idle)) { _idle.Fill(ig); _idle.Show(st.Idle); }
        }
        if (st.Running && !_tabPinned && _panels.Any(p => p.Visible)) ShowTab(-1);
        if (_tab == 3 && _panels[3].Visible) RefreshHistory();
        UpdateHistoryBadge();
        if (_tab == 2 && _panels[2].Visible) RefreshCurrent();

        // Rows are updated in place (Kit.Rows), so the list keeps its scroll position while the queue runs.
        // A group gets a heading row above its steps; groups start folded, showing only the heading.
        if (!ReferenceEquals(_groupsFor, st)) { _groupsFor = st; _groups.Clear(); }
        else _groups.Prune(st.Steps);
        // The running step stays in sight: its group opens when the queue reaches it.
        var running = new HashSet<Step>(st.Running ? _queue.CurrentSteps() : Enumerable.Empty<Step>());
        _groups.FollowRunning(running.FirstOrDefault(x => x.Group.Length > 0)?.Group ?? "");
        var shown = new List<(int Step, string Group)>();
        for (int i = 0; i < st.Steps.Count; i++)
        {
            string g = st.Steps[i].Group;
            if (g.Length > 0 && (i == 0 || st.Steps[i - 1].Group != g)) shown.Add((-1, g));
            if (g.Length == 0 || !_groups.IsFolded(g)) shown.Add((i, ""));
        }
        if (_selectedGroup.Length > 0 && !st.Steps.Any(x => x.Group == _selectedGroup)) _selectedGroup = "";
        // One blank row after the last: dropping on it puts steps at the very end, even when the list fills the table
        // (a folded group last has no "below it" of its own, and a full list leaves no empty space under the rows).
        TreeItem[] rows = Kit.Rows(_table, shown.Count + 1);
        Game? game = KitGame.Current;
        // The order check is the slow part (every locked step against every step before it). It runs when the steps
        // themselves change (added, removed, moved, edited, finished), and every 5 s for levels and unlocks gained;
        // not on every progress tick.
        int orderSig = 17;
        foreach (Step s in st.Steps)
            orderSig = unchecked(orderSig * 31 + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(s) * 4 + (s.Done ? 1 : 0) + (s.PassedOver ? 2 : 0));
        if (orderSig != _orderSig || Time.GetTicksMsec() / 1000.0 >= _orderAt) { _orderSig = orderSig; CheckOrder(game); }
        var current = running;
        int sel = _selected;
        for (int d = 0; d < shown.Count; d++)
        {
            TreeItem row = rows[d];
            while (row.GetButtonCount(0) > 0) row.EraseButton(0, 0);
            row.SetMetadata(1, default(Variant));
            if (shown[d].Step < 0) { GroupRow(row, shown[d].Group, game, current); continue; }
            int i = shown[d].Step;
            Step s = st.Steps[i];
            row.SetMetadata(0, i);
            row.SetCellMode(0, TreeItem.TreeCellMode.Check);
            row.SetEditable(0, true);
            row.SetChecked(0, _ticked.Contains(i));
            row.SetText(0, (i + 1).ToString());
            if (game != null)
            {
                Texture2D? icon = (s.IsSell || s.IsShop || s.IsOpen || s.IsBury) && s.Item.Length > 0 && s.Item != PrayerCare.AnyBones ? Catalog.ItemIcon(game, s.Item) : s.IsBury ? null : Catalog.ActionIcon(game, s.Effective);
                row.SetIcon(1, Kit.Icon(icon));
            }
            string extra = DoExtra(game, s);
            string indent = s.Group.Length > 0 ? "      " : "";
            row.SetText(1, indent + Queue.Label(s) + extra);
            if (extra.Length > 0) row.SetTooltipText(1, "此步骤开始时将设置：" + extra.TrimStart(','));
            string ends = s.GoalText() + (s.OnlyIf.Count > 0 ? $"（{s.ConditionText()}）" : "");
            row.SetText(2, ends);
            row.SetTooltipText(2, s.Or.Count > 0 || s.OnlyIf.Count > 0
                ? string.Join("\n", s.Goals.Select((g, n) => (n == 0 ? "目标：" : "或 ") + g.Text(s)).Concat(s.OnlyIf.Select((c, n) => (n == 0 ? "仅当 " : "且 ") + c.Text())))
                  + (s.OnlyIf.Count > 0 ? s.IfNot == IfNot.Wait ? "\n否则等待" : "\n否则跳过" : "")
                : "");
            string state = StateText(game, s, current.Contains(s));
            row.SetText(3, state);
            row.SetTooltipText(3, StateTip(s, state));
            row.SetCustomColor(0, Kit.Dim);
            row.SetCustomColor(3, StateColor(s));
            if (s.Done) { row.SetCustomColor(1, Kit.Dim); row.SetCustomColor(2, Kit.Dim); }
            if (current.Contains(s)) for (int col = 0; col < 4; col++) row.SetCustomBgColor(col, s_currentRow);
            if (i == sel && _selectedGroup.Length == 0) row.Select(0); else row.Deselect(0);
        }
        if (shown.Count > 0)
        {
            TreeItem end = rows[shown.Count];
            while (end.GetButtonCount(0) > 0) end.EraseButton(0, 0);
            end.SetCellMode(0, TreeItem.TreeCellMode.String);
            end.SetEditable(0, false);
            end.SetMetadata(0, default(Variant));
            end.SetMetadata(1, default(Variant));
            for (int col = 0; col < 4; col++) { end.SetText(col, ""); end.SetSelectable(col, false); }
            end.Deselect(0);
            end.SetTooltipText(2, "");
            end.SetTooltipText(1, "把步骤拖放到此处，置于列表末尾");
        }
        UpdateTickHint();
        if (st.Steps.Count == 0)
        {
            TreeItem hint = rows[0];
            while (hint.GetButtonCount(0) > 0) hint.EraseButton(0, 0);
            hint.SetCellMode(0, TreeItem.TreeCellMode.String);
            hint.SetEditable(0, false);
            hint.SetMetadata(0, default(Variant));
            hint.SetMetadata(1, default(Variant));
            for (int col = 0; col < 4; col++) hint.SetText(col, "");
            hint.SetText(1, game == null ? "载入角色后才能选择动作。" : "还没有步骤。请在上方添加步骤或规划物品。");
            hint.SetCustomColor(1, Kit.Dim);
            for (int col = 0; col < 4; col++) hint.SetSelectable(col, false);
        }
        _finishAt = 0;   // the steps changed
        UpdateStatus();
    }

    /// <summary>For combat steps: the loadout, weapon and stance the step sets up.</summary>
    string DoExtra(Game? game, Step s)
    {
        var st = _queue.State;
        if (game == null || !st.AutoGear) return "";
        if (_queue.SetOf(s) is BeltSet bs) return $"，工具带「{bs.Name}」";
        if (!Gear.IsCombat(game, s.Action.Entity)) return "";
        string? g = Gear.Wanted(game, st, s);
        return (g != null ? $"，穿戴 {Gear.Name(game, g)}" : "") + CombatText(game, s);
    }

    static Button WithTip(Button b, string tip) { b.TooltipText = tip; return b; }

    string SelectedBelt => _belt.Selected < 0 ? "" : _belt.GetItemMetadata(_belt.Selected).AsString();

    string _beltSkill = "";

    void OpenBelts()
    {
        _tabPinned = true;
        ShowTab(5);
        if (_beltSkill.Length > 0) _beltEditor.ShowSkill(_beltSkill);
    }

    void FillBelt(string skill, string select)
    {
        _belt.Clear();
        BeltSet? def = _queue.State.Belts.FirstOrDefault(b => b.Skill == skill && b.Default);
        if (def != null)
        {
            // No set of its own: the skill's default goes on.
            _belt.AddItem($"技能默认套装（{def.Name}）");
            _belt.SetItemMetadata(0, "");
            _belt.AddItem("保持工具带原样");
            _belt.SetItemMetadata(1, Belts.Leave);
            _belt.Select(select == Belts.Leave ? 1 : 0);
        }
        else
        {
            _belt.AddItem("保持工具带原样");
            _belt.SetItemMetadata(0, "");
        }
        foreach (BeltSet b in _queue.State.Belts.Where(b => b.Skill == skill))
        {
            _belt.AddItem(b.Name + (b.Slots.Any(x => x.Refill > 0) ? "（可补充）" : ""));
            _belt.SetItemMetadata(_belt.ItemCount - 1, b.Id);
            if (b.Id == select) _belt.Select(_belt.ItemCount - 1);
        }
        if (_belt.Selected < 0) _belt.Select(0);
        bool none = _queue.State.Belts.All(b => b.Skill != skill);
        _belt.Visible = _beltEdit.Visible = !none;
        _beltNone.Visible = _beltMake.Visible = none;
        _beltSkill = skill;
        _beltNone.Text = $"还没有「{Catalog.Skills(KitGame.Current!).FirstOrDefault(k => k.Id == skill)?.Name ?? "该技能"}」的工具带套装，因此工具带保持原样。";
        _belt.TooltipText = "此步骤开始时装备的工具带套装。可在「工具带」标签页中制作套装；标记为技能默认套装的套装会应用于所有没有单独套装的步骤。";
    }

    static string CombatText(Game game, Step s)
    {
        string w = s.Weapon == CombatSetup.Best ? "，最佳武器" : s.Weapon.Length > 0 ? "，" + (Catalog.FindItem(game, s.Weapon)?.DisplayName.ToString() ?? "一把武器") : "";
        string st = s.Stance == CombatSetup.Best ? "，最佳姿态"
            : s.Stance.Length > 0 ? "，" + (CombatSetup.AllStances(game).FirstOrDefault(x => x.Id == s.Stance)?.DisplayName.ToString() ?? s.Stance) : "";
        var (lightIds, lightOnly) = CombatSetup.LightSetting(s.Light);
        string lit = s.Light == CombatSetup.NoLight ? "，无光照"
            : lightIds.Count > 0 ? "，使用 " + string.Join(" + ", lightIds.Select(id => Catalog.FindItem(game, id)?.DisplayName.ToString() ?? "某光源")) + (lightOnly ? "（仅此）" : "")
            : "";
        return (s.Weapon == CombatSetup.Best ? w + "与姿态" : w + st) + lit;
    }

    /// <summary>What Most GP or Fastest XP would pick now, best first, with its rate: so you can see why.</summary>
    // The summary is written again on every keystroke and pick in the form; the ranking behind "Top picks" (every action
    // of the skill scored) is kept for 2 seconds per skill and setting.
    static (string Key, double At, string Text) s_topPicks;

    static string TopPicks(Game game, Step s)
    {
        if (PlanData.Loaded == null) return "";
        string key = $"{game.CharacterName}|{s.Action.Entity}|{s.IsGold}|{s.Funding}|{s.UseRewardMode}";
        double now = Time.GetTicksMsec() / 1000.0;
        if (s_topPicks.Key == key && now - s_topPicks.At < 2) return s_topPicks.Text;
        string text = RankPicks(game, s);
        s_topPicks = (key, now, text);
        return text;
    }

    static string RankPicks(Game game, Step s)
    {
        var picks = s.IsGold
            ? Starter.GoldScored(game, s.Action.Entity, s.Funding).Take(5).Select(x => (x.Ref, Value: x.Gp, Unit: "金币")).ToList()
            : Starter.BestScored(game, s.Action.Entity, s.Funding, s.UseRewardMode).Take(5).Select(x => (x.Ref, Value: x.Xp, Unit: "经验")).ToList();
        if (picks.Count == 0)
            return s.Funding == Funding.Bank && !Opener.IsShut(game, s.Action)
                ? "。目前没有符合条件的动作：仓库里没有所需材料（选择「自行采集材料」即可获取）"
                : "。目前没有符合条件的动作";
        return "。当前首选：" + string.Join("，", picks.Select((x, i) =>
            $"{i + 1}. {x.Ref.Label}" + (double.IsNaN(x.Value) ? "" : $"（{x.Value:N0} {x.Unit}/小时）")));
    }

    string StateText(Game? game, Step s, bool current)
    {
        if (!current && !s.Done && _outOfOrder.TryGetValue(s, out var lk))
            return lk.After >= 0 ? $"已锁定：需先完成第 {lk.After + 1} 步" : "已锁定，前面没有解锁它的步骤";
        string progress = _queue.Progress(game, s);
        string state = s.PassedOver ? (s.PassedAfterStart ? "提前停止（队列从下方开始）" : "未运行（队列从下方开始）") : s.State.Length > 0 ? s.State : s.Done ? "已完成" : current ? "启动中" : "";
        return state.Length == 0 ? progress : progress.Length == 0 ? state : $"{state}  {progress}";
    }

    string StateTip(Step s, string state) =>
        !s.Done && _outOfOrder.TryGetValue(s, out var lk) && state.StartsWith("已锁定")
            ? $"需要 {lk.Left}。" + (lk.After >= 0
                ? $"第 {lk.After + 1} 步会解锁它，因此按现在的位置队列会跳过此步骤。右键单击它并选择「移到第 {lk.After + 1} 步之后」，或把它拖到下方。"
                : lk.CanOpen ? "前面没有解锁它的步骤，因此队列会跳过它。右键单击它并选择「把解锁它的步骤放到它前面」。"
                : "航线无法规划解锁它的途径（任务，或你需要的某件物品），因此在解锁前队列会跳过它。")
            : state;

    Color StateColor(Step s) =>
        !s.Done && !s.State.StartsWith("进行中") && _outOfOrder.ContainsKey(s) ? Kit.Gold :
        s.State.StartsWith("进行中") ? Kit.Good : s.State.StartsWith("等待") ? Kit.Gold : s.State == "已跳过" ? Kit.Bad : s.Done ? Kit.Dim : Kit.Text;

    void UpdateStatus()
    {
        var st = _queue.State;
        int done = st.Steps.Count(x => x.Done && !x.PassedOver);
        _status.Text = st.Running ? $"已完成 {done}/{st.Steps.Count}。{_queue.Status}"
            : st.Steps.Count == 0 ? "添加步骤，然后按「开始」。" : _queue.Status;
        int locked = _outOfOrder.Count(kv => !kv.Key.Done);
        if (locked > 0)
            _status.Text += (_status.Text.Length > 0 ? "  " : "") + $"{locked} 个步骤因金币不足而锁定在原位：右键单击以处理。";
        UpdateFinish();
        _idleNote.Text = st.Idle == null ? "未设置：队列等待或结束时，角色会继续做它原本在做的事。" : "";
        _idleNote.Visible = st.Idle == null;
    }

    /// <summary>When the whole queue should be done, every few seconds (it reads the planner's rates for each step).</summary>
    void UpdateFinish()
    {
        double now = Time.GetTicksMsec() / 1000.0;
        if (now < _finishAt) return;
        _finishAt = now + 5;
        var st = _queue.State;
        int left = st.Steps.Count(x => !x.Done && !x.PassedOver);
        if (KitGame.Current is not Game game || left == 0) { _finish.Visible = false; return; }
        var (hours, untimed) = _queue.TimeLeft(game);
        // Whether a condition will hold by then can't be known, so those steps are counted in.
        int maybe = st.Steps.Count(x => !x.Done && !x.PassedOver && !x.Begun && x.OnlyIf.Count > 0);
        string again = (maybe == 0 ? "" : maybe == 1 ? " 将 1 个带条件的步骤按会运行计入。" : $" 将 {maybe} 个带条件的步骤按会运行计入。")
            + (st.Loop ? "之后会重新开始。" : "");
        string why = untimed == 0 ? "" : $"{untimed} 个步骤无法估算（金币目标、按等级的战斗或扒窃、尚未运行满一分钟的战斗、等待观测）";
        DateTime at = DateTime.Now.AddHours(hours);
        string when = at.Date == DateTime.Today ? at.ToString("HH:mm") : at.ToString("M月d日 HH:mm");
        _finish.Text = untimed == 0
            ? $"整个队列：约 {Duration(hours)}，预计在 {when} 完成。{again}"
            : hours > 0 ? $"整个队列：至少 {Duration(hours)}（不早于 {when}）；{why}。{again}"
            : $"整个队列：{why}。{again}";
        _finish.Visible = true;
    }

    double _nextTick;

    /// <summary>Called every frame; refreshes the live columns a few times a second while open.</summary>
    public void Tick()
    {
        if (!_win.Visible) return;
        DragFrame();
        double now = Time.GetTicksMsec() / 1000.0;
        if (now < _nextTick) return;
        _nextTick = now + 0.3;

        Game? game = KitGame.Current;
        if (game != null && _do.IsEmpty) { OnOpened(); return; }   // a character was loaded while the window was open
        if (_tab == 1 && _panels[1].Visible && _planItem.SelectedId == null && PlanData.Loaded != null) FillPlanItems();

        if (now >= _orderAt) CheckOrder(game);   // levels and unlocks change while you play
        TreeItem? row = _table.GetRoot()?.GetFirstChild();
        var current = new HashSet<Step>(_queue.State.Running ? _queue.CurrentSteps() : Enumerable.Empty<Step>());
        while (row != null)
        {
            Variant meta = row.GetMetadata(0);
            int i = meta.VariantType == Variant.Type.Nil ? -1 : meta.AsInt32();
            if (GroupOf(row) is { Length: > 0 } g) GroupRow(row, g, game, current);
            else if (i >= 0 && i < _queue.State.Steps.Count)
            {
                Step s = _queue.State.Steps[i];
                row.SetText(1, (s.Group.Length > 0 ? "      " : "") + Queue.Label(s) + DoExtra(game, s));
                string state = StateText(game, s, current.Contains(s));
                row.SetText(3, state);
                row.SetTooltipText(3, StateTip(s, state));
                row.SetCustomColor(3, StateColor(s));
            }
            row = row.GetNext();
        }
        UpdateStatus();
    }
}

/// <summary>Skill dropdown (with icons) and a searchable action list, filled from the running game.</summary>
sealed class ActionPicker
{
    const string SellId = "*sell", OpenId = "*open", BuryId = PrayerCare.Entity, NoneId = "*none", AnyId = Starter.AnyEntity;
    readonly bool _allowNone, _allowSell, _allowBest;
    List<SkillChoice> _skills = new();
    readonly List<string> _skillIds = new();

    public OptionButton SkillBox { get; } = new() { CustomMinimumSize = new Vector2(170, 0) };
    public SearchPicker ActionPick { get; } = new(240) { Placeholder = "选择动作" };
    public event Action? Changed;

    public ActionPicker(bool allowNone = false, bool allowSell = false, bool allowBest = false)
    {
        _allowNone = allowNone;
        _allowSell = allowSell;
        _allowBest = allowBest;
        SkillBox.ItemSelected += _ => { FillActions(); Changed?.Invoke(); };
        ActionPick.Picked += _ => Changed?.Invoke();
    }

    string? SkillId => SkillBox.Selected >= 0 && SkillBox.Selected < _skillIds.Count ? _skillIds[SkillBox.Selected] : null;
    SkillChoice? Skill => _skills.FirstOrDefault(s => s.Id == SkillId);

    public bool IsSell => SkillId == SellId;
    public bool IsOpen => SkillId == OpenId;
    public bool IsBury => SkillId == BuryId;
    /// <summary>Sell, Open or Bury from bank: an item in the bank, no action.</summary>
    public bool IsBank => IsSell || IsOpen || IsBury;
    public bool IsBest => IsAny || IsTech || IsMastery || ActionPick.SelectedId == Starter.BestTarget || ActionPick.SelectedId == Starter.GoldTarget;
    public bool IsMastery => ActionPick.SelectedId == Mastery.Target;
    public bool IsTech => ActionPick.SelectedId?.StartsWith(Finesse.TechPrefix) == true;
    public ActiveAgilityTechnique? SelectedTech =>
        IsTech && KitGame.Current is { } g ? Finesse.Technique(g, ActionPick.SelectedId![Finesse.TechPrefix.Length..]) : null;
    public bool IsGold => IsAny || ActionPick.SelectedId == Starter.GoldTarget;
    public bool IsAny => SkillId == AnyId;
    public bool IsSlayer => ActionPick.SelectedId == Slayer.Target;
    public bool IsEmpty => _skills.Count == 0;

    public ActionChoice? SelectedChoice => Skill?.Actions.FirstOrDefault(a => Key(a.Ref) == ActionPick.SelectedId);

    public ActionRef? Selected
    {
        get
        {
            if (IsAny) return new ActionRef { Entity = Starter.AnyEntity, Target = Starter.GoldTarget, Label = "最多金币：任意技能" };
            SkillChoice? s = Skill;
            if (s == null) return null;
            if (IsGold) return new ActionRef { Entity = s.Id, Target = Starter.GoldTarget, Label = $"最多金币：{s.Name}" };
            if (SelectedTech is { } tech) return Finesse.TechRef(s.Id, tech);
            if (IsMastery) return new ActionRef { Entity = s.Id, Target = Mastery.Target, Label = $"{s.Name}：精通等级任务" };
            if (IsBest) return new ActionRef { Entity = s.Id, Target = Starter.BestTarget, Label = $"训练 {s.Name}" };
            if (IsSlayer) return new ActionRef { Entity = s.Id, Target = Slayer.Target, Label = "屠杀者任务" };
            return SelectedChoice?.Ref;
        }
    }

    static string Key(ActionRef r) => r.Area.Length > 0 && r.Area != r.Target ? r.Target + "@" + r.Area : r.Target;

    /// <summary>Fills the lists once per character: another character (or a reloaded save) gets its own skills, locks,
    /// "needs" notes and Mastery ranks, keeping the selected skill when it has it.</summary>
    public void Fill(Game game)
    {
        List<SkillChoice> skills = Catalog.Skills(game);
        if (ReferenceEquals(skills, _skills)) return;
        string? keep = _skills.Count > 0 ? SkillId : null;
        _skills = skills;
        SkillBox.Clear();
        _skillIds.Clear();
        if (_allowNone) { SkillBox.AddItem("无"); _skillIds.Add(NoneId); }
        if (_allowSell) { SkillBox.AddItem("从仓库出售"); _skillIds.Add(SellId); SkillBox.AddItem("从仓库打开"); _skillIds.Add(OpenId); SkillBox.AddItem("埋葬骨头以补充祝祭点"); _skillIds.Add(BuryId); }
        if (_allowBest) { SkillBox.AddItem("任意技能（最多金币）"); _skillIds.Add(AnyId); }
        foreach (var s in _skills)
        {
            Texture2D? icon = Kit.Icon(s.Icon, 18);
            if (icon != null) SkillBox.AddIconItem(icon, s.Name); else SkillBox.AddItem(s.Name);
            _skillIds.Add(s.Id);
        }
        int first = _allowSell ? 2 : 0;
        int kept = keep != null ? _skillIds.IndexOf(keep) : -1;
        if (kept >= 0) SkillBox.Select(kept);
        else if (SkillBox.ItemCount > first) SkillBox.Select(first);
        FillActions();
    }

    void FillActions()
    {
        SkillChoice? s = Skill;
        ActionPick.Visible = !IsBank && SkillId != NoneId && !IsAny;
        if (s == null) { ActionPick.SetItems(Enumerable.Empty<PickItem>()); return; }
        var picks = new List<PickItem>();
        if (_allowBest) picks.Add(new PickItem(Starter.BestTarget, "最快经验（随等级切换）", s.Icon, Note: "训练"));
        if (_allowBest && !Gear.IsCombat(KitGame.Current!, s.Id)) picks.Add(new PickItem(Starter.GoldTarget, "最多金币（随等级切换）", s.Icon, Note: "金币"));
        if (_allowBest && Gear.IsCombat(KitGame.Current!, s.Id)) picks.Add(new PickItem(Slayer.Target, "屠杀者任务（跟随你的任务）", s.Icon, Note: "屠杀者"));
        if (_allowBest && Mastery.Guild(KitGame.Current!, s.Id) is { } guild)
            picks.Add(new PickItem(Mastery.Target, "精通等级任务（优先做单位时间得分最高的）", s.Icon, Note: guild.CurrentRank.DisplayName.ToString()));
        if (_allowBest && Finesse.Agility(KitGame.Current!)?.Entity.Id == s.Id)
            foreach (var t in Finesse.Techniques(KitGame.Current!))
                picks.Add(new PickItem(Finesse.TechPrefix + t.Technique.Id, $"训练{t.Technique.DisplayName}技巧（等级 {t.Experience.Level}/{t.Experience.LevelCap}）", s.Icon, Note: "技巧"));
        Game? game = KitGame.Current;
        picks.AddRange(s.Actions.Select(a => Pick(game, a)));
        // Default to the best action you can do now.
        string? best = s.Actions.LastOrDefault(a => !a.LockedNow || (game != null && Toolbelt.Usable(game, a))) is ActionChoice open ? Key(open.Ref) : null;
        ActionPick.SetItems(picks, best);
    }

    /// <summary>
    /// An action in the list: open; open once the step puts toolbelt items from the bank in place ("puts on Fire Wizard
    /// Hat"); or dimmed with what it needs ("needs Thieving Level 36") instead of a bare "locked".
    /// </summary>
    PickItem Pick(Game? game, ActionChoice a)
    {
        string id = Key(a.Ref);
        if (!a.LockedNow) return new PickItem(id, a.Name, a.Icon);
        if (a.Key != null && Catalog.QuestOnly(a.Key)) return new PickItem(id, a.Name, a.Icon, true, "需要完成相关任务");
        if (game == null) return new PickItem(id, a.Name, a.Icon, true, "已锁定");
        if (Toolbelt.Usable(game, a))
            return new PickItem(id, a.Name, a.Icon, false, "会装上 " + string.Join("，", Toolbelt.Missing(game, a.Ref).Select(n => n.Condition.Item.DisplayName.ToString())));
        string why = Catalog.Shut(game, a.Ref);
        return new PickItem(id, a.Name, a.Icon, true, why.StartsWith("需要 ") && why.Length <= 70 ? why : "已锁定");
    }

    /// <summary>Selects an action in the pickers, or "Nothing".</summary>
    public void Show(ActionRef? r)
    {
        if (r == null) { if (_allowNone && SkillBox.ItemCount > 0) { SkillBox.Select(0); FillActions(); } return; }
        int si = _skillIds.IndexOf(r.Entity == Starter.SellEntity ? SellId : r.Entity == Starter.OpenEntity ? OpenId : r.Entity == PrayerCare.Entity ? BuryId : r.Entity);
        if (si < 0) return;
        SkillBox.Select(si);
        FillActions();
        ActionPick.Select(r.Target is Starter.BestTarget or Starter.GoldTarget or Slayer.Target or Mastery.Target || r.Target.StartsWith(Finesse.TechPrefix) ? r.Target : Key(r));
    }

    public void UseCurrent()
    {
        Game? game = KitGame.Current;
        if (game == null) return;
        Fill(game);
        Show(Starter.Current(game));
        Changed?.Invoke();
    }
}

/// <summary>
/// Ticked steps, kept as the steps themselves and read as row numbers of where they are now. A step that leaves the
/// queue drops out of the ticks.
/// </summary>
sealed class TickSet : IEnumerable<int>
{
    readonly Func<List<Step>> _steps;
    readonly HashSet<Step> _set = new(ReferenceEqualityComparer.Instance);

    public TickSet(Func<List<Step>> steps) => _steps = steps;

    public int Count => _steps().Count(_set.Contains);

    public bool Contains(int row)
    {
        List<Step> list = _steps();
        return row >= 0 && row < list.Count && _set.Contains(list[row]);
    }

    public void Add(int row)
    {
        List<Step> list = _steps();
        if (row >= 0 && row < list.Count) _set.Add(list[row]);
    }

    public void Remove(int row)
    {
        List<Step> list = _steps();
        if (row >= 0 && row < list.Count) _set.Remove(list[row]);
    }

    public void Clear() => _set.Clear();

    /// <summary>Ticks exactly these rows.</summary>
    public void Set(IEnumerable<int> rows)
    {
        _set.Clear();
        foreach (int row in rows) Add(row);
    }

    public IEnumerator<int> GetEnumerator()
    {
        List<Step> list = _steps();
        for (int row = 0; row < list.Count; row++)
            if (_set.Contains(list[row])) yield return row;
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
