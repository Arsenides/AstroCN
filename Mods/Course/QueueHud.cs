using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using Godot;
using MelvorModLoader;
using Astrolabe.UI;

namespace Astrolabe.Course;

/// <summary>
/// A small panel showing the current step and how far along it is, plus short notices (finished, skipped,
/// bank full). Starts in the empty strip beside the game's logo; drag it anywhere (the spot is kept), fold it to one
/// line with "–", click it to open the queue. Also plays the alert sound.
/// </summary>
sealed class QueueHud
{
    readonly Queue _queue;
    readonly CanvasLayer _layer;
    readonly PanelContainer _panel;
    readonly VBoxContainer _lines;
    readonly Label _notice, _count;
    readonly Button _fold;
    readonly AudioStreamPlayer _sound;
    readonly HudSpot _spot;
    double _noticeUntil, _next;
    bool _down, _moved;
    List<Step> _rowSteps = new();   // the steps the rows were built for
    Vector2 _grab, _downAt;
    static readonly Vector2 s_home = new(76, 6);   // between the logo and the Bank button

    public event Action? Clicked;

    public QueueHud(Queue queue)
    {
        _queue = queue;
        _layer = new CanvasLayer { Layer = 55, Name = "CourseHud" };
        _panel = new PanelContainer { Theme = Kit.Theme, ThemeTypeVariation = "Card", MouseFilter = Control.MouseFilterEnum.Stop, Visible = false };
        _panel.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        _panel.TooltipText = "Course: click to open, drag to move";
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 2);
        box.MouseFilter = Control.MouseFilterEnum.Ignore;
        var title = Kit.Label("Course", Kit.Parchment, 14, "Heading");
        title.MouseFilter = Control.MouseFilterEnum.Ignore;
        _count = Kit.Label("", Kit.Dim, 12);
        _count.MouseFilter = Control.MouseFilterEnum.Ignore;
        _count.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _fold = new Button { Text = "–", Flat = true, Theme = Kit.Theme, CustomMinimumSize = new Vector2(24, 20), FocusMode = Control.FocusModeEnum.None };
        _fold.Pressed += () => { _queue.SetOption(s => s.HudMin = !s.HudMin); Update(KitGame.Current, force: true); };
        var head = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 8);
        head.AddChild(title);
        head.AddChild(_count);
        head.AddChild(_fold);
        box.AddChild(head);
        _lines = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _lines.AddThemeConstantOverride("separation", 0);
        box.AddChild(_lines);
        _notice = Kit.Label("", Kit.Gold, 13);
        _notice.Visible = false;
        _notice.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _notice.CustomMinimumSize = new Vector2(300, 0);
        box.AddChild(_notice);
        _panel.AddChild(box);
        _panel.GuiInput += OnInput;
        _layer.AddChild(_panel);
        _sound = new AudioStreamPlayer { Bus = "Master" };
        _layer.AddChild(_sound);
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(_layer);
        _spot = new HudSpot(_layer, _panel);
        _spot.Rescaled += () => Update(KitGame.Current, force: true);
    }

    // Click opens the queue; press and move more than a few pixels drags instead.
    void OnInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } mb)
        {
            Vector2 m = _panel.GetGlobalMousePosition();
            if (mb.Pressed) { _down = true; _moved = false; _downAt = m; _grab = m - _panel.Position; }
            else if (_down)
            {
                _down = false;
                if (_moved)
                {
                    var (fx, fy) = _spot.Share();
                    _queue.SetOption(s => { s.HudFx = fx; s.HudFy = fy; s.HudX = s.HudY = -1; });
                }
                else Clicked?.Invoke();
            }
            _panel.AcceptEvent();
        }
        else if (e is InputEventMouseMotion && _down)
        {
            Vector2 m = _panel.GetGlobalMousePosition();
            if (!_moved && (m - _downAt).Length() < 5) return;
            _moved = true;
            _panel.Position = _spot.Clamp(m - _grab);
            _panel.AcceptEvent();
        }
    }

    /// <summary>A quiet notice on the panel, for something you just did.</summary>
    public void Say(Game? game, string text)
    {
        Notice(text, 5);
        Update(game, force: true);
    }

    void Notice(string text, double seconds)
    {
        _notice.Text = text;
        _notice.Visible = true;
        _noticeUntil = Time.GetTicksMsec() / 1000.0 + seconds;
    }

    /// <summary>Sound, taskbar flash and a notice on the panel.</summary>
    public void Alert(Game? game, string text)
    {
        Notice(text, 12);
        try
        {
            // The game's own level-up chime.
            AudioStream? chime = game?.LeveledEntities.FirstOrDefault()?.LevelUpNotificationSound;
            if (chime != null) { _sound.Stream = chime; _sound.Play(); }
            DisplayServer.WindowRequestAttention();
        }
        catch { }
        Update(game, force: true);
    }

    public void Update(Game? game, bool force = false)
    {
        double now = Time.GetTicksMsec() / 1000.0;
        if (!force && now < _next) return;
        _next = now + 0.5;

        if (_notice.Visible && now > _noticeUntil) _notice.Visible = false;
        var st = _queue.State;
        bool showSteps = game != null && st.Running && st.Hud;
        _panel.Visible = showSteps || _notice.Visible;
        if (!_panel.Visible) return;

        int done = st.Steps.Count(x => x.Done && !x.PassedOver);
        _count.Text = showSteps ? $"{done}/{st.Steps.Count} done" : "";
        _fold.Text = st.HudMin ? "+" : "–";
        _fold.TooltipText = st.HudMin ? "Show the steps" : "Fold to one line";
        _fold.Visible = showSteps;
        // The same steps as last time (the usual case, twice a second): change the texts in place. Rows are only built
        // again when the steps shown change.
        List<Step> cur = showSteps && !st.HudMin ? _queue.CurrentSteps().ToList() : new List<Step>();
        if (cur.Count > 0 && cur.Count == _rowSteps.Count && cur.Count == _lines.GetChildCount() && cur.SequenceEqual(_rowSteps, ReferenceEqualityComparer.Instance))
        {
            for (int i = 0; i < cur.Count; i++)
            {
                Step s = cur[i];
                var row = _lines.GetChild<HBoxContainer>(i);
                // A Fastest XP or Mastery step can switch action: its icon follows.
                row.GetChild<TextureRect>(0).Texture = Kit.Icon(s.IsSell || s.IsShop || s.IsOpen || s.IsBury ? Catalog.ItemIcon(game!, s.Item) : Catalog.ActionIcon(game!, s.Effective), 18);
                var text = row.GetChild<Label>(1);
                text.Text = Queue.Label(s);
                text.AddThemeColorOverride("font_color", s.State.StartsWith("waiting") ? Kit.Gold : Kit.Text);
                string pr = _queue.Progress(game, s);
                if (s.State.StartsWith("waiting")) pr = s.State + (pr.Length > 0 ? "  " + pr : "");
                row.GetChild<Label>(2).Text = pr;
            }
        }
        else
        {
            // Take the old lines out now: QueueFree alone leaves them in place until the end of the frame, so the panel kept their size.
            foreach (Node n in _lines.GetChildren()) { _lines.RemoveChild(n); n.QueueFree(); }
            _rowSteps = cur;
            foreach (Step s in cur)
            {
                var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                var icon = new TextureRect
                {
                    Texture = Kit.Icon(s.IsSell || s.IsShop || s.IsOpen || s.IsBury ? Catalog.ItemIcon(game!, s.Item) : Catalog.ActionIcon(game!, s.Effective), 18),
                    StretchMode = TextureRect.StretchModeEnum.KeepCentered,
                    CustomMinimumSize = new Vector2(20, 20),
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                row.AddChild(icon);
                var text = Kit.Label(Queue.Label(s), s.State.StartsWith("waiting") ? Kit.Gold : Kit.Text, 13);
                text.MouseFilter = Control.MouseFilterEnum.Ignore;
                row.AddChild(text);
                string p = _queue.Progress(game, s);
                if (s.State.StartsWith("waiting")) p = s.State + (p.Length > 0 ? "  " + p : "");
                var prog = Kit.Label(p, Kit.Good, 12);
                prog.MouseFilter = Control.MouseFilterEnum.Ignore;
                row.AddChild(prog);
                _lines.AddChild(row);
            }
        }
        _lines.Visible = showSteps && !st.HudMin;

        // Where the player left it, or the empty strip beside the logo. Not while it is being dragged.
        if (_down) return;
        Callable.From(() =>
        {
            _panel.ResetSize();
            // A share of the free screen; older versions saved pixels (HudX/HudY), read once as a share.
            var (fx, fy) = st.HudFx >= 0 ? (st.HudFx, st.HudFy) : st.HudX >= 0 ? _spot.ShareOfPixels(st.HudX, st.HudY) : (-1f, -1f);
            _panel.Position = _spot.At(fx, fy, s_home);
        }).CallDeferred();
    }
}
