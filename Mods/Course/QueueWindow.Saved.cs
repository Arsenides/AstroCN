using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using Godot;
using MelvorModLoader;
using Astrolabe.UI;

namespace Astrolabe.Course;

/// <summary>
/// The Saved and shared tab: the current queue (saved or changed), your saved queues with what's in each, and share
/// codes with a look at what a pasted code holds before it goes anywhere.
/// </summary>
sealed partial class QueueWindow
{
    Label _curName = null!, _curSteps = null!, _curChanged = null!;
    Button _curSave = null!;
    HBoxContainer _nameRow = null!;
    Label _nameAsk = null!;
    LineEdit _nameEdit = null!;
    Button _nameOk = null!;
    Action<string>? _nameDone;
    string _nameKeep = "";        // the name the box started with (renaming to the same name does nothing)
    Tree _savedTable = null!;
    Label _savedTitle = null!, _savedSteps = null!, _savedMeta = null!;
    Control _savedButtons = null!;
    Button _savedDelete = null!;
    string? _savedPick;
    LineEdit _codeEdit = null!;
    Label _codePreview = null!, _shareNote = null!;
    Control _codeButtons = null!;
    List<Step> _codeSteps = new();
    bool _codeLoops;   // the pasted code's queue loops: kept when it is saved as a new queue

