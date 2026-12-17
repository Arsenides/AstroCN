using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using GamesByMalcs.Melvor2.Entities.Herblore;
using GamesByMalcs.Melvor2.Stats.Nodes;

namespace Astrolabe.UI;

/// <summary>
/// What one recipe gives and uses on average, per action, read from the game's live stats for it. Those stats already
/// hold every bonus (gear, upgrades, mastery, astrology, pets), so the numbers move with them. Each skill is worked out
/// the way the game performs its action; chances count as their long-run average. Used by Course's planner (your own
/// rates) and Spyglass's recipe rates, so the two always agree.
/// </summary>
sealed class RecipeRate
{
    /// <summary>An item or currency made or used. <see cref="PerAction"/> is the average per action (0 or more);
    /// <see cref="ToStart"/> is how many one action needs in the bank to start (0 for what is made).</summary>
    public sealed record Part(Item? Item, Currency? Currency, double PerAction, long ToStart)
    {
        public string Name => Item?.DisplayName.GetPluralText(2) ?? Currency?.DisplayName.ToString() ?? "";
    }

    const string Gold = "MelvorBase:GoldPieces";

    /// <summary>Average seconds per action: a completed item, a cook, a bottle, a burn.</summary>
    public double Seconds { get; private init; }
    /// <summary>Average XP per action (a failed cook gives none).</summary>
    public double Xp { get; private init; }
    /// <summary>The chance an action succeeds (Cooking); 1 elsewhere.</summary>
    public double Success { get; private init; } = 1;
    public List<Part> Made { get; } = new();
    public List<Part> Used { get; } = new();

    public double PerHour => Seconds > 0 ? 3600 / Seconds : 0;
    public double XpPerHour => Xp * PerHour;
    /// <summary>What an hour's products sell for, in gold (gold made directly counts as itself).</summary>
    public double SellPerHour => Made.Sum(GoldOf) * PerHour;
    /// <summary>What an hour uses, at the ingredients' own sell price plus any gold spent.</summary>
    public double CostPerHour => Used.Sum(GoldOf) * PerHour;
    /// <summary>Sell value made minus sell value used: what an hour is worth over selling the ingredients.</summary>
    public double ProfitPerHour => SellPerHour - CostPerHour;

    static double GoldOf(Part p) =>
        p.Item is { SellsFor: { Currency.Id: Gold } price } ? p.PerAction * price.Quantity
        : p.Currency?.Id == Gold ? p.PerAction : 0;

    /// <summary>The rate of a recipe the game holds (ActiveArtisanRecipe, ActiveCookingRecipe, ActiveHerbloreRecipe,
    /// ActiveFiremakingRecipe), or null for any other kind or broken stats. Main thread only.</summary>
    public static RecipeRate? Of(object? active)
    {
        RecipeRate? r = active switch
        {
            ActiveArtisanRecipe a => Artisan(a),
            ActiveCookingRecipe c => Cooking(c),
            ActiveHerbloreRecipe h => Herblore(h),
            ActiveFiremakingRecipe f => Firemaking(f),
            _ => null,
        };
        return r != null && r.Seconds > 0 && !double.IsNaN(r.Seconds) && !double.IsInfinity(r.Seconds) ? r : null;
    }

    /// <summary>
    /// How long the stock lasts at this pace, in seconds: the first thing used that runs out decides. 0 when one action
    /// can't start; null when the recipe uses nothing that runs out.
    /// </summary>
    public double? SecondsOfStock(Func<Item, long> items, Func<Currency, long> coins)
    {
        double? actions = null;
        foreach (Part p in Used)
        {
            long have = p.Item != null ? items(p.Item) : p.Currency != null ? coins(p.Currency) : 0;
            double can = have < p.ToStart ? 0 : p.PerAction > 1e-9 ? have / p.PerAction : double.PositiveInfinity;
            if (double.IsPositiveInfinity(can)) continue;   // always kept: never runs out
            actions = actions == null ? can : Math.Min(actions.Value, can);
        }
        return actions * Seconds;
    }

    // ArtisanActionComponent (Smithing, Crafting, Fletching, Runecrafting, Beastcrafting): each action takes one
    // interval and clears one step, or two with the skip-step chance while more than one is left. On the last step the
    // costs are paid unless preserved, every product rolls its own chance and is doubled with the doubling chance, and
    // the XP is given.
    static RecipeRate Artisan(ActiveArtisanRecipe a)
    {
        var st = a.Stats;
        double keep = 1 - Chance(st.PreservationChance), doubling = 1 + Chance(st.DoublingChance);
        var r = new RecipeRate { Seconds = st.Interval.Value / 1000.0 * ExpectedActions(st.Steps.Value, Chance(st.SkipStepChance)), Xp = st.Experience.XpToAdd.Value };
        foreach (var p in st.Products.Values)
            if (p.Value is { } q) r.Made.Add(new Part(q.Item, null, Clamp01(q.Chance) * q.Quantity * doubling, 0));
        r.AddCosts(st.ItemCost.Values.Select(c => c.Value), st.CurrencyCost.Values.Select(c => c.Value), keep);
        return r;
    }

