using System.Runtime.CompilerServices;
using Astrolabe.UI;
using GamesByMalcs.Melvor2.Data.Items;
using Xunit;

namespace Astrolabe.Course.Tests
{
    /// <summary>
    /// Tests how a hunt is rated for a plan: with the setup its step will use (<see cref="Hunting.Used"/>), from the
    /// way it is set up now (<see cref="Hunting.Current"/>), and with what a catch uses up
    /// (<see cref="RecipeRate.HuntUses"/>). The traps are the game's items, made empty, as only which one counts.
    /// </summary>
    public sealed class HuntSetupTests
    {
        static Item NewItem() => (Item)RuntimeHelpers.GetUninitializedObject(typeof(Item));

        [Fact]
        public void Trapless_is_a_setup_that_keeps_everything()
        {
            Hunting.Setup? now = Hunting.Current(trapless: true, trap: NewItem(), chance: 0.65, preserve: 0.1);

            // The game keeps the trap chosen before trapless; trapless is what the hunt uses.
            Assert.NotNull(now);
            Assert.True(now!.Trapless);
            Assert.Null(now.Trap);
            Assert.Equal(1, now.Preserve);
        }

        [Fact]
        public void A_selected_trap_is_the_setup_with_its_preservation()
        {
            Item snare = NewItem();

            Hunting.Setup? now = Hunting.Current(trapless: false, trap: snare, chance: 0.42, preserve: 0.2);

            Assert.Same(snare, now!.Trap);
            Assert.Equal(0.2, now.Preserve);
        }

        [Fact]
        public void No_trap_and_no_trapless_is_no_setup()
        {
            Assert.Null(Hunting.Current(trapless: false, trap: null, chance: 0.5, preserve: 0));
        }

        [Fact]
        public void A_step_that_picks_the_trap_is_rated_with_the_best_one()
        {
            var trapless = new Hunting.Setup(null, true, 0.65, 1);
            var best = new Hunting.Setup(NewItem(), false, 0.8, 0);

            Assert.Same(best, Hunting.Used(pickTraps: true, best: () => best, current: trapless));
        }

        [Fact]
        public void A_step_that_leaves_the_trap_is_rated_with_the_setup_now()
        {
            var trapless = new Hunting.Setup(null, true, 0.65, 1);

            Assert.Same(trapless, Hunting.Used(pickTraps: false, best: () => throw new System.Exception("not asked"), current: trapless));
        }

        [Fact]
        public void A_trapless_hunt_uses_no_trap()
        {
            var uses = RecipeRate.HuntUses(trap: null, bait: null, tries: 1.5, preserve: 0);

            Assert.Empty(uses);
        }
    }
}
