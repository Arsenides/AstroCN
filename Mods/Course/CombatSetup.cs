// Item.Capabilities.TryGet has no nullability attributes; every out value below is checked by its bool.
#pragma warning disable CS8600
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.CombatAreas;
using GamesByMalcs.Melvor2.Components.CombatFood;
using GamesByMalcs.Melvor2.Components.CombatLevels;
using GamesByMalcs.Melvor2.Components.Equipment;
using GamesByMalcs.Melvor2.Components.Loadouts;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Modifiers;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Combat;

namespace Astrolabe.Course;

/// <summary>
/// Per combat step: which weapon to hold and which stance to fight in. Damage type is the same for every weapon
/// ("Normal"); what differs per monster is its defence bonus against each stance (Stab, Slash, Crush, Accurate...),
/// and a weapon decides which stances you can use. "Best" scores every weapon you own in the loadout's style,
/// with each of its stances, using the game's formulas (hit chance, max hit, protection, attack speed).
/// </summary>
static class CombatSetup
{
    public const string Best = "*best";

    public sealed record Weapon(Item Item, EquipmentCapability Eq, WeaponCapability W, bool Usable, string Why)
    {
        public CombatStyle Style => W.Type.Stances[0].CombatStyle;
        public string Stances => string.Join(", ", W.Type.Stances.Select(s => s.DisplayName.ToString()));
    }

    public sealed record Pick(Weapon? Weapon, AttackStance Stance, double Dps, Item? Offhand = null);

    // ---- the offhand ----

    static EquipmentSlot? OffhandSlot(EquipmentComponent eq) =>
        eq.Config.EquipmentSlots.FirstOrDefault(s => s.FitsType.Id.EndsWith(":Offhand"));

    /// <summary>A two-handed weapon takes the offhand slot too.</summary>
    static bool TwoHanded(EquipmentComponent eq, EquipmentCapability weapon) =>
        OffhandSlot(eq) is EquipmentSlot off && weapon.OccupiesSlots?.Contains(off) == true;

    static Item? CurrentOffhand(EquipmentComponent eq) =>
        OffhandSlot(eq) is EquipmentSlot off && eq.TryGetActiveSlot(off, out IActiveEquipmentSlot? a) && !a.IsEmpty && !a.IsOccupied ? a.Equipped.Item : null;

    /// <summary>Offhands you can wear: the one on now and any in the bank.</summary>
    static List<Item> Offhands(Game game, EquipmentComponent eq)
    {
        var list = new List<Item>();
        if (OffhandSlot(eq) is not EquipmentSlot off) return list;
        if (CurrentOffhand(eq) is Item on) list.Add(on);
        ActionComponent? any = Catalog.AnyAction(game);
        if (any != null)
            foreach (var st in any.Inventory.Stacks)
                if (st.Quantity > 0 && st.Item.Capabilities.TryGet<EquipmentCapability>(out EquipmentCapability e) && e.Type == off.FitsType && e.Requirements.AreMet)
                    list.Add(st.Item);
        return list.Distinct().ToList();
    }

    static CombatEntity? Combat(Game game) => game.Entities.GetAllObjects().OfType<CombatEntity>().FirstOrDefault();

    // ---- monsters ----

    /// <summary>The monsters a combat step fights: one, or every monster of a dungeon.</summary>
    public static List<Enemy> Enemies(Game game, ActionRef r)
    {
        var list = new List<Enemy>();
        CombatAreasComponent? areas = Combat(game)?.Components.Values.OfType<CombatAreasComponent>().FirstOrDefault();
        if (areas == null) return list;
        BaseCombatArea? area = areas.ActiveAreas.Keys.FirstOrDefault(a => a.Id == r.Area);
        if (area is CombatArea ca) { if (ca.Enemies.FirstOrDefault(e => e.Id == r.Target) is Enemy e) list.Add(e); }
        else if (area is Dungeon d) CollectEnemies(d.Enemies, list, 0);
        return list.Distinct().ToList();
    }