    void BuildSaved(VBoxContainer box)
    {
        // The queue you have now.
        _curName = Kit.Label("", null, 15);
        _curSteps = Kit.Label("", null, 13, "Dim");
        _curChanged = Kit.Label("", Kit.Gold, 13);
        _curSave = Kit.Btn("保存", SaveCurrent, action: true);
        box.AddChild(Kit.Row(Field("当前"), _curName, _curSteps, _curChanged, Kit.Spacer(), _curSave,
            WithTip(Kit.Btn("另存为新队列", () => AskName("将当前队列保存为", "", "保存", n => { _queue.SaveAs(n); _savedPick = n; Note($"已保存为「{n}」。"); })),
                "用新名称另存一份；原来的已保存队列保持不变")));

        // One line for naming things: save as, rename, save a code.
        _nameAsk = Kit.Label("", null, 13, "Dim");
        _nameEdit = new LineEdit { CustomMinimumSize = new Vector2(320, 0), PlaceholderText = "名称" };
        _nameEdit.TextChanged += _ => NameCheck();
        _nameEdit.TextSubmitted += _ => NameOk();
        _nameOk = Kit.Btn("保存", NameOk, action: true);
        _nameRow = Kit.Row(_nameAsk, _nameEdit, _nameOk, Kit.Btn("取消", () => _nameRow.Visible = false));
        _nameRow.Visible = false;
        box.AddChild(Indent(_nameRow, 46));

        // Saved queues on the left, the picked one on the right.
        _savedTable = MakeTable(new[] { "已保存的队列", "步骤", "保存时间" }, new[] { 200, 56, 90 }, 0, 190,
            expandCols: new[] { 0 }, ratios: new[] { 1, 0, 0 });
        _savedTable.CustomMinimumSize = new Vector2(380, 190);
        _savedTable.ItemSelected += () => { _savedPick = _savedTable.GetSelected()?.GetMetadata(0).AsString(); ShowSaved(); };
        _savedTable.ItemActivated += () => { if (_savedPick != null) LoadPicked(); };

        var detail = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        detail.AddThemeConstantOverride("separation", 6);
        _savedTitle = Kit.Label("", null, 15, "Heading");
        _savedSteps = Kit.Label("", null, 13);
        _savedSteps.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _savedSteps.CustomMinimumSize = new Vector2(420, 0);
        _savedMeta = Kit.Label("", null, 12, "Dim");
        _savedMeta.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _savedMeta.CustomMinimumSize = new Vector2(420, 0);
        _savedDelete = Ask("删除", "再按一次即删除", () => Picked(n => { _queue.DeleteSaved(n); _savedPick = null; Note($"已删除「{n}」。"); }));
        var buttons = new VBoxContainer();
        buttons.AddThemeConstantOverride("separation", 4);
        buttons.AddChild(Kit.Row(
            WithTip(Kit.Btn("载入", LoadPicked, action: true), "用这个队列替换当前队列（撤销可恢复你自己原来的队列）"),
            WithTip(Kit.Btn("添加到我的队列", () => Picked(n => { _queue.AddSaved(n); Note($"已将「{n}」的步骤添加到当前队列末尾，撤销即可移除。"); })), "把它的步骤接在当前队列的步骤之后。当前队列的名称不变。"),
            WithTip(Kit.Btn("复制代码", () => Picked(CopySavedCode)), "复制这个已保存队列的分享代码"),
            WithTip(Kit.Btn("重命名", () => Picked(n => AskName("重命名为", n, "重命名", to => { _queue.RenameSaved(n, to); _savedPick = to; Note($"已重命名为「{to}」。"); }))), "给它起个新名字"),
            _savedDelete));
        buttons.AddChild(Kit.Label("「载入」会替换当前队列并停止它。撤销可恢复你原来的队列。", null, 12, "Dim"));
        _savedButtons = buttons;
        detail.AddChild(_savedTitle);
        detail.AddChild(_savedSteps);
        detail.AddChild(_savedMeta);
        detail.AddChild(buttons);
        var split = Kit.Row(_savedTable, detail);
        split.AddThemeConstantOverride("separation", 14);
        box.AddChild(split);

        // Share codes: paste one to see what's in it, then pick what to do with it.
        box.AddChild(Kit.Label("Share codes", null, 15, "Heading"));
        _codeEdit = new LineEdit { PlaceholderText = "Paste a code here (they start with CRS1: or CRS2:)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _codeEdit.TextChanged += _ => ReadCode();
        box.AddChild(Kit.Row(_codeEdit,
            WithTip(Kit.Btn("粘贴", () => { _codeEdit.Text = DisplayServer.ClipboardGet().Trim(); ReadCode(); }), "粘贴你复制的代码"),
            WithTip(Kit.Btn("把当前队列复制为代码", CopyCode), "复制当前队列的代码，用于分享或留存")));
        _codePreview = Hint("");
        _codePreview.CustomMinimumSize = new Vector2(860, 0);
        box.AddChild(_codePreview);
        _codeButtons = Kit.Row(
            WithTip(Kit.Btn("添加到我的队列", () => UseCode(add: true)), "把代码里的步骤接在当前队列之后"),
            WithTip(Kit.Btn("替换我的队列", () => UseCode(add: false)), "只使用代码里的步骤（撤销可恢复你原来的队列）"),
            WithTip(Kit.Btn("另存为新队列", () => AskName("将代码保存为", "", "保存", n => { _queue.SaveStepsAs(n, _codeSteps, _codeLoops); _savedPick = n; Note($"已将代码保存为「{n}」。"); })),
                "把它存入已保存队列，但不改动当前队列"));
        _codeButtons.Visible = false;
        box.AddChild(_codeButtons);
        box.AddChild(Kit.Label("代码也可以来自星盘 wiki 上的规划器（「发送到航线」）。已保存的队列由你所有角色共享。", null, 12, "Dim"));
        _shareNote = Kit.Label("", Kit.Good, 13);
        box.AddChild(_shareNote);
    }

    /// <summary>A button that asks first: the first press says <paramref name="ask"/>, a second within 4 seconds does it.</summary>
    internal static Button Ask(string text, string ask, Action act)
    {
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        int armed = 0;
        b.Pressed += () =>
        {
            if (armed == 0 || b.Text != ask)
            {
                int me = ++armed;
                string was = b.Text;
                b.Text = ask;
                b.GetTree().CreateTimer(4).Timeout += () => { if (armed == me && GodotObject.IsInstanceValid(b)) { b.Text = was; armed = 0; } };
                return;
            }
            armed = 0;
            b.Text = text;
            act();
        };
        return b;
    }

    void Note(string text)
    {
        _shareNote.Text = text;
        _shareNote.AddThemeColorOverride("font_color", Kit.Good);
        RefreshSaved();
    }

    void Picked(Action<string> act) { if (_savedPick != null) act(_savedPick); }

    void LoadPicked() => Picked(n => { _queue.LoadSaved(n); Note($"已载入「{n}」。撤销可恢复你上一个队列。"); });

    void SaveCurrent()
    {
        if (_queue.State.Name.Length == 0) { AskName("将当前队列保存为", "", "保存", n => { _queue.SaveAs(n); _savedPick = n; Note($"已保存为「{n}」。"); }); return; }
        string n = _queue.State.Name;
        _queue.SaveAs(n);
        _savedPick = n;
        Note($"已保存「{n}」。");
    }

    void AskName(string ask, string start, string ok, Action<string> done)
    {
        _nameAsk.Text = ask;
        _nameEdit.Text = start;
        _nameKeep = start;
        _nameOkText = ok;
        _nameDone = done;
        _nameRow.Visible = true;
        _nameEdit.GrabFocus();
        _nameEdit.SelectAll();
        NameCheck();
    }

    bool _nameArmed;
    string _nameOkText = "保存";

    /// <summary>Saving over a saved queue with the same name takes a second press.</summary>
    void NameCheck()
    {
        _nameArmed = false;
        string n = _nameEdit.Text.Trim();
        bool taken = n.Length > 0 && n != _nameKeep && _queue.SavedExists(n);
        _nameOk.Disabled = n.Length == 0 || (n == _nameKeep && _nameKeep.Length > 0);
        _nameOk.TooltipText = taken ? $"已经有一个名为「{n}」的已保存队列" : "";
        _nameOk.Text = _nameOkText;
    }

    void NameOk()
    {
        string n = _nameEdit.Text.Trim();
        if (n.Length == 0 || _nameDone == null) return;
        if (n != _nameKeep && _queue.SavedExists(n))
        {
            if (_nameAsk.Text.StartsWith("重命名")) { _nameOk.TooltipText = $"已经有一个名为「{n}」的已保存队列：请换一个名称"; Warn($"已经有一个名为「{n}」的已保存队列。"); return; }
            if (!_nameArmed) { _nameArmed = true; _nameOk.Text = $"替换「{n}」"; return; }
        }
        _nameRow.Visible = false;
        _nameDone(n);
    }

    void Warn(string text)
    {
        _shareNote.Text = text;
        _shareNote.AddThemeColorOverride("font_color", Kit.Gold);
    }

    /// <summary>The "Now" line: cheap, so it follows every change while the tab is open.</summary>
    void RefreshCurrent()
    {
        QueueState st = _queue.State;
        bool changed = _queue.ChangedSinceSaved;
        _curName.Text = st.Name.Length > 0 ? st.Name : "尚未保存";
        _curSteps.Text = $"{st.Steps.Count} 个步骤" + (st.Loop ? "，循环" : "");
        _curChanged.Text = st.Name.Length > 0 && changed ? "保存后有改动" : "";
        _curSave.Text = st.Name.Length > 0 ? "保存" : "另存为";
        _curSave.Disabled = st.Steps.Count == 0 || (st.Name.Length > 0 && !changed);
        _curSave.TooltipText = st.Name.Length > 0 ? $"覆盖保存「{st.Name}」" : "给队列起个名字并保存";
    }

    void RefreshSaved()
    {
        RefreshCurrent();
        QueueState st = _queue.State;
        var names = _queue.SavedNames().ToList();
        if (_savedPick != null && !names.Contains(_savedPick)) _savedPick = null;
        _savedPick ??= names.Contains(st.Name) ? st.Name : names.FirstOrDefault();
        _savedTable.Clear();
        TreeItem root = _savedTable.CreateItem();
        foreach (string n in names)
        {
            QueueState? q = _queue.PeekSaved(n);
            TreeItem r = _savedTable.CreateItem(root);
            r.SetMetadata(0, n);
            r.SetText(0, n == st.Name ? $"{n}（已载入）" : n);
            if (n == st.Name) r.SetCustomColor(0, Kit.Good);
            r.SetText(1, q == null ? "?" : q.Steps.Count.ToString());
            r.SetTextAlignment(1, HorizontalAlignment.Right);
            DateTime t = _queue.SavedTime(n);
            r.SetText(2, t == default ? "" : t.Date == DateTime.Today ? t.ToString("HH:mm") : t.ToString("M月d日"));
            r.SetCustomColor(2, Kit.Dim);
            if (n == _savedPick) r.Select(0);
        }
        if (names.Count == 0)
        {
            TreeItem r = _savedTable.CreateItem(root);
            r.SetText(0, "还没有");
            r.SetCustomColor(0, Kit.Dim);
            for (int c = 0; c < 3; c++) r.SetSelectable(c, false);
        }
        ShowSaved();
    }

    void ShowSaved()
    {
        QueueState? q = _savedPick == null ? null : _queue.ReadSaved(_savedPick);
        _savedButtons.Visible = q != null;
        if (q == null)
        {
            _savedTitle.Text = "还没有保存任何队列";
            _savedSteps.Text = "保存当前队列即可留存，或在下方粘贴分享代码后另存。";
            _savedMeta.Text = "";
            return;
        }
        _savedTitle.Text = _savedPick!;
        var lines = q.Steps.Take(8).Select((s, i) => $"{i + 1}. {Queue.Label(s)} {Ends(s)}").ToList();
        if (q.Steps.Count > 8) lines.Add($"and {q.Steps.Count - 8} more");
        _savedSteps.Text = q.Steps.Count == 0 ? "No steps." : string.Join("\n", lines);
        var meta = new List<string>();
        if (q.Loop) meta.Add("结束后会重新开始。");
        if (q.Idle != null) meta.Add($"等待或结束时：{q.Idle.Label}。");
        _savedMeta.Text = string.Join("", meta);
    }

    // Goals and, when it has any, conditions: what a saved or pasted step will do.
    static string Ends(Step s) => s.GoalText() + (s.OnlyIf.Count > 0 ? $" ({s.ConditionText()})" : "");

    void CopySavedCode(string name)
    {
        QueueState? q = _queue.ReadSaved(name);
        if (q == null || q.Steps.Count == 0) { Warn($"「{name}」没有可分享的步骤。"); return; }
        DisplayServer.ClipboardSet(ShareCode.Export(q, KitGame.Current, _queue.State.Belts));
        Note($"Copied a code for \"{name}\" ({q.Steps.Count} steps). " + WhoCanLoad(q.Steps));
    }

    void CopyCode()
    {
        if (_queue.State.Steps.Count == 0) { Warn("队列是空的，没有可分享的内容。"); return; }
        DisplayServer.ClipboardSet(ShareCode.Export(_queue.State, KitGame.Current));
        Note($"Copied a code for your queue ({_queue.State.Steps.Count} steps). " + WhoCanLoad(_queue.State.Steps));
    }

    static string WhoCanLoad(IEnumerable<Step> steps) => ShareCode.NewParts(steps) ? ShareCode.NeedsNewer : "Anyone can paste it here.";

    /// <summary>Reads the pasted code and says what's in it; nothing changes until you pick what to do with it.</summary>
    void ReadCode()
    {
        _codeSteps = new();
        string code = _codeEdit.Text.Trim();
        Game? game = KitGame.Current;
        if (code.Length == 0 || game == null) { _codePreview.Text = ""; _codeButtons.Visible = false; return; }
        var (steps, problems) = ShareCode.Import(game, code, _queue.State.Belts);
        _codeSteps = steps;
        _codeLoops = ShareCode.Loops(code);
        _codeButtons.Visible = steps.Count > 0;
        string what = steps.Count == 0 ? "Nothing in this code can be added."
            : $"{steps.Count} step{(steps.Count == 1 ? "" : "s")}: " + string.Join(", ", steps.Take(6).Select(s => $"{Queue.Label(s)} {Ends(s)}"))
              + (steps.Count > 6 ? $", and {steps.Count - 6} more." : ".") + (_codeLoops ? " Its queue loops (kept if you save it as a new queue)." : "");
        string bad = problems.Count == 0 ? "" : " Left out: " + string.Join("; ", problems.Take(4)) + (problems.Count > 4 ? "; and more." : ".");
        _codePreview.Text = what + bad;
        _codePreview.AddThemeColorOverride("font_color", steps.Count == 0 || problems.Count > 0 ? Kit.Gold : Kit.Text);
    }

    void UseCode(bool add)
    {
        if (_codeSteps.Count == 0) return;
        int n = _codeSteps.Count;
        if (add) _queue.AddRange(_codeSteps.Select(s => s.Copy()));
        else { _groups.Clear(); _queue.ReplaceSteps(_codeSteps); }
        Note(add ? $"Added {n} step{(n == 1 ? "" : "s")} to the end of your queue. Undo takes them off." : $"Your queue is now the code's {n} step{(n == 1 ? "" : "s")}. Undo brings yours back.");
        _codeEdit.Text = "";
        ReadCode();
    }

    void RefreshQueuePick()
    {
        QueueState st = _queue.State;
        bool changed = _queue.ChangedSinceSaved;
        _queuePick.Clear();
        _queuePick.AddItem(st.Name.Length > 0 ? $"队列：{st.Name}{(changed ? " *" : "")}" : "队列：未保存");
        _queuePick.SetItemMetadata(0, "");
        if (st.Name.Length > 0 && changed)
        {
            _queuePick.AddItem($"保存对「{st.Name}」的更改");
            _queuePick.SetItemMetadata(_queuePick.ItemCount - 1, "*save");
        }
        var names = _queue.SavedNames().ToList();
        if (names.Count > 0) _queuePick.AddSeparator("载入已保存的队列");
        foreach (string n in names)
        {
            _queuePick.AddItem(n);
            _queuePick.SetItemMetadata(_queuePick.ItemCount - 1, n);
        }
        _queuePick.Select(0);
        _queuePick.TooltipText = st.Name.Length == 0 ? "这个队列尚未保存。请在「保存与分享」中保存，或在这里载入一个已保存的队列。"
            : changed ? $"「{st.Name}」保存后有改动。请选择「保存更改」，或载入一个已保存的队列。"
            : $"已保存为「{st.Name}」。选择另一个即可载入（撤销可恢复这一个）。";
    }

    void OnQueuePicked(long i)
    {
        string what = _queuePick.GetItemMetadata((int)i).AsString();
        if (what == "*save") _queue.SaveAs(_queue.State.Name);
        else if (what.Length > 0) _queue.LoadSaved(what);
        RefreshQueuePick();
    }
}
