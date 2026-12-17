using System;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Entities;
using Godot;
using MelvorModLoader;
using Astrolabe.UI;

namespace Astrolabe.Logbook;

/// <summary>
/// A small panel: the skills you are training with XP per hour and time to the next level, and GP per hour.
/// Starts bottom-left beside the skill list; drag it anywhere (the spot is kept), "–" folds it, click opens the Logbook.
/// </summary>
sealed class LogPanel
{
    readonly Tracker _t;
    readonly PanelContainer _panel;
    readonly HudSpot _spot;
    readonly VBoxContainer _lines;
    readonly Label _time;
    readonly Button _fold;
    double _next;
    bool _down, _moved;
    Vector2 _grab, _downAt;

    public event Action? Clicked;

    public LogPanel(Tracker t)
    {
        _t = t;
        var layer = new CanvasLayer { Layer = 55, Name = "LogbookPanel" };
        _panel = new PanelContainer { Theme = Kit.Theme, ThemeTypeVariation = "Card", MouseFilter = Control.MouseFilterEnum.Stop, Visible = false };
        _panel.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        _panel.TooltipText = "Logbook: click to open, drag to move";
        var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 2);
        var title = Kit.Label("Logbook", Kit.Parchment, 14, "Heading");
        title.MouseFilter = Control.MouseFilterEnum.Ignore;
        _time = Kit.Label("", Kit.Dim, 12);
        _time.MouseFilter = Control.MouseFilterEnum.Ignore;
        _time.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _fold = new Button { Text = "–", Flat = true, Theme = Kit.Theme, CustomMinimumSize = new Vector2(24, 20), FocusMode = Control.FocusModeEnum.None };
        _fold.Pressed += () => { _t.SetOption(o => o.PanelMin = !o.PanelMin); Update(true); };
        var head = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 8);
        head.AddChild(title);
        head.AddChild(_time);
        head.AddChild(_fold);
        box.AddChild(head);
        _lines = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _lines.AddThemeConstantOverride("separation", 0);
        box.AddChild(_lines);
        _panel.AddChild(box);
        _panel.GuiInput += OnInput;
        layer.AddChild(_panel);
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(layer);
        _spot = new HudSpot(layer, _panel);
        _spot.Rescaled += () => Update(true);
    }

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
                    _t.SetOption(o => { o.PanelFx = fx; o.PanelFy = fy; o.PanelX = o.PanelY = -1; });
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


    static Label Line(string text, Color color, int size = 13)
    {
        var l = Kit.Label(text, color, size);
        l.MouseFilter = Control.MouseFilterEnum.Ignore;
        return l;
    }

    public void Update(bool force = false)
    {
        double now = Time.GetTicksMsec() / 1000.0;
        if (!force && now < _next) return;
        _next = now + 2;

        Game? game = KitGame.Current;
        Session s = _t.Session;
        _panel.Visible = game != null && _t.Options.Panel && s.Character.Length > 0;
        if (!_panel.Visible) return;

        _time.Text = LogWindow.Span(s.Hours);
        _fold.Text = _t.Options.PanelMin ? "+" : "–";
        _fold.TooltipText = _t.Options.PanelMin ? "Show the rates" : "Fold to one line";
        // Take the old lines out now: QueueFree alone leaves them in place until the end of the frame, so the panel kept their size.
        foreach (Node n in _lines.GetChildren()) { _lines.RemoveChild(n); n.QueueFree(); }
        _lines.Visible = !_t.Options.PanelMin;
        if (!_t.Options.PanelMin)
        {
            // The skills gaining XP right now, fastest first.
            var training = s.Skills.Select(kv => (kv.Key, kv.Value, Rate: _t.RecentXpPerHour(kv.Key)))
                .Where(x => x.Rate > 0).OrderByDescending(x => x.Rate).Take(3).ToList();
            foreach (var (id, line, rate) in training)
            {
                var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                if (game!.Entities.TryGetObjectById(id, out GameEntity? e) && e != null)
                    row.AddChild(new TextureRect { Texture = Kit.Icon(e.Icon, 18), StretchMode = TextureRect.StretchModeEnum.KeepCentered, CustomMinimumSize = new Vector2(20, 20), MouseFilter = Control.MouseFilterEnum.Ignore });
                row.AddChild(Line($"{LogWindow.Num(rate)} XP/hr", Kit.Text));
                double? h = _t.HoursToLevel(game, id);
                if (h != null) row.AddChild(Line($"level {line.Level + 1} in {LogWindow.Span(h.Value)}", Kit.Good, 12));
                _lines.AddChild(row);
            }
            foreach (var (id, g) in s.CurrencyGained.OrderByDescending(kv => kv.Value).Take(2))
                _lines.AddChild(Line($"{s.NameOf(id)}: {LogWindow.Num(g / s.Hours)} per hour", Kit.Gold));
            long worth = s.GainedValue;
            if (worth > 0) _lines.AddChild(Line($"Loot worth: {LogWindow.Num(worth / s.Hours)} GP per hour", Kit.Gold, 12));
            if (_lines.GetChildCount() == 0) _lines.AddChild(Line("Rates fill in as you train.", Kit.Dim, 12));
        }

        if (_down) return;
        Callable.From(() =>
        {
            _panel.ResetSize();
            Vector2 screen = _spot.Screen;
            // First spot: bottom-left, beside the game's skill list and above its bottom bar.
            Vector2 home = new(196, screen.Y - _panel.Size.Y - 64);
            Options o = _t.Options;
            // A share of the free screen; older versions saved pixels (PanelX/PanelY), read once as a share.
            var (fx, fy) = o.PanelFx >= 0 ? (o.PanelFx, o.PanelFy) : o.PanelX >= 0 ? _spot.ShareOfPixels(o.PanelX, o.PanelY) : (-1f, -1f);
            _panel.Position = _spot.At(fx, fy, home);
        }).CallDeferred();
    }
}
