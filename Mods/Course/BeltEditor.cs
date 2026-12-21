using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Data.Items;
using Godot;
using MelvorModLoader;
using Astrolabe.UI;

namespace Astrolabe.Course;

/// <summary>
/// The Toolbelts tab: name sets of toolbelt items per skill, copy what is on now, pick an item per slot, and mark
/// consumables to refill (from the bank, or by making or gathering more) when they run out during a step.
/// </summary>
sealed class BeltEditor
{
    readonly Queue _q;
    readonly OptionButton _skill, _set;
    readonly LineEdit _name;
    readonly GridContainer _grid;
    readonly Label _note, _used;
    /// <summary>For the tour.</summary>
    public Control Top { get; private set; } = null!;
    public Control NameRow { get; private set; } = null!;
    public Control Grid => _grid;
    readonly Button _save, _delete, _wear;
    readonly CheckBox _default;
    BeltSet? _work;          // the set being edited (a copy until saved)
    bool _dirty, _dropArmed;
    int _skillAt = -1, _setAt = -1;   // what the pickers showed before the last change

    public BeltEditor(Queue q, VBoxContainer box)
    {
        _q = q;
        _skill = new OptionButton { CustomMinimumSize = new Vector2(200, 0) };
        _skill.ItemSelected += i => { if (!Leave(_skill, ref _skillAt, (int)i)) return; _work = null; FillSets(null); };
        _set = new OptionButton { CustomMinimumSize = new Vector2(240, 0) };
        _set.ItemSelected += i => { if (!Leave(_set, ref _setAt, (int)i)) return; Load(_set.GetItemMetadata(_set.Selected).AsString()); };
        box.AddChild(Top = Kit.Row(Field("技能"), _skill, Field("套装"), _set,
            Tip(Kit.Btn("新建套装", () => New(false)), "为此技能新建一个空套装"),
            Tip(Kit.Btn("按当前配置新建套装", () => New(true)), "把此技能工具带里现在装着的所有东西复制成一个套装")));

        _name = new LineEdit { PlaceholderText = "给这个套装起名", CustomMinimumSize = new Vector2(260, 0) };
        _name.TextChanged += t => { if (_work != null) { _work.Name = t; Dirty(); } };
        _save = Kit.Btn("保存套装", Save, action: true);
        _delete = QueueWindow.Ask("删除套装", "再按一次即删除", Delete);
        _used = Kit.Label("", null, 12, "Dim");
        _wear = Tip(Kit.Btn("立即装上", Wear), "立即从仓库把这套配置装到该技能的工具带上");
        box.AddChild(NameRow = Kit.Row(Field("名称"), _name, _save, _delete, _used, Kit.Spacer(), _wear));
        _default = new CheckBox { Text = "技能默认套装：该技能中每个没有单独套装的步骤都会装上它",
            TooltipText = "规划、采集和共享步骤同样适用。每个技能只能有一个默认套装；步骤仍可另选其他套装，或「保持工具带不变」。" };
        _default.Toggled += on => { if (_work != null && _work.Default != on) { _work.Default = on; Dirty(); } };
        box.AddChild(_default);

        _grid = new GridContainer { Columns = 5 };
        _grid.AddThemeConstantOverride("h_separation", 12);
        _grid.AddThemeConstantOverride("v_separation", 4);
        box.AddChild(_grid);

        _note = Kit.Label("", null, 12, "Dim");
        _note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _note.CustomMinimumSize = new Vector2(880, 0);
        box.AddChild(_note);
    }

    /// <summary>
    /// Switching skill or set with unsaved changes: the first pick goes back and says so; picking again drops them.
    /// (Before, the changes were dropped without a word.)
    /// </summary>
    bool Leave(OptionButton pick, ref int at, int to)
    {
        if (_dirty && _work != null && !_dropArmed && at >= 0 && at < pick.ItemCount && at != to)
        {
            _dropArmed = true;
            pick.Select(at);
            _note.Text = $"「{(_work.Name.Length > 0 ? _work.Name : "这个套装")}」有尚未保存的更改。请按「保存套装」，或再次选择以放弃更改。";
            _note.AddThemeColorOverride("font_color", Kit.Gold);
            return false;
        }
        _dropArmed = false;
        _dirty = false;
        _note.RemoveThemeColorOverride("font_color");
        at = to;
        return true;
    }

