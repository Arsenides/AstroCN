using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.CurrencyWallets;
using GamesByMalcs.Melvor2.Data.Currencies;

namespace Astrolabe.Course;

/// <summary>
/// One thing that ends a step. A step has one (<see cref="Step.First"/>, which its own Goal, Amount, Item and Skill
/// read and write) and up to three more in <see cref="Step.Or"/>: the first one met ends it.
/// </summary>
public sealed class StepGoal
{
    public Goal Goal { get; set; }
    public int Amount { get; set; }
    public string Skill { get; set; } = "";
    public string SkillName { get; set; } = "";
    /// <summary>The item counted; for a currency goal the currency's id.</summary>
    public string Item { get; set; } = "";
    public string ItemName { get; set; } = "";

    /// <summary>What was counted when the step began.</summary>
    public int StartCount { get; set; }
    /// <summary>More-items goal while the queue is paused: what it had gained at Pause, so items that come in
    /// meanwhile don't count. Null while it runs.</summary>
    public int? Held { get; set; }

    /// <summary>The same goal without its progress.</summary>
    public StepGoal Copy() => new() { Goal = Goal, Amount = Amount, Skill = Skill, SkillName = SkillName, Item = Item, ItemName = ItemName };

    /// <summary>Counts the same thing (whatever the amount), so what it has counted so far still holds.</summary>
    public bool SameCount(StepGoal other) => Goal == other.Goal && Item == other.Item && Skill == other.Skill;

    /// <summary>Goals that can stand beside another in a step. The rest belong to one kind of action and carry more
    /// than a goal can (an observation opens something, a guild rank is the step's whole job).</summary>
    public static bool CanBeExtra(Goal goal) => goal is Goal.UntilStops or Goal.BankCount or Goal.MoreItems or Goal.Level
        or Goal.Minutes or Goal.Times or Goal.Gold or Goal.JournalLevel or Goal.ItemLeft or Goal.Currency;

    /// <summary>The goal in words, for the step it belongs to.</summary>
    public string Text(Step s) => Goal switch
    {
        Goal.UntilStops when s.IsDungeon => "until the run is done",
        Goal.UntilStops => "until it stops by itself",
        Goal.Level => $"until {SkillName} level {Amount}",
        Goal.BankCount => $"until {Amount:N0} {ItemName} in the bank",
        Goal.MoreItems => $"until {Amount:N0} more {ItemName}",
        Goal.Minutes => $"for {Queue.Minutes(Amount)}",
        Goal.Times when s.IsSlayer => $"{Amount:N0} task{(Amount == 1 ? "" : "s")} done",
        Goal.Times when s.IsDungeon => $"{Amount:N0} run{(Amount == 1 ? "" : "s")}",
        Goal.Times => $"{Amount:N0} time{(Amount == 1 ? "" : "s")}",
        Goal.Gold => $"until you have {Amount:N0} GP",
        Goal.Technique => $"until {ItemName} reaches level {Amount}",
        Goal.JournalLevel => $"until its journal level {Amount}",
        Goal.Observed => $"until you observe {ItemName}" + (s.Opens != null ? $" (opens {s.Opens.Label})" : ""),
        Goal.Knowledge => $"until {ItemName} has {Amount:N0} knowledge",
        Goal.MinorNodes => $"until {ItemName} can unlock minor node {Amount}",
        Goal.MasteryRank => $"until {ItemName}",
        Goal.ItemLeft => Amount == 0 ? $"until no {ItemName} are left" : $"until only {Amount:N0} {ItemName} are left",
        Goal.Currency => $"until you have {Amount:N0} {ItemName}",
        _ => "",
    };
}

public enum ConditionKind
{
    Level,       // a skill's level (Id: the skill)
    BankCount,   // how many of an item the bank holds (Id: the item)
    ItemVsItem,  // the bank's count of one item against another (Id and Other)
    Currency,    // how much of a currency you have (Id: the currency)
}

/// <summary>What a step does when its turn comes and one of its conditions doesn't hold.</summary>
public enum IfNot
{
    Skip,   // pass over it
    Wait,   // hold the queue there (doing the idle action) until they all hold
}

/// <summary>An "only if" on a step: checked once, when the step's turn comes.</summary>
public sealed class StepCondition
{
    public ConditionKind Kind { get; set; }
    /// <summary>False: at least the amount (or as many as the other item). True: less than it.</summary>
    public bool Below { get; set; }
    public int Amount { get; set; }
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Item against item: the second one.</summary>
    public string Other { get; set; } = "";
    public string OtherName { get; set; } = "";

    public StepCondition Copy() => new() { Kind = Kind, Below = Below, Amount = Amount, Id = Id, Name = Name, Other = Other, OtherName = OtherName };

    /// <summary>Whether <paramref name="have"/> passes against the amount or, for item against item, the other's count.</summary>
    public bool Passes(long have, long other = 0)
    {
        long want = Kind == ConditionKind.ItemVsItem ? other : Amount;
        return Below ? have < want : have >= want;
    }

    public bool Holds(Game game) => Kind switch
    {
        ConditionKind.Level => Passes(Queue.Level(game, Id)),
        ConditionKind.BankCount => Passes(Queue.BankCount(game, Id)),
        ConditionKind.ItemVsItem => Passes(Queue.BankCount(game, Id), Queue.BankCount(game, Other)),
        ConditionKind.Currency => Passes(Money.Have(game, Id)),
        _ => true,
    };

    /// <summary>"Fishing is level 40 or higher", to follow "only if" or "waiting until".</summary>
    public string Text() => Kind switch
    {
        ConditionKind.Level => Below ? $"{Name} is below level {Amount}" : $"{Name} is level {Amount} or higher",
        ConditionKind.BankCount => Below ? $"the bank has fewer than {Amount:N0} {Name}" : $"the bank has {Amount:N0} {Name} or more",
        ConditionKind.ItemVsItem => Below ? $"the bank has fewer {Name} than {OtherName}" : $"the bank has at least as many {Name} as {OtherName}",
        ConditionKind.Currency => Below ? $"you have less than {Amount:N0} {Name}" : $"you have {Amount:N0} {Name} or more",
        _ => "",
    };
}

/// <summary>Currencies by id: GP, Slayer Coins, Prayer Points and whatever else the game adds.</summary>
static class Money
{
    static IEnumerable<ICurrencyWallet> Wallets(Game game)
    {
        if (ShopSource.Shop(game)?.Wallet is { } shop) yield return shop;
        if (game.Entities.GetAllObjects().OfType<GamesByMalcs.Melvor2.Entities.Combat.CombatEntity>().FirstOrDefault()?.Prayer.Wallet is { } prayer) yield return prayer;
    }

    /// <summary>Every currency you can have, in the game's order.</summary>
    public static List<Currency> All(Game game) => Wallets(game).SelectMany(w => w.Stacks.Keys).Distinct().ToList();

    /// <summary>The currency with this id (with or without its namespace), or null.</summary>
    public static Currency? Find(Game game, string id) => All(game).FirstOrDefault(c => c.Id == id || Catalog.Local(c.Id) == id);

    public static long Have(Game game, string id)
    {
        foreach (ICurrencyWallet w in Wallets(game))
            if (w.Stacks.Keys.FirstOrDefault(c => c.Id == id) is { } cur) return w.GetQuantity(cur);
        return 0;
    }
}
