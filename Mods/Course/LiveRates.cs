using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Cooking;

namespace Astrolabe.Course;

/// <summary>
/// Your own rates for the making skills, read from the running game. The game keeps a stats object for every recipe
/// with all your bonuses already applied (gear, upgrades, mastery, astrology, pets); this turns each one into per-hour
/// numbers the same way the game performs the action, and puts them over the planner's base (or Tools) rates.
/// Smithing, Crafting, Fletching, Runecrafting and Beastcrafting (artisan recipes) and Cooking. Other skills keep
/// the rates plan.json or Astrolabe Tools gave.
/// </summary>
static class LiveRates
{
    static PlanData? s_for;
    static double s_at = double.NegativeInfinity;
    const double RefreshSeconds = 60;

    /// <summary>How many rates the last pass replaced (0 when the game isn't loaded yet).</summary>
    public static int Count { get; private set; }

    /// <summary>The skills this covers, for the planner's note.</summary>
    public const string Skills = "Smithing, Crafting, Fletching, Runecrafting, Beastcrafting and Cooking";

    /// <summary>Puts your live rates over <paramref name="data"/>. Cheap to call often: it runs at most once a minute per
    /// data set, and straight away for newly loaded data. Main thread only (it reads game objects).</summary>
    public static void Apply(PlanData data, Game? game, Action<string> log)
    {
        if (game == null) return;
        double now = Godot.Time.GetTicksMsec() / 1000.0;
        if (ReferenceEquals(data, s_for) && now - s_at < RefreshSeconds) return;
        s_for = data;
        s_at = now;
        try
        {
            var index = new Dictionary<string, int>();
            for (int i = 0; i < data.Rates.Count; i++) index[data.Rates[i].Id] = i;
            int n = 0;
            foreach (GameEntity e in game.Entities.GetAllObjects())
            {
                string skill = Local(e.Id);
                foreach (object c in e.Components.Values)
                {
                    if (c is ArtisanActionComponent art)
                        foreach (ActiveArtisanRecipe r in art.ActiveRecipes.Values)
                            n += Put(data, index, skill, Local(r.Recipe.Id), Artisan(r));
                    else if (c is CookingActionComponent cook)
                        foreach (ActiveCookingRecipe r in cook.ActiveRecipes.Values)
                            n += Put(data, index, skill, Local(r.Recipe.Id), Cooking(r));
                }
            }
            Count = n;
        }
        catch (Exception ex) { Count = 0; log("Live rates: " + ex.Message); }
    }

    static int Put(PlanData data, Dictionary<string, int> index, string skill, string recipe, PerAction? a)
    {
        if (a == null || !index.TryGetValue(skill + ":" + recipe, out int i)) return 0;
        if (a.Seconds <= 0 || double.IsNaN(a.Seconds) || double.IsInfinity(a.Seconds)) return 0;
        double perHour = 3600 / a.Seconds;
        data.Rates[i] = data.Rates[i] with
        {
            Sec = Math.Round(a.Seconds, 3),
            Xp = a.Xp * perHour,
            Out = a.Out.Select(x => (x.Item, x.Qty * perHour)).ToList(),
            In = a.In.Select(x => (x.Item, x.Qty * perHour)).ToList(),
        };
        return 1;
    }

    /// <summary>One completed recipe: how long it takes and what it gives and uses, on average.</summary>
    sealed record PerAction(double Seconds, double Xp, List<(string Item, double Qty)> Out, List<(string Item, double Qty)> In);

    // ArtisanActionComponent: each action takes one interval and removes one step, or two with the skip-step chance
    // while more than one is left. On the last step the ingredients are used unless preserved, every product rolls its
    // own chance and is doubled with the doubling chance, and the XP is given.
    static PerAction Artisan(ActiveArtisanRecipe r)
    {
        var st = r.Stats;
        double actions = ExpectedActions(st.Steps.Value, Clamp01(st.SkipStepChance.Total.Value));
        double doubling = 1 + Clamp01(st.DoublingChance.Total.Value);
        double keep = 1 - Clamp01(st.PreservationChance.Total.Value);
        var outs = st.Products.Values.Select(p => (Local(p.Value.Item.Id), Clamp01(p.Value.Chance) * p.Value.Quantity * doubling)).ToList();
        var ins = st.ItemCost.Values.Select(c => (Local(c.Value.Item.Id), c.Value.Quantity * keep)).ToList();
        return new PerAction(st.Interval.Value / 1000.0 * actions, st.Experience.XpToAdd.Value, outs, ins);
    }

    // CookingActionComponent: one interval per cook. It succeeds with the success chance (proficiency against
    // difficulty); the ingredients stay with the preservation chance, or on a failed cook with the fail preservation
    // chance. A successful cook gives one product picked by the products' chances (lowest first), doubled with the
    // doubling chance, and the XP.
    static PerAction Cooking(ActiveCookingRecipe r)
    {
        var st = r.Stats;
        double success = Clamp01(st.SuccessChance.Value);
        double doubling = 1 + Clamp01(st.DoublingChance.Total.Value);
        double pres = Clamp01(st.PreservationChance.Total.Value), presFail = Clamp01(st.PreservationChanceOnFail.Total.Value);
        double used = (1 - pres) * (1 - (1 - success) * presFail);
        var outs = new List<(string, double)>();
        double before = 0;
        foreach (var p in st.Products.Values.OrderBy(q => q.Value.Chance))
        {
            double upTo = Math.Min(1, before + p.Value.Chance);
            double chance = Math.Max(0, upTo - before);
            before = upTo;
            if (chance > 0) outs.Add((Local(p.Value.Item.Id), success * chance * p.Value.Quantity * doubling));
        }
        var ins = st.ItemCost.Values.Select(c => (Local(c.Value.Item.Id), c.Value.Quantity * used)).ToList();
        return new PerAction(st.Interval.Value / 1000.0, success * st.Experience.XpToAdd.Value, outs, ins);
    }

    /// <summary>Expected actions to clear <paramref name="steps"/> steps when each action can clear one more with chance
    /// <paramref name="skip"/> while more than one is left.</summary>
    public static double ExpectedActions(int steps, double skip)
    {
        if (steps <= 1) return 1;
        double two = 0, one = 1;   // E(0), E(1)
        for (int k = 2; k <= steps; k++) { double e = 1 + (1 - skip) * one + skip * two; two = one; one = e; }
        return one;
    }

    static double Clamp01(double x) => double.IsNaN(x) ? 0 : Math.Clamp(x, 0, 1);

    static string Local(string id) => id.Contains(':') ? id[(id.LastIndexOf(':') + 1)..] : id;
}
