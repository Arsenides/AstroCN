using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using GamesByMalcs.Melvor2.Entities.Herblore;
using Astrolabe.UI;

namespace Astrolabe.Course;

/// <summary>
/// Your own rates for the making skills, read from the running game. The game keeps a stats object for every recipe
/// with all your bonuses already applied (gear, upgrades, mastery, astrology, pets); Kit's RecipeRate turns each one
/// into per-action numbers the same way the game performs the action (Spyglass's recipe rates use the same), and this
/// puts them over the planner's base (or Tools) rates. Smithing, Crafting, Fletching, Runecrafting and Beastcrafting
/// (artisan recipes), Cooking, Herblore and Firemaking. Other skills keep the rates plan.json or Astrolabe Tools gave.
/// </summary>
static class LiveRates
{
    static PlanData? s_for;
    static double s_at = double.NegativeInfinity;
    const double RefreshSeconds = 60;

    /// <summary>How many rates the last pass replaced (0 when the game isn't loaded yet).</summary>
    public static int Count { get; private set; }

    /// <summary>The skills this covers, for the planner's note.</summary>
    public const string Skills = "Smithing, Crafting, Fletching, Runecrafting, Beastcrafting, Cooking, Herblore and Firemaking";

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
                    IEnumerable<(string Id, object Active)> recipes = c switch
                    {
                        ArtisanActionComponent art => art.ActiveRecipes.Values.Select(r => (r.Recipe.Id, (object)r)),
                        CookingActionComponent cook => cook.ActiveRecipes.Values.Select(r => (r.Recipe.Id, (object)r)),
                        HerbloreActionComponent herb => herb.ActiveRecipes.Values.Select(r => (r.Recipe.Id, (object)r)),
                        FiremakingActionComponent fire => fire.ActiveRecipes.Values.Select(r => (r.Recipe.Id, (object)r)),
                        _ => Enumerable.Empty<(string, object)>(),
                    };
                    foreach (var (id, active) in recipes)
                        n += Put(data, index, skill, Local(id), RecipeRate.Of(active), batch: active is ActiveHerbloreRecipe);
                }
            }
            Count = n;
        }
        catch (Exception ex) { Count = 0; log("Live rates: " + ex.Message); }
    }

    // Herblore: RecipeRate counts one bottle, while the plan's Sec is a whole batch of bottles, so there only the
    // per-hour numbers are replaced.
    static int Put(PlanData data, Dictionary<string, int> index, string skill, string recipe, RecipeRate? a, bool batch)
    {
        if (a == null || !index.TryGetValue(skill + ":" + recipe, out int i)) return 0;
        double perHour = a.PerHour;
        data.Rates[i] = data.Rates[i] with
        {
            Sec = batch ? data.Rates[i].Sec : Math.Round(a.Seconds, 3),
            Xp = a.XpPerHour,
            Out = a.Made.Where(x => x.Item != null).Select(x => (Local(x.Item!.Id), x.PerAction * perHour)).ToList(),
            In = a.Used.Where(x => x.Item != null).Select(x => (Local(x.Item!.Id), x.PerAction * perHour)).ToList(),
        };
        return 1;
    }

    /// <summary>Expected actions to clear <paramref name="steps"/> steps when each can clear one more with chance
    /// <paramref name="skip"/> while more than one is left.</summary>
    public static double ExpectedActions(int steps, double skip) => RecipeRate.ExpectedActions(steps, skip);

    static string Local(string id) => id.Contains(':') ? id[(id.LastIndexOf(':') + 1)..] : id;
}