    static Label Field(string text) => Kit.Label(text, null, 13, "Dim");
    static T Tip<T>(T c, string tip) where T : Control { c.TooltipText = tip; return c; }

    string? SkillId => _skill.Selected < 0 ? null : _skill.GetItemMetadata(_skill.Selected).AsString();

    /// <summary>Opens on one skill (Add a step's "Make a set" and "Edit sets").</summary>
    public void ShowSkill(string skill)
    {
        for (int i = 0; i < _skill.ItemCount; i++)
            if (_skill.GetItemMetadata(i).AsString() == skill && _skill.Selected != i)
            {
                _skill.Select(i);
                _work = null;
                FillSets(null);
                return;
            }
    }

    /// <summary>Called when the tab is shown.</summary>
    public void Refresh()
    {
        Game? game = KitGame.Current;
        if (game == null) { _note.Text = "载入角色后才能设置工具带。"; return; }
        string? keep = SkillId;
        _skill.Clear();
        foreach (SkillChoice sk in Catalog.Skills(game).Where(s => Belts.HasToolbelt(game, s.Id)))
        {
            if (sk.Icon != null) _skill.AddIconItem(Kit.Icon(sk.Icon), sk.Name); else _skill.AddItem(sk.Name);
            _skill.SetItemMetadata(_skill.ItemCount - 1, sk.Id);
            if (sk.Id == keep) _skill.Select(_skill.ItemCount - 1);
        }
        if (_skill.Selected < 0 && _skill.ItemCount > 0) _skill.Select(0);
        FillSets(_work?.Id);
    }

    void FillSets(string? select)
    {
        Game? game = KitGame.Current;
        string? skill = SkillId;
        _set.Clear();
        if (game == null || skill == null) return;
        foreach (BeltSet b in _q.State.Belts.Where(b => b.Skill == skill))
        {
            _set.AddItem(b.Name.Length > 0 ? b.Name : "（未命名）");
            _set.SetItemMetadata(_set.ItemCount - 1, b.Id);
            if (b.Id == select) _set.Select(_set.ItemCount - 1);
        }
        if (_work != null && _q.State.Belts.All(b => b.Id != _work.Id))
        {
            _set.AddItem((_work.Name.Length > 0 ? _work.Name : "新建套装") + "（未保存）");
            _set.SetItemMetadata(_set.ItemCount - 1, _work.Id);
            _set.Select(_set.ItemCount - 1);
        }
        if (_set.ItemCount == 0)
        {
            _work = null;
            _set.AddItem("还没有套装");
            _set.SetItemMetadata(0, "");
            _set.Disabled = true;
        }
        else
        {
            _set.Disabled = false;
            if (_set.Selected < 0) _set.Select(0);
            if (_work == null || _work.Skill != skill) Load(_set.GetItemMetadata(_set.Selected).AsString());
        }
        _skillAt = _skill.Selected;
        _setAt = _set.Selected;
        Build();
    }

    void Load(string id)
    {
        BeltSet? saved = _q.State.Belts.FirstOrDefault(b => b.Id == id);
        if (saved != null)
            _work = new BeltSet { Id = saved.Id, Name = saved.Name, Skill = saved.Skill, Default = saved.Default, Slots = saved.Slots.Select(s => new BeltSlot { Slot = s.Slot, Item = s.Item, Refill = s.Refill }).ToList() };
        _dirty = false;
        Build();
    }

    void New(bool fromNow)
    {
        Game? game = KitGame.Current;
        string? skill = SkillId;
        if (game == null || skill == null) return;
        int n = _q.State.Belts.Count(b => b.Skill == skill) + 1;
        _work = new BeltSet { Skill = skill, Name = $"{_skill.GetItemText(_skill.Selected)}套装 {n}", Slots = fromNow ? Belts.Capture(game, skill) : new() };
        _dirty = true;
        FillSets(_work.Id);
    }

