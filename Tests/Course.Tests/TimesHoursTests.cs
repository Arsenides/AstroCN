using System.Collections.Generic;
using Xunit;

namespace Astrolabe.Course.Tests
{
    /// <summary>
    /// Tests the time a Times step is given before it has a pace of its own (<see cref="Queue.TimesHours"/>): a rate's
    /// seconds are for one action (a hit, an attempt), and a Times goal counts what the game counts as done (a felled
    /// tree, a broken rock, a thieving target got through its last stage), so the time is per done, not per action.
    /// </summary>
    public sealed class TimesHoursTests
    {
        static PlanData.Rate Rate(double sec, double done = 1) =>
            new PlanData.Rate("Thieving:Man", "Thieving", "Man", 1, sec, 10, new List<(string, double)>(), new List<(string, double)>())
            { Done = done };

        [Fact]
        public void Each_action_done_takes_its_seconds()
        {
            Assert.Equal(300 * 3 / 3600.0, Queue.TimesHours(Rate(sec: 3), left: 300)!.Value, 9);
        }

        [Fact]
        public void Targets_finished_on_six_attempts_in_ten_take_longer_by_that_share()
        {
            Assert.Equal(300 * 3 / 0.6 / 3600, Queue.TimesHours(Rate(sec: 3, done: 0.6), left: 300)!.Value, 9);
        }

        [Fact]
        public void A_rate_from_plan_json_counts_each_action_as_done()
        {
            var plan = new PlanData.Rate("Mining:Copper", "Mining", "Copper", 1, 3, 7, new List<(string, double)>(), new List<(string, double)>());

            Assert.Equal(1, plan.Done);
        }

        [Fact]
        public void No_rate_or_no_seconds_gives_no_time()
        {
            Assert.Null(Queue.TimesHours(null, left: 300));
            Assert.Null(Queue.TimesHours(Rate(sec: 0), left: 300));
            Assert.Null(Queue.TimesHours(Rate(sec: 3, done: 0), left: 300));
        }
    }
}
