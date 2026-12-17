using System;
using Godot;

namespace Astrolabe.UI;

/// <summary>
/// A small panel that stays over the game (Course's queue panel, Logbook's rates panel). Its layer follows the Mods
/// menu's window size like the mod windows do, and its place is kept as a share of the free screen in each direction
/// (0 at the left or top edge, 1 at the right or bottom edge). A panel left in a corner stays in that corner when the
/// window size, the game's UI Scale or the game window's size change, instead of keeping a pixel spot that the rest of
/// the screen has moved away from.
/// </summary>
sealed class HudSpot
{
    readonly CanvasLayer _layer;
    readonly Control _panel;

    /// <summary>The window size changed: the layer is rescaled, place the panel again.</summary>
    public event Action? Rescaled;

    public HudSpot(CanvasLayer layer, Control panel)
    {
        _layer = layer;
        _panel = panel;
        _layer.Scale = Vector2.One * WindowPrefs.Scale;
        WindowPrefs.ScaleChanged += OnScale;
        _panel.TreeExiting += () => WindowPrefs.ScaleChanged -= OnScale;
    }

    void OnScale()
    {
        if (!GodotObject.IsInstanceValid(_layer)) return;
        _layer.Scale = Vector2.One * WindowPrefs.Scale;
        Rescaled?.Invoke();
    }

    /// <summary>The screen in the panel's own units (the window size applied).</summary>
    public Vector2 Screen => _panel.GetViewportRect().Size / WindowPrefs.Scale;

    // How far the panel can move each way and stay whole on screen.
    Vector2 Free => new(Math.Max(0, Screen.X - _panel.Size.X), Math.Max(0, Screen.Y - _panel.Size.Y));

    /// <summary>The nearest place where the whole panel is on screen.</summary>
    public Vector2 Clamp(Vector2 p)
    {
        Vector2 f = Free;
        return new Vector2(Math.Clamp(p.X, 0, f.X), Math.Clamp(p.Y, 0, f.Y));
    }

    /// <summary>Where a saved share puts the panel; a share below 0 means <paramref name="home"/> (in panel units).</summary>
    public Vector2 At(float shareX, float shareY, Vector2 home)
    {
        Vector2 f = Free;
        return Clamp(shareX < 0 || shareY < 0 ? home : new Vector2(shareX * f.X, shareY * f.Y));
    }

    /// <summary>The share to save for where the panel is now.</summary>
    public (float X, float Y) Share()
    {
        Vector2 f = Free;
        return (f.X > 0 ? Math.Clamp(_panel.Position.X / f.X, 0, 1) : 0, f.Y > 0 ? Math.Clamp(_panel.Position.Y / f.Y, 0, 1) : 0);
    }

    /// <summary>A place saved in screen pixels (0.5.12 and older), as a share.</summary>
    public (float X, float Y) ShareOfPixels(float x, float y)
    {
        Vector2 full = _panel.GetViewportRect().Size;
        float fx = Math.Max(0, full.X - _panel.Size.X), fy = Math.Max(0, full.Y - _panel.Size.Y);
        return (fx > 0 ? Math.Clamp(x / fx, 0, 1) : 0, fy > 0 ? Math.Clamp(y / fy, 0, 1) : 0);
    }
}