    void Dirty()
    {
        _dirty = true;
        _save.Text = "保存套装 *";
    }

    void Save()
    {
        if (_work == null) return;
        BeltSet copy = _work;
        _q.SetOption(st =>
        {
            int at = st.Belts.FindIndex(b => b.Id == copy.Id);
            // One default per skill: making this one the default takes it off the others.
            if (copy.Default) foreach (BeltSet o in st.Belts.Where(b => b.Skill == copy.Skill && b.Id != copy.Id)) o.Default = false;
            var stored = new BeltSet { Id = copy.Id, Name = copy.Name.Trim(), Skill = copy.Skill, Default = copy.Default, Slots = copy.Slots.Where(s => s.Item.Length > 0).Select(s => new BeltSlot { Slot = s.Slot, Item = s.Item, Refill = s.Refill }).ToList() };
            if (at >= 0) st.Belts[at] = stored; else st.Belts.Add(stored);
        });
        _dirty = _dropArmed = false;
        _note.RemoveThemeColorOverride("font_color");
        FillSets(copy.Id);
    }

    void Delete()
    {
        if (_work == null) return;
        string id = _work.Id;
        _q.SetOption(st =>
        {
            st.Belts.RemoveAll(b => b.Id == id);
            foreach (Step s in st.Steps) if (s.Belt == id) s.Belt = "";
        });
        _work = null;
        FillSets(null);
    }

    void Wear()
    {
        Game? game = KitGame.Current;
        if (game == null || _work == null) return;
        string said = Belts.Apply(game, _work);
        _note.Text = said.Length > 0 ? "已装上：" + said + "。" : "这套配置里的东西都已装上。";
        Build(keepNote: true);
    }

