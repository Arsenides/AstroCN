using GamesByMalcs.Melvor2.Entities.Mining.Goals;
using GamesByMalcs.Melvor2.Entities.Thieving.Goals;
using GamesByMalcs.Melvor2.Entities.Woodcutting.Goals;
using Xunit;

namespace Astrolabe.Course.Tests
{
    /// <summary>
    /// Tests which mastery tasks count what a live rate calls done (<see cref="Mastery.CountsDone"/>), so their time is
    /// per done rather than per action: the game's goals for cutting a tree, mining a rock and pickpocketing count a
    /// felled tree, a broken rock and a target got through its last stage, not each hit or attempt.
    /// </summary>
    public sealed class MasteryPerDoneTests
    {
        [Fact]
        public void Cutting_mining_and_pickpocketing_tasks_count_felled_trees_broken_rocks_and_finished_targets()
        {
            Assert.True(Mastery.CountsDone(typeof(CutTreeGoal)));
            Assert.True(Mastery.CountsDone(typeof(MineRockGoal)));
            Assert.True(Mastery.CountsDone(typeof(PickpocketTargetGoal)));
            Assert.True(Mastery.CountsDone(typeof(PickpocketTargetTypeGoal)));
        }

        [Fact]
        public void A_task_that_counts_something_else_on_a_tree_does_not()
        {
            // Instant cuts and double damage are counted per hit that does them.
            Assert.False(Mastery.CountsDone(typeof(InstantCutGoal)));
            Assert.False(Mastery.CountsDone(typeof(DealDoubleDamageGoal)));
        }
    }
}
