using System;
using System.Collections.Generic;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Entities.Agility;
using GamesByMalcs.Melvor2.Entities.Hunting;
using GamesByMalcs.Melvor2.Entities.Mining;
using GamesByMalcs.Melvor2.Entities.Thieving;
using GamesByMalcs.Melvor2.Entities.Woodcutting;
using Xunit;

namespace Astrolabe.Course.Tests
{
    /// <summary>
    /// Tests which of the game's "action performed" reports a Times goal counts (<see cref="Queue.CountsAsDone"/>):
    /// only a success is a time done, and hunting, thieving and agility count on their own events (a catch, a finished
    /// target, a finished course). The reports are the game's own event args; the sender is a live game object, so its
    /// type stands in.
    /// </summary>
    public sealed class CountsAsDoneTests
    {
        static ThievingActionPerformedEventArgs Steal(bool success) =>
            new(null!, success, Array.Empty<GamesByMalcs.Melvor2.Data.Items.ItemQuantity>(),
                Array.Empty<GamesByMalcs.Melvor2.Data.Currencies.CurrencyQuantity>(),
                new Dictionary<GamesByMalcs.Melvor2.Components.Experience.ExperienceComponent, double>(), 0, TimeSpan.FromSeconds(3));

        [Fact]
        public void A_steal_does_not_count_since_a_target_counts_when_its_last_stage_is_done()
        {
            // A heist has stages: one steal moves it a stage on, and it counts only once it gets through the end.
            Assert.False(Queue.CountsAsDone(typeof(ThievingActionComponent), Steal(success: true)));
        }

        [Fact]
        public void A_failed_steal_does_not_count()
        {
            Assert.False(Queue.CountsAsDone(typeof(ThievingActionComponent), Steal(success: false)));
        }

        [Fact]
        public void An_obstacle_cleared_or_not_is_a_sub_step_of_the_course_and_does_not_count()
        {
            // The game reports each obstacle as a sub-action.
            Assert.False(Queue.CountsAsDone(typeof(AgilityActionComponent), new AgilityObstacleAttemptedEventArgs(null!, true)));
            Assert.False(Queue.CountsAsDone(typeof(AgilityActionComponent), new AgilityObstacleAttemptedEventArgs(null!, false)));
        }

        [Fact]
        public void A_hunting_attempt_does_not_count_since_catches_are_counted_when_the_animal_is_trapped()
        {
            Assert.False(Queue.CountsAsDone(typeof(HuntingActionComponent), new ActionPerformedEventArgs(false)));
        }

        [Fact]
        public void A_broken_rock_counts_and_a_hit_that_breaks_nothing_does_not()
        {
            Assert.True(Queue.CountsAsDone(typeof(MiningActionComponent), new RockMinedEventArgs(null!, true, false, false)));
            Assert.False(Queue.CountsAsDone(typeof(MiningActionComponent), new RockMinedEventArgs(null!, false, false, false)));
        }

        [Fact]
        public void Trees_and_artisan_recipes_count_on_their_own_events_instead()
        {
            Assert.False(Queue.CountsAsDone(typeof(WoodcuttingActionComponent), new ActionPerformedEventArgs(false)));
            Assert.False(Queue.CountsAsDone(typeof(ArtisanActionComponent), new ActionPerformedEventArgs(false)));
        }

        [Fact]
        public void Any_other_skills_finished_action_counts()
        {
            Assert.True(Queue.CountsAsDone(typeof(ActionComponent), new ActionPerformedEventArgs(false)));
        }

        [Fact]
        public void A_sub_action_does_not_count()
        {
            Assert.False(Queue.CountsAsDone(typeof(ThievingActionComponent), new ActionPerformedEventArgs(true)));
        }
    }
}