    static void CollectEnemies(object o, List<Enemy> into, int depth)
    {
        if (depth > 4) return;
        if (o is Enemy e) { into.Add(e); return; }
        if (o is IEnumerable list && o is not string) { foreach (object? x in list) if (x != null) CollectEnemies(x, into, depth + 1); return; }
        foreach (PropertyInfo p in o.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            if (p.GetIndexParameters().Length == 0 && (typeof(Enemy).IsAssignableFrom(p.PropertyType) || p.Name == "Enemies"))
                try { if (p.GetValue(o) is object v) CollectEnemies(v, into, depth + 1); } catch { }
    }

    /// <summary>Every attack stance in the game, in its own order (Stab, Slash, Crush, Block, Accurate...).</summary>
    public static List<AttackStance> AllStances(Game game)
    {
        try { return game.Data.GetDataRegistryOutput<AttackStance>().GetAllObjects().ToList(); }
        catch { return new(); }
    }

    /// <summary>How hard a monster is to hit with each stance: its defence bonus, lower is easier.</summary>
    public static string DefenceText(Game game, List<Enemy> enemies)
    {
        if (enemies.Count == 0) return "";
        var parts = new List<string>();
        foreach (var group in AllStances(game).GroupBy(s => s.CombatStyle))
        {
            var vals = group.Select(s => (s.DisplayName.ToString(), enemies.Average(e => e.Stats.GetCombatStatTotal(s.EvasionStat)))).ToList();
            double low = vals.Min(v => v.Item2);
            parts.Add(group.Key.DisplayName.ToString() + ": " + string.Join(", ", vals.Select(v => $"{v.Item1} {v.Item2:0}{(v.Item2 == low && vals.Count > 1 ? " (weakest)" : "")}")));
        }
        string who = enemies.Count == 1 ? enemies[0].DisplayName.ToString() : $"{enemies.Count} dungeon monsters (average)";
        return $"{who}: defence by stance, lower is easier to hit\n" + string.Join("\n", parts);
    }

    /// <summary>One short line: each style's weakest stance against these monsters ("Crush 92 (Melee)").</summary>
    public static string WeakestText(Game game, List<Enemy> enemies)
    {
        if (enemies.Count == 0) return "";
        var parts = new List<string>();
        foreach (var group in AllStances(game).GroupBy(s => s.CombatStyle))
        {
            var low = group.Select(s => (Name: s.DisplayName.ToString(), Def: enemies.Average(e => e.Stats.GetCombatStatTotal(s.EvasionStat)))).OrderBy(v => v.Def).First();
            parts.Add($"{low.Name} {low.Def:0} ({group.Key.DisplayName})");
        }
        string who = enemies.Count == 1 ? enemies[0].DisplayName.ToString() : $"{enemies.Count} dungeon monsters, averaged";
        return $"{who}. Weakest defence: {string.Join(", ", parts)}. Lower is easier to hit; hover for every stance.";
    }

    // ---- weapons ----

    /// <summary>Weapons you hold or have in the bank. Unusable ones (level, ammo) say why.</summary>
    public static List<Weapon> Owned(Game game)
    {
        var list = new List<Weapon>();
        CombatEntity? ce = Combat(game);
        if (ce == null) return list;
        EquipmentComponent eq = ce.Equipment;
        void Consider(Item item)
        {
            if (!item.Capabilities.TryGet<WeaponCapability>(out WeaponCapability w) || !item.Capabilities.TryGet<EquipmentCapability>(out EquipmentCapability e)) return;
            string why = !e.Requirements.AreMet ? "level too low"
                : w.RequiredAmmoType != null && !eq.IsAmmoEquipped(w.RequiredAmmoType) ? "needs ammo equipped"
                : "";
            list.Add(new Weapon(item, e, w, why.Length == 0, why));
        }
        if (eq.CurrentWeapon != eq.DefaultWeapon) Consider(eq.CurrentWeapon.Item);
        ActionComponent? any = Catalog.AnyAction(game);
        if (any != null) foreach (var st in any.Inventory.Stacks) if (st.Quantity > 0) Consider(st.Item);
        return list.DistinctBy(w => w.Item.Id).OrderBy(w => w.Style.DisplayName.ToString()).ThenBy(w => w.Item.DisplayName.ToString()).ToList();
    }

    /// <summary>The weapon a loadout holds (the current gear for the loadout being worn). Null: unarmed or unknown.</summary>
    public static WeaponCapability? LoadoutWeapon(Game game, string? loadoutId, out string name)
    {
        name = "unarmed";
        CombatEntity? ce = Combat(game);
        if (ce == null) return null;
        EquipmentComponent eq = ce.Equipment;
        EquipmentItem? item;
        if (string.IsNullOrEmpty(loadoutId) || loadoutId == Gear.CurrentId(game))
            item = eq.CurrentWeapon == eq.DefaultWeapon ? null : new EquipmentItem(eq.CurrentWeapon.Item, eq.CurrentWeapon.Equipment);
        else
        {
            LoadoutSlot? slot = ce.Loadouts.ActiveLoadouts.Keys.FirstOrDefault(k => k.Id == loadoutId);
            item = slot == null ? null : eq.GetComparedItem(eq.DefaultWeapon.Equipment.Type, slot);
        }
        if (item == null || !item.Item.Capabilities.TryGet<WeaponCapability>(out WeaponCapability w)) return eq.DefaultWeapon.Weapon;
        name = item.Item.DisplayName.ToString();
        return w;
    }

    // ---- scoring ----

    /// <summary>Average damage per second against the monsters with this weapon and stance, from the game's formulas.
    /// Modifiers that scale every weapon alike (prayers, potions) are left out; they do not change the ranking.
    /// Returns -1 for magic, where the spell decides the damage.</summary>
    public static double Dps(Game game, List<Enemy> enemies, Weapon? weapon, AttackStance st, Item? offhand = null, Item? ammo = null)
    {
        CombatEntity? ce = Combat(game);
        if (ce == null || enemies.Count == 0) return -1;
        EquipmentComponent eq = ce.Equipment;
        CombatStyle style = st.CombatStyle;
        if (style.MaxHitFormula is not StrengthBonusMaxHitFormula f) return -1;

        // The gear you would wear: what is on now, minus what the weapon pushes out, plus the weapon.
        var removed = new HashSet<Item>();
        if (weapon != null && !eq.IsItemEquipped(weapon.Item))
        {
            if (eq.CurrentWeapon != eq.DefaultWeapon) removed.Add(eq.CurrentWeapon.Item);
            AvailableEquipmentSlot? at = eq.GetAvailableSlotsForItem(weapon.Item).FirstOrDefault();
            if (at != null) foreach (IActiveEquipmentSlot r in at.Replaces) if (r.Equipped != null) removed.Add(r.Equipped.Item);
        }
        var gear = new List<EquipmentCapability>();
        foreach (Item i in eq.EquippedItems)
            if (!removed.Contains(i) && i.Capabilities.TryGet<EquipmentCapability>(out EquipmentCapability c)) gear.Add(c);
        if (weapon != null && !eq.IsItemEquipped(weapon.Item)) gear.Add(weapon.Eq);
        if (!gear.Any(g => g.Type == eq.DefaultWeapon.Equipment.Type)) gear.Add(eq.DefaultWeapon.Equipment);
        // With a one-handed weapon, the offhand being tried replaces whatever offhand is on.
        EquipmentCapability held = weapon?.Eq ?? eq.CurrentWeapon.Equipment;
        if (offhand != null && !TwoHanded(eq, held) && offhand.Capabilities.TryGet<EquipmentCapability>(out EquipmentCapability oc))
        {
            if (CurrentOffhand(eq) is Item on && !removed.Contains(on) && on.Capabilities.TryGet<EquipmentCapability>(out EquipmentCapability onc)) gear.Remove(onc);
            if (!gear.Contains(oc)) gear.Add(oc);
        }
        // Arrows or bolts being tried (the ones that ran out are gone already).
        if (ammo != null && ammo.Capabilities.TryGet<EquipmentCapability>(out EquipmentCapability ac) && !gear.Contains(ac)) gear.Add(ac);

        double Stat(GamesByMalcs.Melvor2.Components.CombatStats.CombatStat s) => gear.Sum(g => g.Stats.GetCombatStatTotal(s));
        static int Lvl(CombatLevel l) => l.Component?.Level ?? 1;

        double eff = style.AccuracyRatingLevels.Sum(r => r.Ratio * Lvl(r.Level));
        double acc = Math.Floor((eff + 9) * (Stat(st.AccuracyStat) + 64));
        double L = f.Levels.Sum(r => r.Ratio * Lvl(r.Level));
        double maxHit = Math.Max(1, Math.Floor(22 + L + (L + 17) * Stat(f.StrengthBonusStat) / 64));
        double power = Math.Max(1, gear.Sum(g => g.Stats.PowerRatings.Sum(p => p.Value)));
        double interval = Stat(style.AttackIntervalStat);
        interval = Math.Max(250, interval <= 0 ? 3000 : interval);

        double total = 0;
        foreach (Enemy e in enemies)
        {
            double eEff = style.EvasionLevels.Sum(r => r.Ratio * (e.Levels.TryGetValue(r.Level, out int v) ? v : 1));
            double ev = Math.Max(1, Math.Floor((eEff + 9) * (e.Stats.GetCombatStatTotal(st.EvasionStat) + 64)));
            double hit = acc >= ev ? 1 - ev / (2 * acc) : acc / (2 * ev);
            double prot = e.Stats.ProtectionRatings.Sum(p => p.Value);
            double res = Math.Clamp(prot / (power + prot), 0, 0.7);
            total += hit * (1 + maxHit) / 2 * (1 - res) / (interval / 1000.0);
        }
        return total / enemies.Count;
    }

    /// <summary>The best stance for one weapon (null: the weapon held now), with the best offhand you own for it.</summary>
    public static Pick? BestStance(Game game, List<Enemy> enemies, Weapon? weapon)
    {
        EquipmentComponent? eq = Combat(game)?.Equipment;
        if (eq == null) return null;
        WeaponType type = weapon?.W.Type ?? eq.CurrentWeapon.Weapon.Type;
        bool twoHanded = TwoHanded(eq, weapon?.Eq ?? eq.CurrentWeapon.Equipment);
        var offhands = twoHanded ? new List<Item?> { null } : Offhands(game, eq).Cast<Item?>().Append(null).ToList();
        return type.Stances
            .SelectMany(s => offhands.Select(o => new Pick(weapon, s, Dps(game, enemies, weapon, s, o), o)))
            .Where(p => p.Dps >= 0).MaxBy(p => p.Dps);
    }

    /// <summary>The best usable weapon and stance in one combat style (the style of the weapon held after the loadout swap).</summary>
    public static Pick? BestWeapon(Game game, List<Enemy> enemies, CombatStyle style)
    {
        var picks = Owned(game).Where(w => w.Usable && w.Style == style).Select(w => BestStance(game, enemies, w)).Where(p => p != null).Select(p => p!);
        return picks.MaxBy(p => p.Dps);
    }

    // ---- running out mid-fight ----

    /// <summary>
    /// Food to fight with from the bank: the fight's own bonus food first, then the biggest heal. Never another skill's
    /// bonus food (thieving sushi, agility soup: kept for their bonus) and never food hidden in the game's food list.
    /// </summary>
    public static Item? NextFood(Game game)
    {
        CombatEntity? ce = Combat(game);
        ActionComponent? any = Catalog.AnyAction(game);
        if (ce == null || any == null) return null;
        FoodComponent fc = ce.Food;
        Item? best = null;
        bool bestBonus = false;
        int bestHeal = -1;
        foreach (var st in any.Inventory.Stacks)
        {
            if (st.Quantity <= 0 || !st.Item.Capabilities.TryGet<FoodCapability>(out FoodCapability f) || f == null) continue;
            if (f.Bonuses != null && f.Bonuses.Component != fc) continue;
            if (fc.IsItemHidden(st.Item) || any.Inventory.GetQuantity(st.Item) <= 0) continue;
            bool bonus = f.Bonuses != null;
            if (best == null || (bonus && !bestBonus) || (bonus == bestBonus && f.BaseHealing > bestHeal))
            {
                best = st.Item;
                bestBonus = bonus;
                bestHeal = f.BaseHealing;
            }
        }
        return best;
    }

    /// <summary>Selects <see cref="NextFood"/> for the fight. Returns what it did ("now eating Shark (240 in the bank)"), or "".</summary>
    public static string SwapFood(Game game)
    {
        CombatEntity? ce = Combat(game);
        Item? food = NextFood(game);
        if (ce == null || food == null) return "";
        ce.Food.SelectFood(food);
        return ce.Food.SelectedFood?.Item == food ? $"now eating {food.DisplayName} ({Queue.BankCount(game, food.Id):N0} in the bank)" : "";
    }

    /// <summary>The weapon held needs arrows or bolts and none are on (they ran out), so it can't attack.</summary>
    public static bool OutOfAmmo(Game game)
    {
        EquipmentComponent? eq = Combat(game)?.Equipment;
        if (eq == null || eq.CurrentWeapon.Weapon.RequiredAmmoType is not { } t) return false;
        return !eq.IsAmmoEquipped(t);
    }

    /// <summary>How many of an item are worn as the ammo of the weapon held (they aren't in the bank then).</summary>
    public static int AmmoWorn(Game game, string itemId) => WornAmmo(game, out int n) is { } ammo && ammo.Id == itemId ? n : 0;

    /// <summary>The ammo worn and how many, or null.</summary>
    public static Item? WornAmmo(Game game, out int count)
    {
        count = 0;
        EquipmentComponent? eq = Combat(game)?.Equipment;
        if (eq == null) return null;
        foreach (EquipmentSlot slot in eq.Config.EquipmentSlots)
            if (eq.TryGetActiveSlot(slot, out IActiveEquipmentSlot? a) && a is { IsEmpty: false, IsOccupied: false }
                && a.Equipped is { } worn && worn.Equipment.AmmoType != null)
            {
                count = a.Quantity;
                return worn.Item;
            }
        return null;
    }

    /// <summary>
    /// The stance held casts spells and the bank can't pay the spell's runes, so the game skips every attack: the runes
    /// it lacks ("Fire Runes"), or "" when it can cast or doesn't need to.
    /// </summary>
    public static string RunesShort(Game game)
    {
        if (Combat(game) is not { } ce) return "";
        if (!ce.Player.GetSelectedStance(ce.Equipment.CurrentWeapon.Weapon.Type).CombatStyle.UsesSpells) return "";
        if (ce.MagicSpells.SelectedSpell is not { } spell) return "";
        var lacks = spell.RuneStats.RuneCosts.Values.Select(v => v.Value).Where(c => c.Quantity > 0)
            .GroupBy(c => c.Item).Where(g => ce.MagicSpells.Inventory.GetQuantity(g.Key) < g.Sum(c => c.Quantity))
            .Select(g => g.Key.DisplayName.GetPluralText(2)).ToList();
        return string.Join(" and ", lacks);
    }

    /// <summary>
    /// Puts on the strongest ammo in the bank that the weapon held can fire and you can equip: the most damage against
    /// the step's monsters in the stance you fight in, or the most valuable where that can't be worked out. All of the
    /// stack goes on. Returns what it did ("put on 1,200 Mithril Arrows"), or "" when there is none.
    /// </summary>
    public static string MoreAmmo(Game game, ActionRef r)
    {
        CombatEntity? ce = Combat(game);
        ActionComponent? any = Catalog.AnyAction(game);
        if (ce == null || any == null) return "";
        EquipmentComponent eq = ce.Equipment;
        if (eq.CurrentWeapon.Weapon.RequiredAmmoType is not { } type) return "";
        var fits = new List<Item>();
        foreach (var st in any.Inventory.Stacks)
            if (st.Quantity > 0 && st.Item.Capabilities.TryGet<EquipmentCapability>(out EquipmentCapability e) && e != null
                && e.AmmoType == type && e.Requirements.AreMet && any.Inventory.GetQuantity(st.Item) > 0)
                fits.Add(st.Item);
        fits = fits.Distinct().ToList();
        if (fits.Count == 0) return "";
        List<Enemy> enemies = Enemies(game, r);
        AttackStance stance = ce.Player.GetSelectedStance(eq.CurrentWeapon.Weapon.Type);
        double Score(Item i) { try { return Dps(game, enemies, null, stance, null, i); } catch { return -1; } }
        static double Value(Item i) => i.SellsFor != null ? i.SellsFor.Quantity : 0;
        var scored = fits.Select(i => (Item: i, Dps: Score(i))).ToList();
        Item pick = scored.All(x => x.Dps < 0) ? fits.OrderByDescending(Value).First()
            : scored.OrderByDescending(x => x.Dps).ThenByDescending(x => Value(x.Item)).First().Item;
        AvailableEquipmentSlot? at = eq.GetAvailableSlotsForItem(pick).FirstOrDefault();
        if (at == null) return "";
        int have = Queue.BankCount(game, pick.Id);
        ce.ItemEquipping.EquipItem(pick, Math.Max(1, have), at.Slot.Slot);
        return eq.IsAmmoEquipped(type) ? $"put on {have:N0} {pick.DisplayName}" : "";
    }

    // ---- applying at step start ----

    /// <summary>Puts on the step's weapon and stance after its loadout. Returns what changed (for History), or why not.</summary>
    public static string Apply(Game game, QueueState state, Step s)
    {
        CombatEntity? ce = Combat(game);
        if (ce == null) return "";
        if (s.Weapon.Length == 0 && s.Stance.Length == 0)
        {
            // Nothing to change but the slayer gauntlet: give back any swapped weapon or offhand, then check the task.
            var parts = new[] { RestoreWeapon(game, state), RestoreOffhand(game, state), Slayer(game, state, Enemies(game, s.Effective)) };
            return string.Join(", ", parts.Where(x => x.Length > 0));
        }
        EquipmentComponent eq = ce.Equipment;
        List<Enemy> enemies = Enemies(game, s.Effective);
        var said = new List<string>();

        Pick? best = null;
        if (s.Weapon == Best)
        {
            CombatStyle style = eq.CurrentWeapon.Weapon.Type.Stances[0].CombatStyle;
            best = BestWeapon(game, enemies, style);
            if (best?.Weapon == null) said.Add($"no usable {style.DisplayName} weapon to pick from");
            else
            {
                said.Add(Equip(game, state, best.Weapon));
                said.Add(FillOffhand(game, state, best.Offhand, replace: true));
            }
        }
        else if (s.Weapon.Length > 0)
        {
            Weapon? w = Owned(game).FirstOrDefault(x => x.Item.Id == s.Weapon);
            if (w == null) said.Add("that weapon is not in the bank");
            else if (!w.Usable) said.Add($"{w.Item.DisplayName}: {w.Why}");
            else
            {
                said.Add(Equip(game, state, w));
                // An empty offhand next to a one-handed weapon (a two-hander before took it): put the best one in.
                if (CurrentOffhand(eq) == null) said.Add(FillOffhand(game, state, BestStance(game, enemies, null)?.Offhand, replace: false));
            }
        }
        else said.Add(Restore(game, state));

        said.Add(Slayer(game, state, enemies));

        WeaponType type = eq.CurrentWeapon.Weapon.Type;
        AttackStance? stance = null;
        if (s.Stance == Best || (s.Weapon == Best && s.Stance.Length == 0)) stance = (best?.Weapon?.Item == eq.CurrentWeapon.Item ? best : BestStance(game, enemies, null))?.Stance;
        else if (s.Stance.Length > 0)
        {
            stance = type.Stances.FirstOrDefault(x => x.Id == s.Stance);
            if (stance == null) said.Add($"{eq.CurrentWeapon.Item.DisplayName} has no {Name(game, s.Stance)} stance");
        }
        if (stance != null && type.Stances.Contains(stance))
        {
            ce.Player.SetSelectedStance(type, stance);
            said.Add($"{stance.DisplayName} stance");
        }
        return string.Join(", ", said.Where(x => x.Length > 0));
    }

    static string Name(Game game, string stanceId) => AllStances(game).FirstOrDefault(x => x.Id == stanceId)?.DisplayName.ToString() ?? stanceId;

    static string Equip(Game game, QueueState state, Weapon w)
    {
        CombatEntity ce = Combat(game)!;
        EquipmentComponent eq = ce.Equipment;
        if (eq.IsItemEquipped(w.Item)) return $"holding {w.Item.DisplayName}";
        string loadout = Gear.CurrentId(game) ?? "";
        // Remember the loadout's own weapon and offhand: the game saves whatever is worn back into the loadout when it
        // swaps away, and a two-handed weapon pushes the offhand into the bank.
        if (!state.WeaponRestore.ContainsKey(loadout))
            state.WeaponRestore[loadout] = eq.CurrentWeapon == eq.DefaultWeapon ? "" : eq.CurrentWeapon.Item.Id;
        if (!state.OffhandRestore.ContainsKey(loadout))
            state.OffhandRestore[loadout] = CurrentOffhand(eq)?.Id ?? "";
        AvailableEquipmentSlot? at = eq.GetAvailableSlotsForItem(w.Item).FirstOrDefault();
        if (at == null) return $"no slot for {w.Item.DisplayName}";
        ce.ItemEquipping.EquipItem(w.Item, 1, at.Slot.Slot);
        return eq.IsItemEquipped(w.Item) ? $"holding {w.Item.DisplayName}" : $"could not equip {w.Item.DisplayName} (bank full?)";
    }

    /// <summary>Puts an offhand on next to a one-handed weapon. <paramref name="replace"/>: swap out one already on.</summary>
    static string FillOffhand(Game game, QueueState state, Item? offhand, bool replace)
    {
        CombatEntity ce = Combat(game)!;
        EquipmentComponent eq = ce.Equipment;
        if (offhand == null || eq.IsItemEquipped(offhand) || TwoHanded(eq, eq.CurrentWeapon.Equipment)) return "";
        if (!replace && CurrentOffhand(eq) != null) return "";
        if (OffhandSlot(eq) is not EquipmentSlot off) return "";
        string loadout = Gear.CurrentId(game) ?? "";
        if (!state.OffhandRestore.ContainsKey(loadout)) state.OffhandRestore[loadout] = CurrentOffhand(eq)?.Id ?? "";
        ce.ItemEquipping.EquipItem(offhand, 1, off);
        return eq.IsItemEquipped(offhand) ? $"offhand {offhand.DisplayName}" : $"could not equip {offhand.DisplayName}";
    }

    /// <summary>Gives the worn loadout its own weapon, offhand and gloves back if a step swapped them.</summary>
    public static string Restore(Game game, QueueState state)
    {
        string weapon = RestoreWeapon(game, state);
        string offhand = RestoreOffhand(game, state);
        string slots = RestoreSlots(game, state);
        string light = LightOff(game, state);
        return string.Join(", ", new[] { weapon, offhand, slots, light }.Where(x => x.Length > 0));
    }

    // ---- slayer gauntlet ----

    static GamesByMalcs.Melvor2.Components.SlayerTasks.SlayerTasksComponent? Tasks(Game game) =>
        game.Entities.GetAllObjects().SelectMany(e => e.Components.Values)
            .OfType<GamesByMalcs.Melvor2.Components.SlayerTasks.SlayerTasksComponent>().FirstOrDefault();

    /// <summary>True when any of the step's monsters is a current slayer task (any master).</summary>
    public static bool IsTask(Game game, List<Enemy> enemies)
    {
        var t = Tasks(game);
        return t != null && enemies.Any(t.HasTaskForEnemy);
    }

    /// <summary>The best slayer gauntlet you own and can wear: the one worth most (the game has one today, the Basic
    /// Slayer Gauntlet; before, the last one in bank order won, whatever it was).</summary>
    static Item? Gauntlet(Game game)
    {
        Item? best = null;
        var eq = Combat(game)?.Equipment;
        if (eq == null) return null;
        var bank = Catalog.AnyAction(game)?.Inventory.Stacks.Where(st => st.Quantity > 0).Select(st => st.Item) ?? Enumerable.Empty<Item>();
        foreach (Item i in eq.EquippedItems.Concat(bank).Distinct())
            if (i.Id.Contains("SlayerGauntlet") && i.Capabilities.TryGet<EquipmentCapability>(out EquipmentCapability e) && e.Requirements.AreMet
                && (best == null || i.SellsFor.Quantity > best.SellsFor.Quantity))
                best = i;
        return best;
    }

    /// <summary>Fighting a slayer task: the gauntlet goes in its slot (over the loadout's gloves), remembering those.</summary>
    static string Slayer(Game game, QueueState state, List<Enemy> enemies)
    {
        if (!state.SlayerGauntlet || !IsTask(game, enemies)) return RestoreSlots(game, state);
        Item? g = Gauntlet(game);
        CombatEntity ce = Combat(game)!;
        EquipmentComponent eq = ce.Equipment;
        if (g == null || eq.IsItemEquipped(g)) return "";
        AvailableEquipmentSlot? at = eq.GetAvailableSlotsForItem(g).FirstOrDefault();
        if (at == null) return "";
        string key = $"{Gear.CurrentId(game) ?? ""}|{at.Slot.Slot.Id}";
        if (!state.SlotRestore.ContainsKey(key)) state.SlotRestore[key] = at.Slot.Equipped?.Item.Id ?? "";
        ce.ItemEquipping.EquipItem(g, 1, at.Slot.Slot);
        return eq.IsItemEquipped(g) ? $"slayer task: wearing {g.DisplayName}" : "";
    }

    /// <summary>Puts back what a step took out of a slot (for the loadout being worn).</summary>
    static string RestoreSlots(Game game, QueueState state)
    {
        CombatEntity? ce = Combat(game);
        if (ce == null) return "";
        string prefix = (Gear.CurrentId(game) ?? "") + "|";
        var said = new List<string>();
        foreach (string key in state.SlotRestore.Keys.Where(k => k.StartsWith(prefix)).ToList())
        {
            string id = state.SlotRestore[key];
            state.SlotRestore.Remove(key);
            string slotId = key[prefix.Length..];
            EquipmentSlot? slot = ce.Equipment.Config.EquipmentSlots.FirstOrDefault(s => s.Id == slotId);
            if (slot == null) continue;
            if (id.Length == 0)
            {
                if (ce.Equipment.TryGetActiveSlot(slot, out IActiveEquipmentSlot? a) && !a.IsEmpty && !a.IsOccupied)
                {
                    ce.ItemEquipping.UnequipSlot(slot);
                    said.Add($"{slot.DisplayName} back to empty");
                }
                continue;
            }
            Item? own = Catalog.FindItem(game, id);
            if (own == null || ce.Equipment.IsItemEquipped(own) || Queue.BankCount(game, id) <= 0) continue;
            ce.ItemEquipping.EquipItem(own, 1, slot);
            said.Add($"back to {own.DisplayName}");
        }
        return string.Join(", ", said);
    }

    static string RestoreOffhand(Game game, QueueState state)
    {
        CombatEntity? ce = Combat(game);
        string loadout = Gear.CurrentId(game) ?? "";
        if (ce == null || !state.OffhandRestore.TryGetValue(loadout, out string? id)) return "";
        state.OffhandRestore.Remove(loadout);
        EquipmentComponent eq = ce.Equipment;
        if (OffhandSlot(eq) is not EquipmentSlot off || TwoHanded(eq, eq.CurrentWeapon.Equipment)) return "";
        Item? on = CurrentOffhand(eq);
        if (id.Length == 0)
        {
            if (on == null) return "";
            ce.ItemEquipping.UnequipSlot(off);
            return "offhand back in the bank";
        }
        Item? own = Catalog.FindItem(game, id);
        if (own == null || on == own) return "";
        if (Queue.BankCount(game, id) <= 0) return $"{own.DisplayName} is no longer in the bank";
        ce.ItemEquipping.EquipItem(own, 1, off);
        return $"offhand back to {own.DisplayName}";
    }

    static string RestoreWeapon(Game game, QueueState state)
    {
        CombatEntity? ce = Combat(game);
        string loadout = Gear.CurrentId(game) ?? "";
        if (ce == null || !state.WeaponRestore.TryGetValue(loadout, out string? id)) return "";
        state.WeaponRestore.Remove(loadout);
        EquipmentComponent eq = ce.Equipment;
        if (id.Length == 0)
        {
            if (eq.CurrentWeapon == eq.DefaultWeapon) return "";
            Item held = eq.CurrentWeapon.Item;
            foreach (IActiveEquipmentSlot slot in eq.GetSlotsForType(eq.DefaultWeapon.Equipment.Type))
                if (slot.Equipped?.Item == held) { ce.ItemEquipping.UnequipSlot(slot.Slot); break; }
            return "put the weapon back in the bank";
        }
        Item? own = Catalog.FindItem(game, id);
        if (own == null || eq.IsItemEquipped(own)) return "";
        AvailableEquipmentSlot? at = eq.GetAvailableSlotsForItem(own).FirstOrDefault();
        if (at == null || Queue.BankCount(game, id) <= 0) return $"{own.DisplayName} is no longer in the bank";
        ce.ItemEquipping.EquipItem(own, 1, at.Slot.Slot);
        return $"back to {own.DisplayName}";
    }

    // ---- light in dark areas ----

    /// <summary>Per-step light setting: "" = automatic (Options), <see cref="NoLight"/> = none, else the item ids (and
    /// "prayer:" + a prayer id) always put on, comma separated, with automatic light filling any gap left unless the
    /// value starts with "*only:".</summary>
    public const string NoLight = "*off";
    const string OnlyLight = "*only:";

    /// <summary>A step's light setting read: the items (and "prayer:" ids) always put on, and whether nothing else is
    /// added. Empty for automatic and for none.</summary>
    public static (List<string> Ids, bool Only) LightSetting(string value)
    {
        if (value.Length == 0 || value == NoLight) return (new List<string>(), false);
        bool only = value.StartsWith(OnlyLight, StringComparison.Ordinal);
        if (only) value = value[OnlyLight.Length..];
        return (value.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList(), only);
    }

    /// <summary>The setting for these items; "" (automatic) when none are ticked.</summary>
    public static string LightValue(IEnumerable<string> ids, bool only)
    {
        var list = ids.Where(x => x.Length > 0).Distinct().ToList();
        return list.Count == 0 ? "" : (only ? OnlyLight : "") + string.Join(",", list);
    }

    /// <summary>A step's light setting as a share code writes it: ids without their namespace.</summary>
    public static string LightToCode(string value)
    {
        if (value == NoLight) return value;
        var (ids, only) = LightSetting(value);
        return LightValue(ids.Select(id => id.StartsWith("prayer:", StringComparison.Ordinal) ? "prayer:" + Catalog.Local(id["prayer:".Length..]) : Catalog.Local(id)), only);
    }

    /// <summary>A share code's light setting with its ids looked up in the game. <paramref name="unknown"/> names the
    /// sources this game doesn't have (left out), or is null.</summary>
    public static string LightFromCode(Game game, string code, out string? unknown)
    {
        unknown = null;
        if (code == NoLight) return code;
        var (ids, only) = LightSetting(code);
        var items = Catalog.Items(game);
        var prayers = Combat(game)?.Prayer.ActivePrayers.Keys.ToList() ?? new();
        var kept = new List<string>();
        var missing = new List<string>();
        foreach (string id in ids)
        {
            string? found = id.StartsWith("prayer:", StringComparison.Ordinal)
                ? prayers.FirstOrDefault(x => Catalog.Local(x.Id) == id["prayer:".Length..]) is { } pr ? "prayer:" + pr.Id : null
                : items.FirstOrDefault(i => Catalog.Local(i.Id) == id).Id;
            if (found != null) kept.Add(found); else missing.Add(id);
        }
        if (missing.Count > 0) unknown = string.Join(", ", missing);
        return LightValue(kept, only);
    }

    /// <summary>
    /// Light an item's equipment sets add or take away when it goes on in place of <paramref name="replaces"/>: set
    /// bonuses count every tier reached, so the third Dawnsteel piece adds the set's light on top of its own.
    /// </summary>
    static double SetLight(EquipmentComponent eq, Item item, Item? replaces)
    {
        var sets = new HashSet<EquipmentSetBonus>();
        if (eq.TryGetSetBonusesForItem(item, out var mine)) sets.UnionWith(mine);
        if (replaces != null && eq.TryGetSetBonusesForItem(replaces, out var theirs)) sets.UnionWith(theirs);
        double gain = 0;
        foreach (EquipmentSetBonus set in sets)
        {
            var pieces = set.Items.Distinct().ToList();
            int before = pieces.Count(x => eq.IsItemEquipped(x));
            int after = pieces.Count(i => i == item || i != replaces && eq.IsItemEquipped(i));
            double At(int n) => set.Bonuses.Where(b => b.ItemCount <= n).Sum(b => LightOf(b.Modifiers));
            gain += At(after) - At(before);
        }
        return gain;
    }

    // The step's own items as picks, each in its best way to wear it, taking their slots in taken.
    static List<LightPick> Ticked(List<LightPick> picks, List<string> ids, HashSet<object> taken)
    {
        var list = new List<LightPick>();
        foreach (string id in ids)
            if (picks.Where(p => !taken.Contains(p.Key) && (p.Item?.Id == id || p.Prayer != null && "prayer:" + p.Prayer.Id == id))
                    .OrderBy(p => p.Rank).FirstOrDefault() is { } own)
            {
                list.Add(own);
                taken.Add(own.Key);
            }
        return list;
    }

    // A guess at how often you are hit in one fight, to compare a lantern (one used per hit taken) with a jar (one per
    // fight). Only the order of the choices depends on it.
    const double HitsPerFight = 15;

    /// <summary>Light an item gives the player: its equipment, toolbelt or food bonus "FlatLight", 0 for none.</summary>
    public static double LightOf(Item item)
    {
        double sum = 0;
        if (item.Capabilities.TryGet<EquipmentCapability>(out EquipmentCapability? e) && e != null) sum += LightOf(e.Bonuses);
        if (item.Capabilities.TryGet<ToolbeltCapability>(out ToolbeltCapability? t) && t != null) sum += LightOf(t.Bonuses);
        if (item.Capabilities.TryGet<FoodCapability>(out FoodCapability? f) && f?.Bonuses != null) sum += LightOf(f.Bonuses.Modifiers);
        return sum;
    }

    static double LightOf(ModifierValues? m) =>
        m == null ? 0 : m.Component.Where(v => v.Stat.Name == "FlatLight" && v.Condition == null).Sum(v => v.Value);

    /// <summary>
    /// The light a step's area asks for: its darkness, raised by any darkness modifiers you have (the game takes 5%
    /// off your accuracy and evasion for each point you are short, up to 20 points). 0 in a lit area.
    /// </summary>
    public static int LightNeeded(Game game, ActionRef r)
    {
        CombatEntity? ce = Combat(game);
        BaseCombatArea? area = ce?.Areas.ActiveAreas.Keys.FirstOrDefault(a => a.Id == r.Area);
        if (ce == null || area == null || area.Darkness <= 0) return 0;
        var st = ce.Player.Stats;
        return Math.Max(0, (int)(area.Darkness * (1 + st.PercentDarkness.Total.Value) + st.FlatDarkness.Total.Value));
    }

    /// <summary>The light you have now (gear, toolbelt, food, prayers).</summary>
    public static int LightNow(Game game) => Combat(game) is { } ce ? (int)ce.Player.Stats.FlatLight.Total.Value : 0;

    /// <summary>
    /// One way to add light. <see cref="Rank"/> orders them: 0 light that is never used up in a free slot (Miner's
    /// Helmet, a Glowstone Ring with no ring on), 1 light that is used up in a free slot (Fireflies in a Jar, a lantern
    /// with no offhand on), 2 glowing food, 3 the Radiance prayer (costs prayer points), 4 lasting gear in place of
    /// what a slot holds, 5 used-up gear in place of what a slot holds (a lantern over your shield). Within a rank the
    /// cheapest per fight goes first. <see cref="Key"/> is what it takes up (a slot, the food, a prayer slot).
    /// </summary>
    sealed record LightPick(string Name, double Gain, int Rank, double CostPerFight, object Key, Item? Item = null,
        GamesByMalcs.Melvor2.Components.Prayers.Prayer? Prayer = null, EquipmentSlot? Slot = null, ToolbeltSlot? Belt = null,
        Item? Replaces = null, double UsesPerFight = 0);

    // How many of an item one fight uses: per fight started (with its chance), per hit taken, or none.
    static double UsesPerFight(IReadOnlyCollection<GamesByMalcs.Melvor2.Triggers.Trigger>? on)
    {
        if (on == null || on.Count == 0) return 0;
        return on.Sum(t => (t.Chance ?? 1) * t.GetType().Name switch
        {
            "FightStartedTrigger" => 1,
            "DefendedTrigger" => HitsPerFight,
            _ => 1,
        });
    }

    static double SellValue(Item i) => i.SellsFor is { } p ? Math.Max(1, p.Quantity) : 1;

    /// <summary>Everything you own that would add light for this fight, best first (see <see cref="LightPick"/>).
    /// Weapons are left to the weapon choice.</summary>
    static List<LightPick> LightPicks(Game game, CombatEntity ce)
    {
        var picks = new List<LightPick>();
        ActionComponent? any = Catalog.AnyAction(game);
        if (any == null) return picks;
        EquipmentComponent eq = ce.Equipment;
        var bank = any.Inventory.Stacks.Where(st => st.Quantity > 0).Select(st => st.Item).Distinct().ToList();

        // Toolbelt: only slots that are unlocked and empty, so nothing the step or a set put there comes off.
        var free = Belts.Slots(game, ce.Id).Where(s => s.Unlocked && s.Item == null).ToList();
        foreach (Item i in bank)
            if (i.Capabilities.TryGet<ToolbeltCapability>(out ToolbeltCapability? t) && t != null && t.Requirements.AreMet
                && LightOf(t.Bonuses) is > 0 and var v)
                foreach (var slot in free.Where(s => s.Slot.FitsType == t.FitsInSlot))
                {
                    double uses = UsesPerFight(t.ConsumesOn);
                    picks.Add(new LightPick(i.DisplayName.ToString(), v, uses > 0 ? 1 : 0, uses * SellValue(i), slot.Slot, i, Belt: slot.Slot, UsesPerFight: uses));
                }

        // Food: the light it gives over the food selected now (selected food's light is already counted). Food is eaten
        // for healing either way, so it costs only what it's worth over plain food: counted as its value per fight.
        double eating = ce.Food.SelectedFood?.Item is Item cur ? LightOf(cur) : 0;
        foreach (Item i in bank)
            if (i.Capabilities.TryGet<FoodCapability>(out FoodCapability? f) && f?.Bonuses != null && f.Bonuses.Component == ce.Food
                && !ce.Food.IsItemHidden(i) && LightOf(f.Bonuses.Modifiers) - eating is > 0 and var v)
                picks.Add(new LightPick(i.DisplayName.ToString(), v, 2, SellValue(i), "food", i, UsesPerFight: 1));

        // The Radiance prayer (and any other prayer that gives light), in a free prayer slot, while you have points.
        foreach (var (prayer, active) in ce.Prayer.ActivePrayers)
        {
            double v = LightOf(prayer.Bonuses);
            if (v <= 0 || ce.Prayer.IsPrayerSelected(prayer) || !active.UnlockRequirements.AreMet) continue;
            if (prayer.Cost is { } cost && ce.Prayer.Wallet.GetQuantity(cost.Currency) <= 0) continue;
            picks.Add(new LightPick(prayer.DisplayName.ToString(), v, 3, prayer.Cost?.Quantity ?? 0, "prayer", Prayer: prayer));
        }

        // Gear that isn't a weapon.
        bool twoHanded = TwoHanded(eq, eq.CurrentWeapon.Equipment);
        EquipmentSlot? off = OffhandSlot(eq);
        foreach (Item i in bank)
        {
            if (!i.Capabilities.TryGet<EquipmentCapability>(out EquipmentCapability? e) || e == null || !e.Requirements.AreMet) continue;
            if (i.Capabilities.TryGet<WeaponCapability>(out WeaponCapability? w) && w != null) continue;
            double v = LightOf(e.Bonuses);
            // A piece with no light of its own can still finish a set that gives light.
            if (v <= 0 && !(eq.TryGetSetBonusesForItem(i, out var sets) && sets.Any(x => x.Bonuses.Any(b => LightOf(b.Modifiers) > 0)))) continue;
            double uses = UsesPerFight(e.ConsumesOn);
            foreach (AvailableEquipmentSlot at in eq.GetAvailableSlotsForItem(i))
            {
                EquipmentSlot slot = at.Slot.Slot;
                if (slot == off && twoHanded) continue;
                Item? was = at.Slot.IsEmpty || at.Slot.IsOccupied ? null : at.Slot.Equipped?.Item;
                double gain = v - (was != null ? LightOf(was) : 0) + SetLight(eq, i, was);
                if (gain <= 0) continue;
                int rank = (was == null ? 0 : 4) + (uses > 0 ? 1 : 0);
                picks.Add(new LightPick(i.DisplayName.ToString(), gain, rank, uses * SellValue(i), slot, i, Slot: slot, Replaces: was, UsesPerFight: uses));
            }
        }
        return picks;
    }

    /// <summary>
    /// The fewest, cheapest picks that reach <paramref name="short"/> more light: rank by rank, the cheapest one that
    /// covers what's left (the smallest if several cost the same), else the brightest; then anything the rest makes
    /// unneeded is dropped again (no lantern when the ring and helmet already reach it).
    /// </summary>
    static List<LightPick> Choose(List<LightPick> picks, double @short, HashSet<object> taken)
    {
        var chosen = new List<LightPick>();
        double left = @short;
        foreach (var rank in picks.GroupBy(p => p.Rank).OrderBy(g => g.Key))
        {
            while (left > 0)
            {
                var open = rank.Where(p => !taken.Contains(p.Key) && !chosen.Any(c => c.Item != null && c.Item == p.Item)).ToList();
                if (open.Count == 0) break;
                LightPick pick = open.Where(p => p.Gain >= left).OrderBy(p => p.CostPerFight).ThenBy(p => p.Gain).FirstOrDefault()
                    ?? open.OrderByDescending(p => p.Gain).ThenBy(p => p.CostPerFight).First();
                chosen.Add(pick);
                taken.Add(pick.Key);
                left -= pick.Gain;
            }
            if (left <= 0) break;
        }
        // Drop what turned out not to be needed, the dearest first.
        foreach (var p in chosen.OrderByDescending(p => p.Rank).ThenByDescending(p => p.CostPerFight).ToList())
            if (chosen.Sum(c => c.Gain) - p.Gain >= @short) chosen.Remove(p);
        return chosen;
    }

    /// <summary>The light a step's area needs and what the step would put on for it (for the step form).</summary>
    public static string LightText(Game game, ActionRef r, string setting = "")
    {
        int need = LightNeeded(game, r);
        CombatEntity? ce = Combat(game);
        if (need <= 0 || ce == null) return "";
        int now = LightNow(game);
        if (now >= need) return $"Dark area: needs {need} light, you have {now}.";
        if (setting == NoLight) return $"Dark area: needs {need} light, you have {now}, and this step adds none: accuracy and evasion {Math.Min(20, need - now) * 5}% lower.";
        var picks = LightPicks(game, ce);
        var (ids, only) = LightSetting(setting);
        var taken = new HashSet<object>();
        var plan = Ticked(picks, ids, taken);
        if (!only) plan.AddRange(Choose(picks, need - now - plan.Sum(p => p.Gain), taken));
        double reach = now + plan.Sum(p => p.Gain);
        string what = plan.Count > 0 ? " with " + string.Join(", ", plan.Select(p => p.Name)) : "";
        return reach >= need
            ? $"Dark area: needs {need} light, you have {now}; the step reaches it{what}."
            : $"Dark area: needs {need} light, and what you own reaches only {reach:0}{what}: accuracy and evasion {Math.Min(20, need - (int)reach) * 5}% lower. Lanterns, glowing food, light toolbelt items, Dawnsteel gear and the Radiance prayer give light.";
    }

    /// <summary>The light items you own, for the step form's choice: (name with its light, item id).</summary>
    public static List<(string Name, string Id)> LightChoices(Game game)
    {
        var list = new List<(string, string)>();
        if (Combat(game) is not { } ce || Catalog.AnyAction(game) is not { } any) return list;
        foreach (Item i in any.Inventory.Stacks.Where(s => s.Quantity > 0).Select(s => s.Item).Distinct())
            if (LightOf(i) is > 0 and var v && !(i.Capabilities.TryGet<WeaponCapability>(out WeaponCapability? w) && w != null))
                list.Add(($"{i.DisplayName} (+{v:0})", i.Id));
        foreach (var (prayer, _) in ce.Prayer.ActivePrayers)
            if (LightOf(prayer.Bonuses) is > 0 and var v) list.Add(($"{prayer.DisplayName} prayer (+{v:0})", "prayer:" + prayer.Id));
        return list.OrderBy(x => x.Item1).ToList();
    }

    /// <summary>
    /// Before a fight in a dark area, and again during it when light runs low: puts on light you own until the area's
    /// darkness is matched (see <see cref="Choose"/>), starting with the step's own pick if it has one. Gear it changes
    /// goes back like the slayer gauntlet's gloves; a light prayer it turned on goes off again in a lit area or at the
    /// end. In a lit area, an offhand it swapped for a lantern goes back. <paramref name="warning"/> is set when you
    /// can't reach the light needed, or when what it used runs out soon. Returns what changed, for History.
    /// </summary>
    public static string BringLight(Game game, QueueState state, Step s, out string? warning)
    {
        warning = null;
        CombatEntity? ce = Combat(game);
        if (ce == null || !state.Light || s.Light == NoLight) return "";
        int need = LightNeeded(game, s.Effective);
        if (need <= 0) return LightOff(game, state);
        double have = LightNow(game);
        if (have >= need && LightSetting(s.Light).Ids.Count == 0) return "";   // ticked items go on even then

        var picks = LightPicks(game, ce);
        var taken = new HashSet<object>();
        var (ids, only) = LightSetting(s.Light);
        var plan = Ticked(picks, ids, taken);
        if (!only) plan.AddRange(Choose(picks, need - have - plan.Sum(p => p.Gain), taken));

        var said = new List<string>();
        var low = new List<string>();
        string loadout = Gear.CurrentId(game) ?? "";
        foreach (LightPick p in plan)
        {
            if (p.Prayer != null)
            {
                if (!ce.Prayer.TogglePrayer(p.Prayer) || !ce.Prayer.IsPrayerSelected(p.Prayer)) continue;
                state.LightPrayers.Add(p.Prayer.Id);
                said.Add($"{p.Name} prayer");
                have += p.Gain;
                continue;
            }
            Item item = p.Item!;
            long count = Queue.BankCount(game, item.Id);
            if (count <= 0) continue;
            if (p.Belt != null)
            {
                int qty = Belts.Stacks(item) ? (int)Math.Min(int.MaxValue, count) : 1;
                ce.ToolbeltEquipping.EquipItem(item, qty, p.Belt);
                if (!ce.Toolbelt.IsItemEquipped(item)) continue;
                said.Add($"{p.Name} in the toolbelt");
            }
            else if (p.Key is "food")
            {
                ce.Food.SelectFood(item);
                if (ce.Food.SelectedFood?.Item != item) continue;
                said.Add($"eating {p.Name}");
            }
            else if (p.Slot != null)
            {
                if (p.Slot == OffhandSlot(ce.Equipment))
                {
                    if (!state.OffhandRestore.ContainsKey(loadout)) state.OffhandRestore[loadout] = CurrentOffhand(ce.Equipment)?.Id ?? "";
                }
                else
                {
                    string slotKey = $"{loadout}|{p.Slot.Id}";
                    if (!state.SlotRestore.ContainsKey(slotKey)) state.SlotRestore[slotKey] = p.Replaces?.Id ?? "";
                }
                bool stack = item.Capabilities.TryGet<EquipmentCapability>(out EquipmentCapability? e) && e != null && e.CanEquipQuantity;
                ce.ItemEquipping.EquipItem(item, stack ? (int)Math.Min(int.MaxValue, count) : 1, p.Slot);
                if (!ce.Equipment.IsItemEquipped(item)) continue;
                said.Add(p.Replaces != null ? $"{p.Name} in place of {p.Replaces.DisplayName}" : $"wearing {p.Name}");
            }
            have += p.Gain;
            // Running out soon: fewer than about 30 fights' worth.
            if (p.UsesPerFight > 0 && count / p.UsesPerFight < 30)
                low.Add($"{p.Name} ({count:N0} left, about {count / p.UsesPerFight:0} fights)");
        }
        int now = Math.Max(LightNow(game), (int)have);
        string lit = said.Count > 0 ? $"for light: {string.Join(", ", said)} ({now} of {need})" : "";
        var warn = new List<string>();
        if (now < need)
        {
            int pct = Math.Min(20, need - now) * 5;
            warn.Add($"needs {need} light and has {now}: accuracy and evasion {pct}% lower" + (pct >= 100 ? ", so it can't hit at all" : "")
                + ". Get a lantern, glowing food or a light toolbelt item");
        }
        if (low.Count > 0) warn.Add($"light running low: {string.Join(", ", low)}");
        if (warn.Count > 0) warning = string.Join("; ", warn) + ".";
        return lit;
    }

    /// <summary>In a lit area or at the end: light prayers Course turned on go off, and an offhand it swapped for a
    /// lantern goes back.</summary>
    static string LightOff(Game game, QueueState state)
    {
        var said = new List<string>();
        if (Combat(game) is { } ce && state.LightPrayers.Count > 0)
        {
            foreach (var (prayer, _) in ce.Prayer.ActivePrayers)
                if (state.LightPrayers.Contains(prayer.Id) && ce.Prayer.IsPrayerSelected(prayer))
                {
                    ce.Prayer.TogglePrayer(prayer);
                    said.Add($"{prayer.DisplayName} prayer off");
                }
            state.LightPrayers.Clear();
        }
        if (Combat(game) is { } c2 && CurrentOffhand(c2.Equipment) is Item on && LightOf(on) > 0 && state.OffhandRestore.ContainsKey(Gear.CurrentId(game) ?? ""))
            said.Add(RestoreOffhand(game, state));
        return string.Join(", ", said.Where(x => x.Length > 0));
    }
}
