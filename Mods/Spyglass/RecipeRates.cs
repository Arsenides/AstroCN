using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.CraftingAction;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.Shop;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Agility;
using GamesByMalcs.Melvor2.Entities.Astrology;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Entities.Hunting;
using GamesByMalcs.Melvor2.Entities.Mining;
using GamesByMalcs.Melvor2.Entities.Thieving;
using GamesByMalcs.Melvor2.Entities.Woodcutting;
using GamesByMalcs.Melvor2.Tooltips;
using Godot;
using Astrolabe.UI;

namespace Astrolabe.Spyglass;

/// <summary>
/// Recipe rates (an option, off at first): on every recipe card of a making skill (Smithing, Crafting, Fletching,
/// Runecrafting, Beastcrafting, Cooking, Herblore, Firemaking) and every tree, rock, fishing spot, thieving target,
/// agility course, hunting animal and constellation, its XP, gold or profit per hour in a free spot by its XP tag, the
/// best one you can do in gold; and under the
/// game's own tooltips on the card the whole hour: XP, what it makes and uses, what that sells for, the profit, how
/// long one takes, the hit points lost and how long your bank, bait or food lasts. The numbers come from
/// Kit's RecipeRate, the same that Course's planner uses, from the game's live stats with every bonus in. Nothing of
/// the game's is changed: the corner label is ours, and the panel is ours, joined to the tooltip while it shows.
/// </summary>
sealed class RecipeRates
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    // Where the rate goes on a card. One fixed spot per kind of card, so every card of a skill shows it in the same
    // place: under the XP tag (right edges lined up), beside it, in the top-right corner, or just above the card's
    // main button.
    enum Spot { UnderTag, RightOfTag, TopRight, AboveButton, Between, LeftOfRow }

    /// <summary>A kind of card: the name it keeps what it shows under, the name of its XP tag (or main button), where
    /// the rate goes, and whether the rate needs a dark backing to read on a busy card. For <see cref="Spot.Between"/>,
    /// <paramref name="Left"/> and <paramref name="Right"/> name the two blocks the rate sits centred between.</summary>
    sealed record CardKind(string Holds, string Tag, Spot Spot, bool Backed = false, string Left = "", string Right = "", bool Bright = false);

    // The cards in the lists (names read by reflection, nothing else is read that way): the making skills' recipe
    // cards, and the trees, rocks, fishing spots, thieving targets, agility courses, hunting animals and constellations.
    static readonly Dictionary<Type, CardKind> s_cardTypes = new()
    {
        [typeof(CraftingRecipeButton)] = new("Recipe", "SkillXPPanel", Spot.UnderTag),
        // On the teal bar, just left of the health / XP / time row, after the tree's name ("28K/h" when the name is long).
        [typeof(WoodcuttingTreeSelectView)] = new("Tree", "SkillXPPanel", Spot.LeftOfRow, Left: "TreeName", Bright: true),
        [typeof(MiningRockSelectView)] = new("Rock", "SkillXPPanel", Spot.RightOfTag),
        [typeof(FishingSpotSelectButton)] = new("Recipe", "SkillXPPanel", Spot.TopRight),
        [typeof(ThievingRecipeView)] = new("Active", "SkillXPLabel", Spot.RightOfTag),
        [typeof(AgilityCourseView)] = new("BoundObject", "StartCourseButton", Spot.AboveButton),   // its selected path's rate
        [typeof(HuntingAnimalTrackingView)] = new("Animal", "ExperienceStatsView", Spot.UnderTag, Backed: true),
        [typeof(SelectConstellationView)] = new("Constellation", "SkillXPLabel", Spot.UnderTag, Backed: true),   // readable over the constellation art
    };
    // The right-hand panels of the gathering skills (the tree, rock or spot you're on): only their XP tag's tooltip.
    static readonly Dictionary<Type, string> s_panelTypes = new()
    {
        [typeof(ActiveTreeView)] = "Tree",
        [typeof(ActiveRockView)] = "Rock",
        [typeof(FishingRecipeView)] = "Recipe",
        [typeof(HuntingCurrentRecipeContainer)] = "Animal",
        [typeof(CurrentConstellationView)] = "Constellation",
    };
    static readonly PropertyInfo? s_recipe = typeof(CraftingRecipeButton).GetProperty("Recipe", Hidden);
    // Where a recipe card's ingredient icons are, so the rate stays clear of them.
    static readonly PropertyInfo? s_costs = typeof(CraftingRecipeButton).GetProperty("RecipeCostContainer", Hidden);
    static readonly Dictionary<(Type, string), PropertyInfo?> s_props = new();
    const string LabelName = "AstrolabeRecipeRate";

    /// <summary>What the cards show: "off", "xp", "gold" or "profit". Off also hides the tooltip panel.</summary>
    public string Show
    {
        get => _show;
        set { _show = value; _next = 0; if (value == "off") { ClearLabels(); Hide(); } }
    }

    readonly Action<string> _log;
    readonly Dictionary<ulong, Control> _cards = new();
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
        if (n is Control b && s_cardTypes.ContainsKey(b.GetType())) Track(b);
        else if (n is TextTooltip t) Hook(t);
    }

    void Walk(Node n)
    {
        Added(n);
        foreach (Node c in n.GetChildren()) Walk(c);
    }

    void Track(Control b)
    {
        ulong id = b.GetInstanceId();
        if (!_cards.TryAdd(id, b)) return;
        b.TreeExiting += () => { _cards.Remove(id); _last.Remove(id); _settle.Remove(id); _placedAs.Remove(id); };
        // A tab switch, a resize or a move lays the card out again: put its rate back in place in the same frames the
        // card moves (with the numbers it already has), instead of at the next half-second pass, which showed it in
        // the old place first and then nudged it.
        b.VisibilityChanged += () => Unsettled(id);
        b.ItemRectChanged += () => Unsettled(id);
        Soon();
    }

    // Cards whose layout just changed, and for how many more frames to re-place their rate (layout can take a few).
    readonly Dictionary<ulong, int> _settle = new();
    // What each card's rate last said, so it can be re-placed without working the rate out again.
    readonly Dictionary<ulong, (string? Text, string? Short, bool Best, bool Loss)> _last = new();
    readonly HashSet<ulong> _hookedTags = new();
    // What each card's label was last placed for (text, card size, tag place): the frames after a tab switch skip the
    // placement (icon and text checks) when none of that changed, which is most cards most frames.
    readonly Dictionary<ulong, string> _placedAs = new();
    // Each recipe's rate for a couple of seconds: a tab switch shows the new page's numbers without working out every
    // card again (the gathering models walk every hit, lap or catch), and the half-second pass stays cheap.
    readonly Dictionary<object, (double At, RecipeRate? Rate)> _rates = new(ReferenceEqualityComparer.Instance);

    RecipeRate? RateOf(object? active, double now)
    {
        if (active == null) return null;
        if (_rates.TryGetValue(active, out var c) && now - c.At < 2) return c.Rate;
        RecipeRate? r = RecipeRate.Of(active);
        _rates[active] = (now, r);
        if (_rates.Count > 400) foreach (var k in _rates.Where(kv => now - kv.Value.At >= 2).Select(kv => kv.Key).ToList()) _rates.Remove(k);
        return r;
    }

    void Unsettled(ulong id)
    {
        if (_show == "off") return;
        _settle[id] = 4;
        if (!_last.ContainsKey(id)) Soon();
    }

    // Each frame: re-place the rates of cards that just moved.
    void Settle()
    {
        if (_settle.Count == 0) return;
        foreach (ulong id in _settle.Keys.ToList())
        {
            if (_cards.TryGetValue(id, out Control? card) && GodotObject.IsInstanceValid(card) && card.IsVisibleInTree()
                && _last.TryGetValue(id, out var l))
                SetLabel(card, l.Text, l.Short, l.Best, l.Loss, quick: true);
            if (--_settle[id] <= 0) _settle.Remove(id);
        }
    }

    void Soon()
    {
        if (_show == "off") return;
        double at = Time.GetTicksMsec() / 1000.0 + 0.05;
        if (at < _next) _next = at;
    }

    void Hook(TextTooltip t)
    {
        if (!_hooked.Add(t.GetInstanceId())) return;
        ulong id = t.GetInstanceId();
        t.ShownForTarget += (_, _) => Callable.From(() => Shown(t)).CallDeferred();
        t.TooltipHidden += (_, _) => { if (_tip == t) Hide(); };
        t.TreeExiting += () => { _hooked.Remove(id); if (_tip == t) Hide(); };
    }

    static PropertyInfo? Cached(Type t, string name)
    {
        if (!s_props.TryGetValue((t, name), out PropertyInfo? p)) s_props[(t, name)] = p = Prop(t, name);
        return p;
    }

    /// <summary>What a card shows: the recipe, tree, rock, fishing spot, thieving target or agility path.</summary>
    static object? RecipeOf(Control b) =>
        s_cardTypes.TryGetValue(b.GetType(), out CardKind? kind) ? Cached(b.GetType(), kind.Holds)?.GetValue(b) : null;

    // The right-hand panels keep the recipe they show to themselves too: the one you're looking at
    // (LastSelectedRecipe: Smithing and the other artisan skills, Cooking, Herblore) and the one being made
    // (CreatingRecipe). Looked up once per panel type.
    static readonly string[] s_panelRecipe = { "CreatingRecipe", "LastSelectedRecipe" };
    static readonly Dictionary<Type, PropertyInfo?> s_panelProp = new();

    /// <summary>
    /// What a tooltip is about: a recipe card in the list (any of its tooltips), or the right-hand panel of the recipe
    /// you're looking at or making (only its XP tag's tooltip, not the stats below it). Null recipe for anything else.
    /// </summary>
    static PropertyInfo? Prop(Type t, string name)
    {
        try { return t.GetProperty(name, Hidden); }
        catch (AmbiguousMatchException) { return null; }
    }

    static (object? Active, Control? Card) TargetOf(Node? target)
    {
        bool viaXpTag = false;
        for (Node? n = target; n != null; n = n.GetParent())
        {
            Type t = n.GetType();
            if (n is Control b && s_cardTypes.ContainsKey(t)) return (RecipeOf(b), b);
            if (n is SkillXPPanel) viaXpTag = true;
            if (s_panelTypes.TryGetValue(t, out string? held))
                return viaXpTag ? (Cached(t, held)?.GetValue(n), null) : (null, null);
            if (!s_panelProp.TryGetValue(t, out PropertyInfo? p))
                s_panelProp[t] = p = s_panelRecipe.Select(name => Prop(t, name)).FirstOrDefault(x => x != null);
            if (p != null) return viaXpTag ? (p.GetValue(n), null) : (null, null);
        }
        return (null, null);
    }

    // ---- the corner labels, twice a second ----

    /// <summary>Called every frame; works twice a second, and only on the cards on screen.</summary>
    public void Tick()
    {
        if (_show == "off" || _broken) return;
        Settle();
        double now = Time.GetTicksMsec() / 1000.0;
        if (now < _next) return;
        _next = now + 0.5;
        try
        {
            if (s_recipe == null) throw new InvalidOperationException("the game's recipe card no longer holds its recipe where Spyglass looks");
            var shown = new List<(Control Card, RecipeRate Rate, bool Open)>();
            foreach (Control b in _cards.Values)
            {
                if (!GodotObject.IsInstanceValid(b) || !b.IsVisibleInTree()) continue;
                object? active = RecipeOf(b);
                RecipeRate? r = RateOf(active, now);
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
    static bool Open(object? active) => active switch
    {
        IActiveCraftingRecipe a => a.Recipe.Requirements.AreMet,
        WoodcuttingTree t => t.Recipe.Requirements.AreMet,
        MiningRock m => m.Recipe.Requirements.AreMet,
        ActiveFishingRecipe f => f.Recipe.Requirements.AreMet,
        ActiveThievingRecipe t => t.Recipe.Requirements.AreMet,
        ActiveAgilityCoursePath p => p.Course.Course.Requirements.AreMet,
        ActiveAgilityCourse c => c.Course.Requirements.AreMet,
        ActiveHuntingAnimal h => h.Animal.Requirements.AreMet,
        ActiveAstrologyConstellation c => c.Constellation.Requirements.AreMet,
        _ => true,
    };

    /// <summary>
    /// The rate on a card, in its kind's one spot (see <see cref="CardKind"/>). Recipe cards keep their tested rule:
    /// under the XP tag, and when that touches an ingredient icon, the short form ("25K/h"), then the number alone,
    /// then the bottom-right corner. Elsewhere, beside the tag falls back to under it when the card is too narrow, and
    /// under it falls back to the top-right corner when the card is too short. The label sits in a plain holder that
    /// fills the card, so nothing of the card's own layout moves.
    /// </summary>
    /// <summary>
    /// Draws the label above the card's own pictures and nothing else: last among the card's children, and raised only
    /// as far as the highest layer drawn inside the card (the constellation art copies its icon's layer). Hidden parts
    /// don't count: they draw nothing, and one with a raised layer put the hunting labels over the game's pause menu,
    /// as a fixed high layer did for every card.
    /// </summary>
    void Lift(Control card, Control holder)
    {
        if (holder.GetIndex() != card.GetChildCount() - 1) card.MoveChild(holder, -1);
        int top = 0;
        Node? raisedBy = null;
        void Walk(Node n, int z)
        {
            foreach (Node c in n.GetChildren())
            {
                if (c == holder) continue;
                int cz = z;
                if (c is CanvasItem ci)
                {
                    if (!ci.Visible) continue;
                    cz = ci.ZAsRelative ? z + ci.ZIndex : ci.ZIndex;
                }
                if (cz > top) { top = cz; raisedBy = c; }
                Walk(c, cz);
            }
        }
        Walk(card, 0);
        if (holder.ZIndex == top) return;
        holder.ZIndex = top;
        if (top > 0 && raisedBy != null && _raisedLogged.Add(card.GetType()))
            _log($"Recipe rates: {card.GetType().Name} label drawn at layer {top} for {card.GetPathTo(raisedBy)} ({raisedBy.GetType().Name})");
    }

    readonly HashSet<Type> _raisedLogged = new();

    void SetLabel(Control card, string? text, string? shortText, bool best, bool loss, bool quick = false)
    {
        var holder = card.GetNodeOrNull<Control>(LabelName);
        _last[card.GetInstanceId()] = (text, shortText, best, loss);
        if (text == null || shortText == null || !s_cardTypes.TryGetValue(card.GetType(), out CardKind? kind))
        {
            if (holder != null) holder.Visible = false;
            return;
        }
        Label label;
        if (holder == null)
        {
            holder = new Control { Name = LabelName, MouseFilter = Control.MouseFilterEnum.Ignore };
            holder.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);   // fills a plain card; a container card fits it itself
            label = Kit.Label("", Kit.Dim, 12);
            label.MouseFilter = Control.MouseFilterEnum.Ignore;
            if (kind.Backed)
                label.AddThemeStyleboxOverride("normal", new StyleBoxFlat
                {
                    BgColor = new Color(0, 0, 0, 0.8f),
                    ContentMarginLeft = 5, ContentMarginRight = 5, ContentMarginTop = 1, ContentMarginBottom = 1,
                });
            holder.AddChild(label);
            card.AddChild(holder);
        }
        else label = holder.GetChild<Label>(0);
        holder.Visible = true;
        Lift(card, holder);
        label.AddThemeColorOverride("font_color", loss ? Kit.Bad : best ? Kit.Gold : kind.Backed || kind.Bright ? Kit.Text : Kit.Dim);
        if (holder.Size.X < 8 || holder.Size.Y < 8) { label.Visible = false; return; }   // not laid out yet

        Transform2D toHolder = holder.GetGlobalTransform().AffineInverse();
        Rect2 Inside(Rect2 g)
        {
            Vector2 a = toHolder * g.Position, b = toHolder * g.End;
            return new Rect2(a, b - a);
        }
        Rect2? tag = TagOf(card, kind) is Rect2 tagRect ? Inside(tagRect) : null;
        string placedAs = $"{text}|{shortText}|{holder.Size}|{tag}";
        if (quick && label.Visible && _placedAs.TryGetValue(card.GetInstanceId(), out string? was) && was == placedAs) return;
        _placedAs[card.GetInstanceId()] = placedAs;
        // The tag can move inside the card without the card moving (a row laid out again): follow it too.
        if (Cached(card.GetType(), kind.Tag)?.GetValue(card) is Control tagNode && _hookedTags.Add(tagNode.GetInstanceId()))
        {
            ulong cardId = card.GetInstanceId();
            tagNode.ItemRectChanged += () => Unsettled(cardId);
        }
        Vector2 z = holder.Size;
        void Put(Vector2 at) { label.Position = at.Round(); label.Visible = true; }
        Vector2 Measure(string words) { label.Text = words; label.ResetSize(); return label.Size; }
        Vector2 TopRight(Vector2 s) => new(z.X - s.X - 8, 6);
        // The whole row the tag sits in (heart, XP, time on a tree), in the holder's space.
        // Its siblings only, leaving out whatever holds the name, in case the row and the name share a parent.
        Rect2? RowOf(Control c, CardKind k)
        {
            if (Cached(c.GetType(), k.Tag)?.GetValue(c) is not Control t || t.GetParent() is not Control parent) return null;
            Node? name = k.Left.Length > 0 ? Cached(c.GetType(), k.Left)?.GetValue(c) as Node : null;
            Rect2? all = null;
            foreach (Node n in parent.GetChildren())
            {
                if (n is not Control { Visible: true } sib || name != null && (sib == name || sib.IsAncestorOf(name))) continue;
                Rect2 g = Drawn(sib) ?? sib.GetGlobalRect();
                all = all is Rect2 a ? a.Merge(g) : g;
            }
            return all is Rect2 r ? Inside(r) : null;
        }
        // What a named block of the card draws, in the holder's space.
        Rect2? Block(string name) =>
            Cached(card.GetType(), name)?.GetValue(card) is Control c && c.IsVisibleInTree() && Drawn(c) is Rect2 d ? Inside(d) : null;

        if (card is CraftingRecipeButton)
        {
            // What each ingredient icon draws (its picture and count): the icon's own box is wider than that.
            var icons = new List<Rect2>();
            if (s_costs?.GetValue(card) is Control costs && costs.IsVisibleInTree())
                foreach (Node n in costs.GetChildren())
                    if (n is Control { Visible: true } icon) icons.Add(Inside(Drawn(icon) ?? icon.GetGlobalRect()));
            string tiny = shortText.EndsWith("/h") ? shortText[..^2] : shortText;
            foreach (var (words, corner) in new[] { (text, false), (shortText, false), (tiny, false), (shortText, true), (tiny, true) })
            {
                Vector2 s = Measure(words);
                Vector2 at = !corner && tag is Rect2 tg ? new Vector2(tg.End.X - s.X, tg.End.Y + 1) : z - s;
                if (icons.Any(i => i.Intersects(new Rect2(at, s)))) continue;
                Put(at);
                return;
            }
            label.Visible = false;
            return;
        }

        Vector2 size = Measure(text);
        if (size.X > z.X * 0.6f) size = Measure(shortText);
        Vector2 Under(Rect2 t) => new(t.End.X - size.X, t.End.Y + 2);
        switch (kind.Spot)
        {
            case Spot.RightOfTag when tag is Rect2 tg:
                Vector2 Beside() => new(tg.End.X + 8, tg.Position.Y + (tg.Size.Y - size.Y) / 2);
                if (Beside().X + size.X > z.X - 4) size = Measure(shortText);   // "25K/h" when the full text is too wide
                Put(Beside().X + size.X <= z.X - 4 ? Beside() : Under(tg));
                return;
            case Spot.UnderTag when tag is Rect2 tg:
                Put(Under(tg).Y + size.Y <= z.Y - 2 ? Under(tg) : TopRight(size));
                return;
            case Spot.Between when Block(kind.Left) is Rect2 l && Block(kind.Right) is Rect2 r:
                if (r.Position.X - l.End.X < size.X + 16) size = Measure(shortText);
                if (r.Position.X - l.End.X >= size.X + 16)
                {
                    float midY = (Mathf.Max(l.Position.Y, r.Position.Y) + Mathf.Min(l.End.Y, r.End.Y)) / 2;
                    Put(new Vector2((l.End.X + r.Position.X - size.X) / 2, midY - size.Y / 2));
                    return;
                }
                if (tag is Rect2 under) { Put(Under(under)); return; }
                Put(TopRight(size));
                return;
            case Spot.LeftOfRow when tag is Rect2 tg && RowOf(card, kind) is Rect2 row:
            {
                float from = Block(kind.Left) is Rect2 name ? name.End.X + 10 : 4;
                if (row.Position.X - 10 - size.X < from) size = Measure(shortText);
                if (row.Position.X - 10 - size.X >= from)
                {
                    Put(new Vector2(row.Position.X - 10 - size.X, tg.Position.Y + (tg.Size.Y - size.Y) / 2));
                    return;
                }
                Put(Under(tg));
                return;
            }
            case Spot.AboveButton when tag is Rect2 button:
                Put(new Vector2(button.End.X - size.X, button.Position.Y - size.Y - 4));
                return;
            default:
                Put(TopRight(size));
                return;
        }
    }

    /// <summary>
    /// Where a card's XP tag (or main button) is on screen: the control its kind names, together with the pictures
    /// right beside it in the same row (the XP icon next to a "+23"). Null when hidden.
    /// </summary>
    static Rect2? TagOf(Control card, CardKind kind)
    {
        if (Cached(card.GetType(), kind.Tag)?.GetValue(card) is not Control c || !c.IsVisibleInTree()) return null;
        Rect2 r = c.GetGlobalRect();
        if (c is Label && c.GetParent() is BoxContainer row && row is not VBoxContainer)
            foreach (Node n in row.GetChildren())
                if (n is TextureRect { Visible: true } pic && pic.GetIndex() == c.GetIndex() + 1) r = r.Merge(pic.GetGlobalRect());
        return r;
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
        foreach (Control b in _cards.Values)
            if (GodotObject.IsInstanceValid(b) && b.GetNodeOrNull<Control>(LabelName) is { } h) h.Visible = false;
    }

    // ---- the panel under the card's tooltips ----

    void Shown(TextTooltip t)
    {
        if (_show == "off" || _broken || !GodotObject.IsInstanceValid(t) || !t.IsVisibleInTree()) return;
        try
        {
            var (active, card) = TargetOf(t.CurrentTarget);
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

    void Fill(RecipeRate r, object? active, Control? card)
    {
        _lines.Clear();
        double h = r.PerHour;
        Line("Per hour", Kit.Gold);
        Line($"{Num(r.XpPerHour)} XP", Kit.Good);
        foreach (var p in r.Made) Line($"+{Num(p.PerAction * h)} {p.Name}", Kit.Good);
        foreach (var p in r.Used) Line($"-{Num(p.PerAction * h)} {p.Name}", Kit.Bad);
        if (r.SellPerHour > 0) Line($"Sells for {Num(r.SellPerHour)} GP", Kit.Text);
        if (r.Used.Count > 0 && (r.SellPerHour > 0 || r.CostPerHour > 0))
            Line($"Profit {(r.ProfitPerHour >= 0 ? "+" : "")}{Num(r.ProfitPerHour)} GP ({(r.StockOf == "bank" ? "ingredients at their" : r.StockOf + " at its")} sell price)", r.ProfitPerHour >= 0 ? Kit.Good : Kit.Bad);
        string one = r.Each.Length > 0 ? "One " + r.Each : "One";
        Line(r.Success < 0.999 ? $"{one} every {Secs(r.Seconds)}, {r.Success:P0} succeed" : $"{one} every {Secs(r.Seconds)}", Kit.Dim);
        if (r.HpPerAction > 0)
        {
            bool eats = r.Used.Any(p => p.Supply);
            Line($"Loses {Num(r.HpPerAction * h)} HP{(eats ? "" : ", no food selected")}", eats ? Kit.Text : Kit.Bad);
        }
        if (Stock(r) is double secs)
            Line(secs <= 0 ? r.StockOf switch { "bait" => "Out of bait", "food" => "Out of food", _ => "Not enough in the bank to start one" }
                : $"Your {r.StockOf} lasts {Span(secs)}", secs <= 0 ? Kit.Bad : Kit.Text);
        if (!Open(active)) Line("Locked for now", Kit.Dim);
        else if (card?.GetNodeOrNull<Control>(LabelName) is { Visible: true } tagHolder && tagHolder.GetChildCount() > 0 && tagHolder.GetChild<Label>(0).GetThemeColor("font_color") == Kit.Gold)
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
