using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Entities.Herblore;

namespace Astrolabe.Course;

/// <summary>
/// The rules of steps that gather their own ingredients (<see cref="Funding.Self"/> and
/// <see cref="Funding.BankThenSelf"/>), on plain numbers: <see cref="Queue"/> asks when to gather, and
/// <see cref="Starter"/> what an action is worth.
/// </summary>
static class Ingredients
{
    /// <summary>How much better another action must be before a step that uses up the bank leaves the one it is on.</summary>
    const double Better = 1.1;

    /// <summary>
    /// The step needs more of an ingredient: too few for the next action to start, counting only what is above
    /// <paramref name="keep"/>. An action underway goes on until nothing is left, as a Herblore batch uses its herbs
    /// one bottle at a time and stopping it throws the brewing away.
    /// </summary>
    /// <param name="start">What one action needs in the bank to start.</param>
    public static bool Short(int have, int keep, int start, bool underway) => have - keep < (underway ? 1 : start);

    /// <summary>
    /// Stopping the action now would waste what it has done. The game goes from one Herblore batch straight into the
    /// next while there is enough for one bottle, so a batch still preparing counts as not started: that is the time to
    /// stop when there is too little for all of its bottles.
    /// </summary>
    /// <param name="batch">Where the Herblore batch is; null for any other action.</param>
    public static bool Underway(bool running, HerbloreRecipeState? batch) => running && batch != HerbloreRecipeState.Preparing;

    /// <summary>One ingredient of an action.</summary>
    /// <param name="PerHour">How many an hour of the action uses.</param>
    /// <param name="Start">How many it needs in the bank to start.</param>
    /// <param name="GatherHours">Hours to gather one; infinity when it can't be gathered.</param>
    /// <param name="Price">What one sells for (0 when ranking by XP).</param>
    /// <param name="Stock">What the other bank stock used to get one sells for (the ore for a bar).</param>
    public readonly record struct Input(double PerHour, int Start, int Bank, double GatherHours, double Price, double Stock = 0);

    /// <summary>
    /// What an action makes per hour of your own time when it uses the bank first and gathers the rest: over the next
    /// hour of it, what comes from the bank costs its sale value and what is gathered costs the time. Where an
    /// ingredient can't be gathered, over as long as the bank's lasts. Null when it can't start.
    /// </summary>
    /// <param name="made">What an hour of the action makes: GP or XP.</param>
    public static double? BankFirst(double made, IReadOnlyCollection<Input> inputs)
    {
        double making = 1;
        foreach (Input i in inputs.Where(i => i.PerHour > 0 && double.IsInfinity(i.GatherHours)))
        {
            if (i.Bank < Math.Max(1, i.Start)) return null;
            making = Math.Min(making, i.Bank / i.PerHour);
        }
        double sold = 0, gathering = 0;
        foreach (Input i in inputs)
        {
            double uses = i.PerHour * making, banked = Math.Min(i.Bank, uses);
            sold += banked * i.Price + (uses - banked) * i.Stock;
            if (!double.IsInfinity(i.GatherHours)) gathering += (uses - banked) * i.GatherHours;
        }
        return (made * making - sold) / (making + gathering);
    }

    /// <summary>One action that makes an item: how many an hour, and what an hour of it uses.</summary>
    public sealed record Way(double PerHour, IReadOnlyList<(string Item, double PerHour)> In);

    /// <summary>
    /// Hours to get <paramref name="need"/> of an item when the ingredients of its ingredients come from the bank as
    /// far as they go (bars from the ore in it), and what that stock would sell for. The item's own stock is the
    /// caller's to take off first. Infinity when part of it can't be got at all.
    /// </summary>
    /// <param name="ways">The actions open now that make an item.</param>
    /// <param name="gather">Hours to get one from nothing.</param>
    /// <param name="used">Bank stock already spoken for; what this takes is added.</param>
    public static (double Hours, double Sold) Make(string item, double need, Func<string, IEnumerable<Way>> ways, Func<string, double> bank,
        Func<string, double> gather, Func<string, double> price, Dictionary<string, double> used, int depth = 0)
    {
        if (need <= 1e-9) return (0, 0);
        double scratch = need * gather(item);
        if (depth >= 4) return (scratch, 0);
        double Left(string i, Dictionary<string, double> gone) => Math.Max(0, bank(i) - (gone.TryGetValue(i, out double g) ? g : 0));

        // The way that takes the least time with what the bank has for it.
        Way? best = null;
        double bestCost = double.PositiveInfinity;
        foreach (Way w in ways(item).Where(w => w.PerHour > 0))
        {
            double cost = need / w.PerHour;
            foreach (var (i, per) in w.In)
            {
                double missing = per * need / w.PerHour - Left(i, used);
                if (missing > 0) cost += missing * gather(i);
            }
            if (best == null || cost < bestCost) (best, bestCost) = (w, cost);
        }
        if (best == null) return (scratch, 0);

        var taken = new Dictionary<string, double>(used);
        double hours = need / best.PerHour, sold = 0;
        foreach (var (i, per) in best.In)
        {
            double wants = per * need / best.PerHour, take = Math.Min(wants, Left(i, taken));
            taken[i] = (taken.TryGetValue(i, out double u) ? u : 0) + take;
            sold += take * price(i);
            var (h, s) = Make(i, wants - take, ways, bank, gather, price, taken, depth + 1);
            hours += h;
            sold += s;
        }
        if (hours > scratch) return (scratch, 0);   // a chest or the shop is quicker
        foreach (var kv in taken) used[kv.Key] = kv.Value;
        return (hours, sold);
    }

    /// <summary>Hours to gather what <paramref name="making"/> hours of an action use beyond what the bank holds;
    /// infinity when the bank runs out of something that can't be gathered.</summary>
    public static double Gathering(double making, IEnumerable<Input> inputs)
    {
        double hours = 0;
        foreach (Input i in inputs)
        {
            double missing = i.PerHour * making - i.Bank;
            if (missing > 0) hours += missing * i.GatherHours;
        }
        return hours;
    }

    /// <summary>How many hours of making a round gathers for: <paramref name="round"/>, or less when the task it is for
    /// has less left (a little over, as recipes don't always come out at their average). NaN: not known.</summary>
    public static double Batch(double round, double left) => double.IsNaN(left) ? round : Math.Min(round, Math.Max(0, left) * 1.05);

    /// <summary>
    /// Counts a round of gathering for <paramref name="what"/> (an action, and the task it is for). True when it is one
    /// too many: more than 4 in half an hour means they don't last. Each action and task has its own count, so one step
    /// going through several short tasks isn't taken for one that can't be supplied.
    /// </summary>
    public static bool TooMany(Dictionary<string, (double Start, int Count)> rounds, string what, double now)
    {
        if (!rounds.TryGetValue(what, out var r) || now - r.Start > 1800 || now < r.Start) r = (now, 0);
        r.Count++;
        rounds[what] = r;
        return r.Count > 4;
    }

    /// <summary>
    /// The action to work on: the best of <paramref name="ranked"/> (best first), or the one the step is on while the
    /// best is only a little better. Using up the bank lowers an action's rate, so two close ones would otherwise take
    /// turns at every check.
    /// </summary>
    public static ActionRef? Pick(List<(ActionRef Ref, double Score)> ranked, ActionRef? current)
    {
        if (ranked.Count == 0) return null;
        foreach (var (action, score) in ranked)
            if (current != null && action.Target == current.Target && action.Area == current.Area && ranked[0].Score < score * Better)
                return action;
        return ranked[0].Ref;
    }
}
