using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.CraftingAction;
using GamesByMalcs.Melvor2.Components.Shop;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Tooltips;
using Godot;
using Astrolabe.UI;

namespace Astrolabe.Spyglass;

/// <summary>
/// Recipe rates (an option, off at first): on every recipe card of a making skill (Smithing, Crafting, Fletching,
/// Runecrafting, Beastcrafting, Cooking, Herblore, Firemaking) its XP, gold or profit per hour in the bottom corner,
/// the best one you can make in gold; and under the game's own tooltips on the card the whole hour: XP, what it makes
/// and uses, what that sells for, the profit, how long one takes and how long your bank lasts. The numbers come from
/// Kit's RecipeRate, the same that Course's planner uses, from the game's live stats with every bonus in. Nothing of
/// the game's is changed: the corner label is ours, and the panel is ours, joined to the tooltip while it shows.
/// </summary>
sealed class RecipeRates
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    // The card keeps the recipe it shows to itself; this is the only thing read that way.
    static readonly PropertyInfo? s_recipe = typeof(CraftingRecipeButton).GetProperty("Recipe", Hidden);
    // Where the card's XP tag and ingredient icons are, so the rate goes under the tag and clear of the icons.
    static readonly PropertyInfo? s_xpTag = typeof(CraftingRecipeButton).GetProperty("SkillXPPanel", Hidden);
    static readonly PropertyInfo? s_costs = typeof(CraftingRecipeButton).GetProperty("RecipeCostContainer", Hidden);
    const string LabelName = "AstrolabeRecipeRate";

    /// <summary>What the cards show: "off", "xp", "gold" or "profit". Off also hides the tooltip panel.</summary>
    public string Show
    {
        get => _show;
        set { _show = value; _next = 0; if (value == "off") { ClearLabels(); Hide(); } }
    }

    readonly Action<string> _log;
    readonly Dictionary<ulong, CraftingRecipeButton> _cards = new();
    readonly HashSet<ulong> _hooked = new();
    readonly CanvasLayer _layer;
    readonly PanelContainer _box;
    readonly RichTextLabel _lines;
    string _show = "off";
    double _next;
    bool _broken, _following, _styled;
    Tooltip? _tip;
    Game? _shopFor;
    ShopComponent? _shop;

    public RecipeRates(Action<string> log)
    {
        _log = log;
        _layer = new CanvasLayer { Layer = 127, Visible = false, Name = "SpyglassRecipeRates" };
        _box = new PanelContainer { Theme = Kit.Theme, ThemeTypeVariation = "Card", MouseFilter = Control.MouseFilterEnum.Ignore };
        _lines = new RichTextLabel
        {
            FitContent = true, ScrollActive = false, BbcodeEnabled = false, AutowrapMode = TextServer.AutowrapMode.Off,
            MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(240, 0),
        };
        _lines.AddThemeFontSizeOverride("normal_font_size", 14);
        _lines.AddThemeConstantOverride("line_separation", 2);
        _box.AddChild(_lines);
        _layer.AddChild(_box);

        var tree = (SceneTree)Engine.GetMainLoop();
        Callable.From(() =>
        {
            tree.Root.AddChild(_layer);
            Walk(tree.Root);   // cards and tooltips made before Spyglass loaded; after this the game tells us
        }).CallDeferred();
        tree.NodeAdded += Added;
    }

    void Added(Node n)
    {
        if (n is CraftingRecipeButton b) Track(b);
        else if (n is TextTooltip t) Hook(t);
    }

    void Walk(Node n)
    {
        Added(n);
        foreach (Node c in n.GetChildren()) Walk(c);
    }

    void Track(CraftingRecipeButton b)
    {
        ulong id = b.GetInstanceId();
        if (!_cards.TryAdd(id, b)) return;
        b.TreeExiting += () => _cards.Remove(id);
    }

    void Hook(TextTooltip t)
    {
        if (!_hooked.Add(t.GetInstanceId())) return;
        ulong id = t.GetInstanceId();
        t.ShownForTarget += (_, _) => Callable.From(() => Shown(t)).CallDeferred();
        t.TooltipHidden += (_, _) => { if (_tip == t) Hide(); };
        t.TreeExiting += () => { _hooked.Remove(id); if (_tip == t) Hide(); };
    }

    static object? RecipeOf(CraftingRecipeButton b) => s_recipe?.GetValue(b);

    static CraftingRecipeButton? CardOf(Node? n)
    {
        for (; n != null; n = n.GetParent())
            if (n is CraftingRecipeButton b) return b;
        return null;
    }

    // ---- the corner labels, twice a second ----

    /// <summary>Called every frame; works twice a second, and only on the cards on screen.</summary>
    public void Tick()
    {
        if (_show == "off" || _broken) return;
        double now = Time.GetTicksMsec() / 1000.0;
        if (now < _next) return;
        _next = now + 0.5;
        try
        {
            if (s_recipe == null) throw new InvalidOperationException("the game's recipe card no longer holds its recipe where Spyglass looks");
            var shown = new List<(CraftingRecipeButton Card, RecipeRate Rate, bool Open)>();
            foreach (CraftingRecipeButton b in _cards.Values)
            {
                if (!GodotObject.IsInstanceValid(b) || !b.IsVisibleInTree()) continue;
                object? active = RecipeOf(b);
                RecipeRate? r = RecipeRate.Of(active);
                // A locked card shows what it needs instead of its recipe: nothing of ours on it.
                if (r == null || r.XpPerHour <= 0 && Value(r) == 0 || !Open(active)) { SetLabel(b, null, null, false, false); continue; }
                shown.Add((b, r, true));
            }
            // The best among the ones you can make now, when there is a choice.
            var open = shown.Where(x => x.Open).ToList();
            double best = open.Count > 1 ? open.Max(x => Value(x.Rate)) : double.NaN;
            foreach (var (card, rate, isOpen) in shown)
                SetLabel(card, RateText(rate), ShortText(rate), isOpen && Value(rate) >= best - Math.Abs(best) * 1e-6, Value(rate) < 0);
        }
        catch (Exception e)
        {
            _broken = true;
            ClearLabels();
            Hide();
            _log("Recipe rates: turned off, " + e.Message);
        }
    }

    // When the full text would touch an ingredient icon: "25K/h".
    string ShortText(RecipeRate r) => (_show == "profit" && r.ProfitPerHour >= 0 ? "+" : "") + Short(Value(r)) + "/h";

    double Value(RecipeRate r) => _show switch { "gold" => r.SellPerHour, "profit" => r.ProfitPerHour, _ => r.XpPerHour };

    string RateText(RecipeRate r) => _show switch
    {
        "gold" => $"{Num(r.SellPerHour)} GP/h",
        "profit" => $"{(r.ProfitPerHour >= 0 ? "+" : "")}{Num(r.ProfitPerHour)} GP/h",
        _ => $"{Num(r.XpPerHour)} XP/h",
    };

    // The recipe's own requirements (level, unlocks): what the game shows as locked.
    static bool Open(object? active) => active is not IActiveCraftingRecipe a || a.Recipe.Requirements.AreMet;

    /// <summary>
    /// The rate on a card, right under its XP tag and lined up with it. When that would touch an ingredient icon (a
    /// long row of them), the short form ("25K/h"), then the number alone ("25K"); then the card's bottom-right corner;
    /// else nothing. The label sits in a plain
    /// holder the card fits to its inner area, so nothing of the card's own layout moves.
    /// </summary>
    void SetLabel(CraftingRecipeButton card, string? text, string? shortText, bool best, bool loss)
    {
        var holder = card.GetNodeOrNull<Control>(LabelName);
        if (text == null || shortText == null) { if (holder != null) holder.Visible = false; return; }
        Label label;
        if (holder == null)
        {
            holder = new Control { Name = LabelName, MouseFilter = Control.MouseFilterEnum.Ignore };
            label = Kit.Label("", Kit.Dim, 12);
            label.MouseFilter = Control.MouseFilterEnum.Ignore;
            holder.AddChild(label);
            card.AddChild(holder);
        }
        else label = holder.GetChild<Label>(0);
        holder.Visible = true;
        label.AddThemeColorOverride("font_color", loss ? Kit.Bad : best ? Kit.Gold : Kit.Dim);

        Transform2D toHolder = holder.GetGlobalTransform().AffineInverse();
        Rect2 Inside(Control c, Rect2? drawn = null)
        {
            Rect2 g = drawn ?? c.GetGlobalRect();
            Vector2 a = toHolder * g.Position, b = toHolder * g.End;
            return new Rect2(a, b - a);
        }
        // What each ingredient icon draws (its picture and count): the icon's own box is wider than that, and a full
        // row of four would leave no room under the tag otherwise.
        var icons = new List<Rect2>();
        if (s_costs?.GetValue(card) is Control costs && costs.IsVisibleInTree())
            foreach (Node n in costs.GetChildren())
                if (n is Control { Visible: true } icon) icons.Add(Inside(icon, Drawn(icon)));
        Rect2? tag = s_xpTag?.GetValue(card) is Control xp && xp.IsVisibleInTree() ? Inside(xp) : null;

        // Tightest: the number alone ("+25K"); the setting says what it counts, and the tooltip panel has it all.
        string tiny = shortText.EndsWith("/h") ? shortText[..^2] : shortText;
        foreach (var (words, corner) in new[] { (text, false), (shortText, false), (tiny, false), (shortText, true), (tiny, true) })
        {
            label.Text = words;
            label.ResetSize();
            Vector2 size = label.Size;
            Vector2 at = !corner && tag is Rect2 tg ? new Vector2(tg.End.X - size.X, tg.End.Y + 1) : holder.Size - size;
            var here = new Rect2(at, size);
            if (icons.Any(i => i.Intersects(here))) continue;
            label.Position = at.Round();
            label.Visible = true;
            return;
        }
        label.Visible = false;
    }

    // The part of a control that is drawn: its pictures and text, without empty margins. Null when it draws none.
    static Rect2? Drawn(Control c)
    {
        Rect2? all = null;
        void Walk(Node n)
        {
            foreach (Node child in n.GetChildren())
            {
                if (child is not Control { Visible: true } k) continue;
                if (k is TextureRect or Label && k.Size.X > 0 && k.Size.Y > 0)
                {
                    Rect2 g = k.GetGlobalRect();
                    all = all is Rect2 r ? r.Merge(g) : g;
                }
                Walk(k);
            }
        }
        Walk(c);
        return all;
    }

    void ClearLabels()
    {
        foreach (CraftingRecipeButton b in _cards.Values)
            if (GodotObject.IsInstanceValid(b) && b.GetNodeOrNull<Control>(LabelName) is { } h) h.Visible = false;
    }

    // ---- the panel under the card's tooltips ----

    void Shown(TextTooltip t)
    {
        if (_show == "off" || _broken || !GodotObject.IsInstanceValid(t) || !t.IsVisibleInTree()) return;
        if (CardOf(t.CurrentTarget) is not { } card) return;
        try
        {
            object? active = RecipeOf(card);
            if (RecipeRate.Of(active) is not { } rate) return;
            Fill(rate, active, card);
            _tip = t;
            _layer.Visible = true;
            _box.Visible = false;   // placed on the next frame, once its size is known
            if (!_following) { _following = true; ((SceneTree)Engine.GetMainLoop()).ProcessFrame += Follow; }
        }
        catch (Exception e)
        {
            _broken = true;
            Hide();
            _log("Recipe rates: turned off, " + e.Message);
        }
    }

    void Hide()
    {
        _tip = null;
        _layer.Visible = false;
        if (_following) { _following = false; ((SceneTree)Engine.GetMainLoop()).ProcessFrame -= Follow; }
    }

    /// <summary>Keeps the panel joined under the tooltip (it moves with the mouse), or above it when there is no room.</summary>
    void Follow()
    {
        Tooltip? t = _tip;
        if (t == null || !GodotObject.IsInstanceValid(t) || !t.IsVisibleInTree()) { Hide(); return; }
        Control? content = t.GetChildren().OfType<Control>().FirstOrDefault(c => c.Visible && !c.TopLevel);
        if (content == null) return;
        if (!_styled)
        {
            _styled = true;   // the game's own tooltip frame, so the two read as one piece
            if (content is PanelContainer && content.GetThemeStylebox("panel") is StyleBox frame) _box.AddThemeStyleboxOverride("panel", frame);
        }
        Transform2D xf = content.GetGlobalTransformWithCanvas();
        var whole = new Rect2(xf.Origin, content.Size * xf.Scale);
        _box.Scale = xf.Scale;
        _box.ResetSize();
        Vector2 box = _box.Size * xf.Scale, screen = _box.GetViewportRect().Size;
        float y = whole.End.Y + box.Y <= screen.Y ? whole.End.Y : Mathf.Max(0, whole.Position.Y - box.Y);
        float x = Mathf.Clamp(whole.Position.X, 0, Mathf.Max(0, screen.X - box.X));
        _box.Position = new Vector2(x, y).Round();
        _box.Visible = true;
    }

    void Fill(RecipeRate r, object? active, CraftingRecipeButton card)
    {
        _lines.Clear();
        double h = r.PerHour;
        Line("Per hour", Kit.Gold);
        Line($"{Num(r.XpPerHour)} XP", Kit.Good);
        foreach (var p in r.Made) Line($"+{Num(p.PerAction * h)} {p.Name}", Kit.Good);
        foreach (var p in r.Used) Line($"-{Num(p.PerAction * h)} {p.Name}", Kit.Bad);
        if (r.SellPerHour > 0) Line($"Sells for {Num(r.SellPerHour)} GP", Kit.Text);
        if (r.Used.Count > 0 && (r.SellPerHour > 0 || r.CostPerHour > 0))
            Line($"Profit {(r.ProfitPerHour >= 0 ? "+" : "")}{Num(r.ProfitPerHour)} GP (ingredients at their sell price)", r.ProfitPerHour >= 0 ? Kit.Good : Kit.Bad);
        Line(r.Success < 0.999 ? $"One every {Secs(r.Seconds)}, {r.Success:P0} succeed" : $"One every {Secs(r.Seconds)}", Kit.Dim);
        if (Stock(r) is double secs)
            Line(secs <= 0 ? "Not enough in the bank to start one" : $"Your bank lasts {Span(secs)}", secs <= 0 ? Kit.Bad : Kit.Text);
        if (!Open(active)) Line("Locked for now", Kit.Dim);
        else if (card.GetNodeOrNull<Control>(LabelName) is { Visible: true } tagHolder && tagHolder.GetChildCount() > 0 && tagHolder.GetChild<Label>(0).GetThemeColor("font_color") == Kit.Gold)
            Line(_show switch { "gold" => "Most gold per hour here", "profit" => "Most profit per hour here", _ => "Most XP per hour here" }, Kit.Gold);
    }

    void Line(string text, Color color)
    {
        if (_lines.GetParsedText().Length > 0) _lines.Newline();
        _lines.PushColor(color);
        _lines.AddText(text);
        _lines.Pop();
    }

    /// <summary>How long the bank lasts for this recipe, or null when it uses nothing that runs out.</summary>
    double? Stock(RecipeRate r)
    {
        Game? game = KitGame.Current;
        if (game == null) return null;
        if (!ReferenceEquals(game, _shopFor))
        {
            _shopFor = game;
            _shop = game.Entities.GetAllObjects().SelectMany(e => e.Components.Values).OfType<ShopComponent>().FirstOrDefault();
        }
        if (_shop == null) return null;
        ShopComponent shop = _shop;
        return r.SecondsOfStock(i => shop.Inventory.GetQuantity(i), c => shop.Wallet.GetQuantity(c));
    }

    // 12 -> "12", 5760 -> "5,760", 123456 -> "123K", 2500000 -> "2.5M"
    static string Num(double v) => Math.Abs(v) switch
    {
        >= 1e6 => (v / 1e6).ToString("0.#") + "M",
        >= 1e5 => (v / 1e3).ToString("0") + "K",
        >= 100 => v.ToString("N0"),
        >= 10 => v.ToString("0"),
        _ => v.ToString("0.#"),
    };

    // 950 -> "950", 3672 -> "3.7K", 25246 -> "25K", 2500000 -> "2.5M"
    static string Short(double v) => Math.Abs(v) switch
    {
        >= 1e7 => (v / 1e6).ToString("0") + "M",
        >= 1e6 => (v / 1e6).ToString("0.#") + "M",
        >= 1e4 => (v / 1e3).ToString("0") + "K",
        >= 1e3 => (v / 1e3).ToString("0.#") + "K",
        _ => v.ToString("0"),
    };

    static string Secs(double s) => s < 10 ? $"{s:0.00}s" : s < 120 ? $"{s:0.0}s" : Span(s);

    static string Span(double s)
    {
        if (s >= 86400 * 365) return "over a year";
        var t = TimeSpan.FromSeconds(s);
        return t.TotalDays >= 1 ? $"{(int)t.TotalDays}d {t.Hours}h" : t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes}m" : $"{Math.Max(1, t.Minutes)}m";
    }
}
