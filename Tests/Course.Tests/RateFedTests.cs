using System.Collections.Generic;
using Xunit;

namespace Astrolabe.Course.Tests
{
    /// <summary>Tests when the bank has enough to start an action (<see cref="PlanData.Rate.Fed"/>).</summary>
    public sealed class RateFedTests
    {
        static PlanData.Rate Rate(int start, int batch = 1) =>
            new("Smithing:Pickaxe", "Smithing", "Pickaxe", 1, 10, 100, new(), new List<(string Item, double PerHour)> { ("Bar", 900) })
            { Uses = new() { new PlanData.Use("Bar", start, start) }, Batch = batch };

        [Theory]
        [InlineData(0, false)]
        [InlineData(4, false)]   // some, but not a whole recipe's
        [InlineData(5, true)]
        public void It_takes_a_whole_recipe(int have, bool fed) => Assert.Equal(fed, Rate(5).Fed(_ => have));

        [Theory]
        [InlineData(1, false)]
        [InlineData(2, true)]
        public void One_bottle_is_enough_for_a_batch(int have, bool fed) => Assert.Equal(fed, Rate(20, batch: 10).Fed(_ => have));

        [Fact]
        public void One_is_enough_where_the_amount_is_not_known()
        {
            PlanData.Rate rate = Rate(5) with { Uses = new() };
            Assert.True(rate.Fed(_ => 1));
            Assert.False(rate.Fed(_ => 0));
        }
    }
}