    // CookingActionComponent: one interval per cook. It succeeds with the success chance; the costs stay with the
    // preservation chance, or on a failed cook also with the fail preservation chance. A successful cook gives one
    // product picked by the products' chances (lowest first), doubled with the doubling chance, and the XP.
    static RecipeRate Cooking(ActiveCookingRecipe c)
    {
        var st = c.Stats;
        double success = Clamp01(st.SuccessChance.Value), doubling = 1 + Chance(st.DoublingChance);
        double used = (1 - Chance(st.PreservationChance)) * (1 - (1 - success) * Chance(st.PreservationChanceOnFail));
        var r = new RecipeRate { Seconds = st.Interval.Value / 1000.0, Xp = success * st.Experience.XpToAdd.Value, Success = success };
        r.PickOne(st.Products.Values.Select(p => p.Value), success * doubling);
        r.AddCosts(st.ItemCost.Values.Select(x => x.Value), st.CurrencyCost.Values.Select(x => x.Value), used);
        return r;
    }

    // HerbloreActionComponent: a batch is preparing, heating and stirring once, then bottling MaxBottledCount times.
    // Each bottling pays the costs unless preserved, gives one potion picked by the products' chances (lowest first),
    // doubled with the doubling chance, and the XP. So one bottle carries its share of the first three stages.
    static RecipeRate Herblore(ActiveHerbloreRecipe h)
    {
        var st = h.Stats;
        int bottles = Math.Max(1, h.MaxBottledCount);
        double ms = (st.PreparingInterval.Value + st.HeatingInterval.Value + st.StirringInterval.Value) / bottles + st.BottlingInterval.Value;
        var r = new RecipeRate { Seconds = ms / 1000.0, Xp = st.Experience.XpToAdd.Value };
        r.PickOne(st.Products.Values.Select(p => p.Value), 1 + Chance(st.DoublingChance));
        r.AddCosts(st.ItemCost.Values.Select(x => x.Value), st.CurrencyCost.Values.Select(x => x.Value), 1 - Chance(st.PreservationChance));
        return r;
    }

    // FiremakingActionComponent: one interval per burn. The costs are paid unless preserved; every product (ashes and
    // the rest) rolls its own chance, and it and the currency reward are doubled with the doubling chance; then the XP.
    static RecipeRate Firemaking(ActiveFiremakingRecipe f)
    {
        var st = f.Stats;
        double doubling = 1 + Chance(st.DoublingChance);
        var r = new RecipeRate { Seconds = st.Interval.Value / 1000.0, Xp = st.Experience.XpToAdd.Value };
        foreach (var p in st.ProductChances.Values)
            if (p.Value is { } q) r.Made.Add(new Part(q.Item, null, Clamp01(q.Chance) * q.Quantity * doubling, 0));
        if (st.CurrencyReward.Value is { Quantity: > 0 } coins) r.Made.Add(new Part(null, coins.Currency, coins.Quantity * doubling, 0));
        r.AddCosts(st.ItemCost.Values.Select(x => x.Value), st.CurrencyCost.Values.Select(x => x.Value), 1 - Chance(st.PreservationChance));
        return r;
    }

    // One product per action, picked by chance: the lowest chance is checked first, each taking its share of what is
    // left, as Cooking and Herblore do.
    void PickOne(IEnumerable<ItemQuantityChance?> products, double times)
    {
        double before = 0;
        foreach (ItemQuantityChance q in products.OfType<ItemQuantityChance>().OrderBy(q => q.Chance))
        {
            double upTo = Math.Min(1, before + Math.Max(0, q.Chance));
            double chance = upTo - before;
            before = upTo;
            if (chance > 0) Made.Add(new Part(q.Item, null, chance * q.Quantity * times, 0));
        }
    }

    void AddCosts(IEnumerable<ItemQuantity?> items, IEnumerable<CurrencyQuantity?> coins, double share)
    {
        foreach (ItemQuantity c in items.OfType<ItemQuantity>())
            if (c.Quantity > 0) Used.Add(new Part(c.Item, null, c.Quantity * share, c.Quantity));
        foreach (CurrencyQuantity c in coins.OfType<CurrencyQuantity>())
            if (c.Quantity > 0) Used.Add(new Part(null, c.Currency, c.Quantity * share, c.Quantity));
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

    static double Chance(ModifierStatNodes? n) => n == null ? 0 : Clamp01(n.Total.Value);
    static double Clamp01(double x) => double.IsNaN(x) ? 0 : Math.Clamp(x, 0, 1);
}