    /// <summary>One row per toolbelt slot: the item to put there, how many you have, and the refill amount for consumables.</summary>
    void Build(bool keepNote = false)
    {
        foreach (Node n in _grid.GetChildren()) { _grid.RemoveChild(n); n.QueueFree(); }
        _save.Text = _dirty ? "保存套装 *" : "保存套装";
        Game? game = KitGame.Current;
        string? skill = SkillId;
        bool on = _work != null && game != null && skill != null;
        _save.Disabled = _delete.Disabled = _wear.Disabled = !on;
        _name.Editable = on;
        _default.Disabled = !on;
        _default.SetPressedNoSignal(on && _work!.Default);
        int users = on ? _q.State.Steps.Count(st => st.Belt == _work!.Id) : 0;
        _used.Text = (users == 0 ? "" : $"被 {users} 个步骤使用") + (on && _work!.Default ? (users == 0 ? "" : "，") + "技能默认套装" : "");
        _delete.TooltipText = users == 0 ? "删除这个套装" : $"删除这个套装；使用它的 {users} 个步骤将保持工具带不变";
        if (!on)
        {
            _name.Text = "";
            if (!keepNote) _note.Text = "按「新建套装」创建一个套装，或复制该技能当前的配置。然后在步骤的「工具带」栏选中它。";
            return;
        }
        BeltSet set = _work!;
        if (_name.Text != set.Name) _name.Text = set.Name;

        foreach (string h in new[] { "栏位", "装入", "当前状态", "仓库数量", "用尽后补满至" })
            _grid.AddChild(Kit.Label(h, Kit.Parchment, 13, "Heading"));
        foreach (Belts.SlotInfo si in Belts.Slots(game!, skill!))
        {
            BeltSlot? bs = set.Slots.FirstOrDefault(s => s.Slot == si.Slot.Id);
            _grid.AddChild(Kit.Label(si.Slot.DisplayName.ToString() + (si.Unlocked ? "" : "（已锁定）"), si.Unlocked ? null : Kit.Dim, 13));

            var pick = new OptionButton { CustomMinimumSize = new Vector2(300, 0), Disabled = !si.Unlocked };
            pick.AddItem("保持原样");
            pick.SetItemMetadata(0, "");
            pick.AddItem("取下（清空）");
            pick.SetItemMetadata(1, Belts.Off);
            bool off = bs?.Item == Belts.Off;
            if (off) pick.Select(1);
            List<Item> items = Belts.ItemsFor(game!, skill!, si.Slot);
            Item? chosen = bs == null ? null : Catalog.FindItem(game!, bs.Item);
            if (chosen != null && !items.Contains(chosen)) items.Insert(0, chosen);
            foreach (Item it in items)
            {
                pick.AddIconItem(Kit.Icon(it.Icon, 18), it.DisplayName.ToString() + (si.Item == it ? "（已装）" : ""));
                pick.SetItemMetadata(pick.ItemCount - 1, it.Id);
                if (bs?.Item == it.Id) pick.Select(pick.ItemCount - 1);
            }
            if (pick.Selected < 0) pick.Select(0);
            string slotId = si.Slot.Id;
            pick.ItemSelected += i =>
            {
                string id = pick.GetItemMetadata((int)i).AsString();
                set.Slots.RemoveAll(s => s.Slot == slotId);
                if (id.Length > 0) set.Slots.Add(new BeltSlot { Slot = slotId, Item = id });
                Dirty();
                Build();
            };
            _grid.AddChild(pick);

            // What's there now, so you can see what "Put it on now" changes: green when it already matches.
            string now = si.Item == null ? "空" : si.Item.DisplayName.ToString() + (si.Quantity > 1 ? $"（{si.Quantity:N0}）" : "");
            if (off)
            {
                var offLabel = Kit.Label(si.Item == null ? "相同" : now, si.Item == null ? Kit.Good : Kit.Gold, 13);
                offLabel.TooltipText = si.Item == null ? "本来也是空的。" : $"装上此套装会把 {si.Item.DisplayName} 取下，放回仓库。";
                offLabel.MouseFilter = Control.MouseFilterEnum.Pass;
                _grid.AddChild(offLabel);
                _grid.AddChild(Kit.Label("", Kit.Dim, 13));
                _grid.AddChild(Kit.Label("", Kit.Dim, 12));
                continue;
            }
            var nowLabel = Kit.Label(chosen == null ? now : si.Item == chosen ? "相同" : now, chosen == null ? Kit.Dim : si.Item == chosen ? Kit.Good : Kit.Gold, 13);
            nowLabel.TooltipText = chosen == null ? "保持原样。" : si.Item == chosen ? "已经装着。" : $"装上此套装会把这里换成 {chosen.DisplayName}。";
            nowLabel.MouseFilter = Control.MouseFilterEnum.Pass;
            _grid.AddChild(nowLabel);

            _grid.AddChild(Kit.Label(chosen == null ? "" : $"{Queue.BankCount(game!, chosen.Id):N0}", Kit.Dim, 13));

            if (chosen != null && Belts.Stacks(chosen))
            {
                var refill = Kit.Spin(new SpinBox { MinValue = 0, MaxValue = 1_000_000, Value = bs!.Refill, Format = Kit.SpinText("补满至"), CustomMinimumSize = new Vector2(150, 0) });
                refill.TooltipText = "0 = 把仓库里现有的全部装上，用完后不再补充。若大于 0：装上套装时会把该栏位补满到这个数量（其余留在仓库）；步骤运行期间用尽时，先从仓库再取，数量不够则由队列制作或采集这么多（连同所需材料），完成后再回到该步骤。";
                BeltSlot target = bs;
                refill.ValueChanged += v => { target.Refill = (int)v; Dirty(); };
                _grid.AddChild(refill);
            }
            else _grid.AddChild(Kit.Label(chosen == null ? "" : "不会消耗", Kit.Dim, 12));
        }
        if (!keepNote)
            _note.Text = "使用此套装的步骤开始时，会从仓库把这些东西装上；设为「保持原样」的栏位不会改动，设为「取下」的栏位会被清空。"
                + "「当前状态」一栏中，装上套装会带来变化的地方显示为黄色。补满数量大于 0 的消耗品会在用尽时补充："
                + "仓库里有就从仓库取，否则队列会先制作或采集这么多（连同所需材料），完成后再回到该步骤。";
    }
}
