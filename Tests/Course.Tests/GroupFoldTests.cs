using System.Collections.Generic;
using Xunit;

namespace Astrolabe.Course.Tests
{
    /// <summary>
    /// Tests folded step groups (<see cref="GroupFold"/>): groups start folded, a click folds or opens one, and the
    /// running step's group opens when the queue reaches it.
    /// </summary>
    public sealed class GroupFoldTests
    {
        static Step StepOf(string label, string group = "", string groupName = "") =>
            new()
            {
                Action = new ActionRef { Entity = "melvor2:Woodcutting", Target = "melvor2:" + label, Label = label },
                Goal = Goal.Minutes,
                Amount = 10,
                Group = group,
                GroupName = groupName,
            };

        [Fact]
        public void Groups_start_folded_by_default()
        {
            var folds = new GroupFold();
            var grouped = Queue.AsGroup(new[] { StepOf("A"), StepOf("B") }, "Plan");
            string g = grouped[0].Group;

            Assert.True(folds.IsFolded(g));
            Assert.False(folds.IsOpen(g));
            Assert.False(folds.IsFolded(""));
            Assert.False(folds.IsOpen(""));
        }

        [Fact]
        public void Toggle_switches_between_folded_and_open()
        {
            var folds = new GroupFold();

            Assert.True(folds.IsFolded("g1"));
            Assert.True(folds.Toggle("g1"));
            Assert.True(folds.IsOpen("g1"));
            Assert.False(folds.Toggle("g1"));
            Assert.True(folds.IsFolded("g1"));
            Assert.False(folds.Toggle(""));
        }

        [Fact]
        public void Prune_and_Clear_reset_removed_or_reloaded_groups_to_folded()
        {
            var folds = new GroupFold();
            folds.Open("g1");
            folds.Open("g2");

            folds.Prune(new List<Step> { StepOf("G1", "g1", "Group 1") });

            Assert.True(folds.IsOpen("g1"));
            Assert.True(folds.IsFolded("g2"));

            folds.Clear();

            Assert.True(folds.IsFolded("g1"));
        }

        [Fact]
        public void The_running_steps_group_opens_when_the_queue_reaches_it()
        {
            var folds = new GroupFold();

            folds.FollowRunning("g1");

            Assert.True(folds.IsOpen("g1"));
            Assert.True(folds.IsFolded("g2"));
        }

        [Fact]
        public void Folding_the_running_group_by_hand_sticks_while_it_runs()
        {
            var folds = new GroupFold();
            folds.FollowRunning("g1");
            folds.Fold("g1");

            folds.FollowRunning("g1");   // the next refresh, same step still running

            Assert.True(folds.IsFolded("g1"));
        }

        [Fact]
        public void Moving_to_the_next_group_opens_it_and_leaves_the_last_as_it_was()
        {
            var folds = new GroupFold();
            folds.FollowRunning("g1");

            folds.FollowRunning("g2");

            Assert.True(folds.IsOpen("g1"));
            Assert.True(folds.IsOpen("g2"));
        }

        [Fact]
        public void Leaving_a_group_and_coming_back_opens_it_again()
        {
            var folds = new GroupFold();
            folds.FollowRunning("g1");
            folds.Fold("g1");

            folds.FollowRunning("");    // a step outside any group, or the queue stopped
            folds.FollowRunning("g1");

            Assert.True(folds.IsOpen("g1"));
        }

        [Fact]
        public void Clear_forgets_the_running_group_so_a_reload_opens_it_again()
        {
            var folds = new GroupFold();
            folds.FollowRunning("g1");

            folds.Clear();
            folds.FollowRunning("g1");

            Assert.True(folds.IsOpen("g1"));
        }
    }
}
