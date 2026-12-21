using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MelvorModLoader;
using Astrolabe.UI;

namespace Astrolabe.Anchor;

/// <summary>F4: each character's backups, back up now with a note, restore (from the title screen), copy as an export string.</summary>
sealed class AnchorWindow
{
    readonly Vault _v;
    readonly KitWindow _win;
    readonly OptionButton _who;
    readonly Label _summary, _schedule, _msg, _selLabel;
    readonly LineEdit _note;
    readonly Button _backup, _restore, _copy, _delete;
    readonly Tree _table;
    readonly Dictionary<string, bool> _open = new();
    List<Character> _chars = new();
    Backup? _sel;
    double _confirmUntil;

    public AnchorWindow(Vault v)
    {
        _v = v;
        _win = new KitWindow("Anchor", "存档备份", new Vector2(900, 0));
        _win.SetHelp(Help.Text);

        _who = new OptionButton { CustomMinimumSize = new Vector2(260, 0) };
        _who.ItemSelected += _ => { _sel = null; Fill(); };
        _summary = Kit.Label("", null, 14);
        _win.Body.AddChild(Kit.Row(Kit.Label("角色", null, 13, "Dim"), _who, _summary));
        _schedule = Kit.Hint("", 820);
        _win.Body.AddChild(_schedule);

        _note = new LineEdit { PlaceholderText = "备注（可选），如：花灵巧印记前", CustomMinimumSize = new Vector2(360, 0) };
        _note.TextSubmitted += _ => BackupNow();
        _backup = Kit.Btn("立即备份", BackupNow, action: true);
        _win.Body.AddChild(Kit.Row(_note, _backup));

        _table = new Tree
        {
            Columns = 7, ColumnTitlesVisible = true, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row,
            CustomMinimumSize = new Vector2(0, 320), SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        string[] cols = { "时间", "原因", "总等级", "金币", "较上次", "备注", "大小" };
        int[] widths = { 80, 110, 100, 80, 140, 150, 70 };   // fits the window with room for the day arrows
        for (int c = 0; c < cols.Length; c++)
        {
            _table.SetColumnTitle(c, cols[c]);
            _table.SetColumnTitleAlignment(c, HorizontalAlignment.Left);
            _table.SetColumnCustomMinimumWidth(c, widths[c]);
            _table.SetColumnExpand(c, c == 5);
        }
        Kit.FoldDays(_table, _open);
        _table.ItemSelected += () => { TreeItem? it = _table.GetSelected(); if (it != null && !Kit.IsDay(it)) Select(it.GetMetadata(0).AsString()); };
        // Notes are edited in the table: click the picked backup's note.
        _table.ItemEdited += () =>
        {
            TreeItem? it = _table.GetEdited();
            Character? who = Who;
            if (it == null || who == null || Kit.IsDay(it)) return;
            Backup? b = _v.Backups(who.Id).FirstOrDefault(x => x.File == it.GetMetadata(0).AsString());
            if (b != null && b.Note != it.GetText(5).Trim()) { _v.SetNote(who.Id, b, it.GetText(5).Trim()); Say("备注已保存。", Kit.Good); }
        };
        _win.Body.AddChild(_table);

        _selLabel = Kit.Label("", null, 13);
        _selLabel.CustomMinimumSize = new Vector2(220, 0);
        _restore = Kit.Btn("恢复此备份", Restore, action: true);
        _copy = Kit.Btn("复制为导出字符串", Copy);
        _copy.TooltipText = "游戏主菜单的导入功能可以接受这段文本。";
        _delete = Kit.Ask("删除", "再按一次删除", Delete);
        _win.Body.AddChild(Kit.Row(_selLabel, Kit.Label("点击备注即可修改。", null, 12, "Dim"), Kit.Spacer(), _copy, _delete, _restore));

        _msg = Kit.Label("", null, 13);
        _msg.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _msg.CustomMinimumSize = new Vector2(600, 0);
        _win.Body.AddChild(_msg);

        // Options.
        var o = v.Options;
        var every = Kit.Spin(new SpinBox { MinValue = 5, MaxValue = 720, Value = o.EveryMinutes, Format = Kit.SpinText(suffix: "分钟"), CustomMinimumSize = new Vector2(120, 0) });
        every.ValueChanged += x => { o.EveryMinutes = (int)x; v.SaveOptions(); Fill(); };
        var keep = Kit.Spin(new SpinBox { MinValue = 3, MaxValue = 500, Value = o.KeepAuto, CustomMinimumSize = new Vector2(100, 0) });
        keep.ValueChanged += x => { o.KeepAuto = (int)x; v.SaveOptions(); };
        var days = Kit.Spin(new SpinBox { MinValue = 0, MaxValue = 365, Value = o.KeepDays, Format = Kit.SpinText(suffix: "天"), CustomMinimumSize = new Vector2(120, 0) });
        days.ValueChanged += x => { o.KeepDays = (int)x; v.SaveOptions(); };
        _win.Body.AddChild(Kit.Label("自动备份", Kit.Parchment, 15, "Heading"));
        Control settings = Kit.Row(
            Kit.Label("每", null, 13, "Dim"), every,
            Kit.Label("保留最新", null, 13, "Dim"), keep,
            Kit.Label("另每天保留 1 份，持续", null, 13, "Dim"), days,
            Kit.Spacer(), Kit.Btn("打开备份文件夹", () => { System.IO.Directory.CreateDirectory(v.Root); OS.ShellOpen(v.Root); }));
        _win.Body.AddChild(settings);
        _win.Body.AddChild(Kit.Hint("游戏启动时以及角色打开期间按定时器自动创建。你手动创建的备份和恢复前的备份永远不会被自动删除。", 820));

        _win.Opened += Refresh;
        _v.Changed += () => { if (_win.Visible) Refresh(); };

        _win.SetTour(
            new TourStep("锚点的作用", "锚点会保留你的存档副本，所以误操作（卖错东西、解锁错内容）都能撤销。它会在定时器和游戏启动时自动备份。"),
            new TourStep("选择角色", "备份按角色分别保存。默认选中当前正在游玩的角色。", () => _who),
            new TourStep("立即备份", "马上创建一份备份。可以加一条备注，方便以后分辨。", () => _backup),
            new TourStep("你的备份", "最新的排在最前，按天分组（点击某天可展开或折叠）。总等级、金币以及与上一份备份相比的变化能帮你找到想要的那份；点击选中备份的备注即可修改。默认选中最新的一份。", () => _table),
            new TourStep("恢复", "把选中的备份恢复回去。锚点会先保存当前状态，所以恢复本身也能撤销。[b]复制为导出字符串[/b] 生成的文本可被游戏自带的导入功能接受。", () => _restore),
            new TourStep("备份频率", "备份的频率以及保留的份数。每天还会额外长期保留一份，这些会标注「按天保留」。", () => settings));
    }

    public void Toggle() => _win.Toggle();
    public void SetKeyLabel(string key) => _win.CloseText = key.Length > 0 ? $"关闭 ({key})" : "关闭";

    Character? Who => _who.Selected >= 0 && _who.Selected < _chars.Count ? _chars[_who.Selected] : null;

    static string Num(double v)
    {
        double a = Math.Abs(v);
        return a >= 1e8 ? $"{v / 1e8:0.##}亿" : a >= 1e4 ? $"{v / 1e4:0.##}万" : $"{v:N0}";
    }

    static string Ago(DateTime t)
    {
        TimeSpan d = DateTime.Now - t;
        return d.TotalMinutes < 1 ? "刚刚" : d.TotalHours < 1 ? $"{(int)d.TotalMinutes} 分钟前" : d.TotalDays < 1 ? $"{(int)d.TotalHours} 小时前" : $"{(int)d.TotalDays} 天前";
    }

    static string Why(Backup b) => b.Kind switch
    {
        "timer" => "定时",
        "launch" => "游戏启动",
        "restore" => "恢复之前",
        "update" => "游戏更新前",
        "before" => "出售之前",
        "found" => "从磁盘发现",
        _ => "手动备份",
    };

    void Refresh()
    {
        // Default to the open character, else keep the pick.
        Guid? keepId = Who?.Id;
        if (KitGame.Current != null && Vault.ActiveId() is Guid active && keepId == null) keepId = active;
        _chars = _v.Characters();
        _who.Clear();
        foreach (Character c in _chars) _who.AddItem(c.InGame ? c.Name : $"{c.Name}（当前不在游戏中）");
        int at = _chars.FindIndex(c => c.Id == keepId);
        if (_chars.Count > 0) _who.Select(at >= 0 ? at : 0);
        Fill();
    }

    void Fill()
    {
        _table.Clear();
        TreeItem root = _table.CreateItem();
        Character? who = Who;
        bool inGame = KitGame.Current != null;
        if (who == null)
        {
            _summary.Text = "还没有角色。";
            _schedule.Text = "游戏读取存档后就会开始备份。";
            _backup.Disabled = true;
            Select(null);
            return;
        }
        var list = _v.Backups(who.Id);
        _backup.Disabled = !who.InGame;
        _backup.TooltipText = who.InGame ? "" : "该角色不在游戏存档列表中；恢复一份备份即可重新找回它。";
        _summary.Text = list.Count == 0 ? "还没有备份。" : $"{list.Count} 份备份，最新一份在 {Ago(list[0].Time)}。";
        _schedule.Text = $"自动：游戏启动时，以及该角色打开期间每 {_v.Options.EveryMinutes} 分钟一次。"
            + "单独保留：游戏更新前的最后一份存档，以及货舱手动出售前的备份（最多 10 份）。"
            + (inGame ? " 恢复操作需在主菜单进行。" : "");

        // Automatic backups past the newest few are the ones kept as each day's backup.
        var autos = list.Where(b => b.Auto).ToList();
        var daily = new HashSet<Backup>(autos.Skip(_v.Options.KeepAuto));
        _sel ??= list.FirstOrDefault();
        for (int i = 0; i < list.Count; )
        {
            DateTime day = list[i].Time.Date;
            var dayList = list.Skip(i).TakeWhile(b => b.Time.Date == day).ToList();
            TreeItem d = Kit.Day(_table, root, day, $"{dayList.Count} 份备份", _open, col: 1);
            foreach (Backup b in dayList)
            {
                Backup? older = i + 1 < list.Count ? list[i + 1] : null;
                i++;
                TreeItem t = _table.CreateItem(d);
                t.SetMetadata(0, b.File);
                t.SetText(0, b.Time.ToString("HH:mm"));
                t.SetTooltipText(0, $"{Kit.LongDate(b.Time)}（{Ago(b.Time)}）");
                t.SetText(1, Why(b) + (daily.Contains(b) ? "，按天保留" : ""));
                t.SetTooltipText(1, daily.Contains(b) ? "超出你保留的最新自动备份数量的较早备份，作为当天的备份保留。" : "");
                t.SetCustomColor(1, b.Auto ? Kit.Dim : Kit.Link);
                t.SetText(2, b.TotalLevel.ToString("N0"));
                t.SetText(3, Num(b.Gp));
                t.SetCustomColor(3, Kit.Gold);
                t.SetText(4, older == null ? "" : Change(older, b));
                t.SetCustomColor(4, Kit.Dim);
                t.SetText(5, b.Note);
                t.SetTooltipText(5, b.Note.Length > 0 ? b.Note : "点击添加备注");
                t.SetEditable(5, true);
                t.SetText(6, $"{b.Bytes / 1024.0:0} KB");
                t.SetCustomColor(6, Kit.Dim);
                if (_sel != null && b.File == _sel.File) { d.Collapsed = false; t.Select(0); }
            }
        }
        if (list.Count == 0)
        {
            TreeItem t = _table.CreateItem(root);
            t.SetText(1, "该角色还没有备份。点「立即备份」创建一个。");
            t.SetCustomColor(1, Kit.Dim);
        }
        Select(_sel?.File);
    }

    /// <summary>" You'd lose 3 levels and 12.4k GP made since then.": what going back to <paramref name="b"/> undoes.</summary>
    static string Loss((int TotalLevel, long Gp, DateTime Saved)? now, Backup b)
    {
        if (now is not { } c) return "";
        int lv = c.TotalLevel - b.TotalLevel;
        long gp = c.Gp - b.Gp;
        var lose = new List<string>();
        var gain = new List<string>();
        if (lv != 0) (lv > 0 ? lose : gain).Add($"{Math.Abs(lv)} 级");
        if (gp != 0) (gp > 0 ? lose : gain).Add($"{Num(Math.Abs(gp))} 金币");
        string saved = $" 当前存档：等级 {c.TotalLevel:N0}，{Num(c.Gp)} 金币，保存于 {Kit.ShortDate(c.Saved)}。";
        if (lose.Count == 0 && gain.Count == 0) return saved + " 等级和金币均与备份一致。";
        string text = saved;
        if (lose.Count > 0) text += $" 与备份相比，你将失去 {string.Join("、", lose)}。";
        if (gain.Count > 0) text += $" 你将找回 {string.Join("、", gain)}。";
        return text;
    }

    /// <summary>"+1 level, +600 GP": how far this backup is from the one before it.</summary>
    static string Change(Backup before, Backup b)
    {
        var parts = new List<string>();
        int lv = b.TotalLevel - before.TotalLevel;
        long gp = b.Gp - before.Gp;
        if (lv != 0) parts.Add($"{(lv > 0 ? "+" : "")}{lv} 级");
        if (gp != 0) parts.Add($"{(gp > 0 ? "+" : "-")}{Num(Math.Abs(gp))} 金币");
        return parts.Count == 0 ? "无变化" : string.Join("，", parts);
    }

    void Say(string text, Color color)
    {
        _msg.Text = text;
        _msg.Modulate = color;
    }

    void Select(string? file)
    {
        Character? who = Who;
        _sel = who == null || file == null ? null : _v.Backups(who.Id).FirstOrDefault(b => b.File == file);
        bool on = _sel != null;
        _confirmUntil = 0;
        _copy.Disabled = _delete.Disabled = !on;
        bool inGame = KitGame.Current != null;
        _restore.Disabled = !on || inGame;
        _restore.Text = "恢复此备份";
        _restore.TooltipText = inGame ? "请先返回主菜单：当前打开的角色几秒内就会把存档写回，覆盖恢复结果。" : "";
        _selLabel.Text = _sel == null ? "" : $"已选：{Kit.ShortDate(_sel.Time)}，等级 {_sel.TotalLevel:N0}";
    }

    void BackupNow()
    {
        Character? who = Who;
        if (who == null) return;
        string? why = _v.TakeBackup(who.Id, "manual", _note.Text, out Backup? made);
        if (why != null) { _msg.Text = "未备份：" + why; _msg.Modulate = Kit.Bad; return; }
        _note.Text = "";
        _sel = made;
        _msg.Text = $"已备份 {who.Name}。";
        _msg.Modulate = Kit.Good;
        Fill();
    }

    async void Restore()
    {
        Character? who = Who;
        Backup? b = _sel;
        if (who == null || b == null) return;
        // Two clicks: the first arms it for 10 seconds, with what going back would undo.
        double now = Time.GetTicksMsec() / 1000.0;
        if (now > _confirmUntil)
        {
            _confirmUntil = now + 10;
            _restore.Text = "再次点击确认恢复";
            _msg.Text = $"这会将 {who.Name} 的存档替换为 {Kit.ShortDate(b.Time)} 的版本。{Loss(_v.Current(who.Id), b)} 当前存档会先自动备份，因此可以撤销。";
            _msg.Modulate = Kit.Gold;
            return;
        }
        _confirmUntil = 0;
        _restore.Disabled = true;
        _msg.Text = "正在恢复…";
        _msg.Modulate = Kit.Text;
        string err = await _v.Restore(who.Id, b);
        _msg.Text = err.Length == 0 ? $"已将 {who.Name} 恢复到 {Kit.ShortDate(b.Time)}。载入该角色即可继续游玩。" : err;
        _msg.Modulate = err.Length == 0 ? Kit.Good : Kit.Bad;
        Refresh();
    }

    void Copy()
    {
        Character? who = Who;
        if (who == null || _sel == null) return;
        string? text = _v.Text(who.Id, _sel);
        if (text == null) { _msg.Text = "备份文件不存在。"; _msg.Modulate = Kit.Bad; return; }
        DisplayServer.ClipboardSet(text);
        _msg.Text = "已复制。游戏主菜单的导入功能可以接受它（作为新角色）。";
        _msg.Modulate = Kit.Good;
    }

    void Delete()
    {
        Character? who = Who;
        if (who == null || _sel == null) return;
        _v.Delete(who.Id, _sel);
        _sel = null;
        _msg.Text = "已删除。";
        _msg.Modulate = Kit.Text;
    }
}
