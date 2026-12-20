using System.Collections.Generic;
using Xunit;

namespace Astrolabe.Course.Tests
{
    /// <summary>
    /// Tests how many of an ingredient a plan asks for (<see cref="PlanData.Rate.Needs"/>): every action needs a whole
    /// recipe in the bank to start, so averaged rates (preservation folded in) must not plan too few for small amounts.
    /// Also that plan.json's rates give the per-action amounts that this needs (<see cref="PlanData.Parse"/>).
    /// </summary>
    public sealed class RecipeAmountTests
    {
        // A cowl from 5 leather, 900 an hour (4 s each). Preservation keeps 1 in 5 on average, so each uses 4.
        static PlanData.Rate Cowl(double keep = 0.2, double doubling = 0) =>
            new("Crafting:HardLeatherCowl", "Crafting", "Hard Leather Cowl", 1, 4, 4500,
                new List<(string, double)> { ("HardLeatherCowl", 900 * (1 + doubling)) },
                new List<(string, double)> { ("Leather", 900 * 5 * (1 - keep)) })
            { Uses = new() { new PlanData.Use("Leather", 5, 5 * (1 - keep)) } };

        [Fact]
        public void One_item_needs_a_whole_recipe_whatever_the_preservation()
        {
            PlanData.Rate cowl = Cowl();

            Assert.Equal(5, cowl.Needs("Leather", 1, cowl.Out[0].PerHour), 6);
        }

        [Fact]
        public void More_items_need_one_whole_recipe_then_the_average_for_the_rest()
        {
            PlanData.Rate cowl = Cowl();

            Assert.Equal(5 + 9 * 4, cowl.Needs("Leather", 10, cowl.Out[0].PerHour), 6);
        }

        [Fact]
        public void Doubling_counts_whole_actions_not_a_share_of_one()
        {
            PlanData.Rate cowl = Cowl(doubling: 0.25);

            Assert.Equal(5, cowl.Needs("Leather", 1, cowl.Out[0].PerHour), 6);
            Assert.Equal(5 + 4, cowl.Needs("Leather", 2, cowl.Out[0].PerHour), 6);
        }

        [Fact]
        public void Without_per_action_amounts_the_average_is_planned()
        {
            PlanData.Rate cowl = Cowl() with { Uses = new() };

            Assert.Equal(4, cowl.Needs("Leather", 1, cowl.Out[0].PerHour), 6);
        }

        [Fact]
        public void Nothing_to_make_needs_nothing()
        {
            PlanData.Rate cowl = Cowl();

            Assert.Equal(0, cowl.Needs("Leather", 0, cowl.Out[0].PerHour), 6);
        }

        static string Json(string rate, string extra = "") =>
            "{\"gameVersion\":\"0.11.9\"" + extra + ",\"items\":{\"Leather\":\"Leather\"},\"rates\":[" + rate + "]}";

        static PlanData Parse(string json)
        {
            var errors = new List<string>();
            PlanData? data = PlanData.Parse(json, errors.Add);
            Assert.Empty(errors);
            return Assert.IsType<PlanData>(data);
        }

        [Fact]
        public void A_base_rate_gives_each_actions_whole_recipe()
        {
            // plan.json rounds per-hour numbers: 5 steel bars at 14 s is 1285.71 an hour.
            PlanData data = Parse(Json("{\"id\":\"Smithing:SteelPlatebody\",\"skill\":\"Smithing\",\"name\":\"Steel Platebody\",\"level\":1,\"sec\":14,\"xp\":1,\"out\":[[\"SteelPlatebody\",257.14]],\"in\":[[\"SteelBar\",1285.71]]}"));

            PlanData.Use bars = Assert.Single(data.Rates[0].Uses);
            Assert.Equal("SteelBar", bars.Item);
            Assert.Equal(5, bars.Start);
            Assert.Equal(5, bars.PerAction, 6);
        }

        [Fact]
        public void Personal_rates_from_Tools_give_no_per_action_amounts()
        {
            // Your own rates may have preservation folded in, so a rate's amount per action is not its recipe.
            PlanData data = Parse(Json("{\"id\":\"Crafting:HardLeatherCowl\",\"skill\":\"Crafting\",\"name\":\"Hard Leather Cowl\",\"level\":1,\"sec\":4,\"xp\":1,\"out\":[[\"HardLeatherCowl\",900]],\"in\":[[\"Leather\",3600]]}", ",\"personal\":true"));

            Assert.Empty(data.Rates[0].Uses);
        }

        // plan.json's Woodcutting Potion I: a batch every 30 s bottles 10, each from a herb, for 150 potions a batch.
        static PlanData.Rate Potion() =>
            Parse(Json("{\"id\":\"Herblore:WoodcuttingPotionP1A\",\"skill\":\"Herblore\",\"name\":\"Woodcutting Potion I\",\"level\":1,\"sec\":30,\"xp\":1,\"out\":[[\"WoodcuttingPotionP1A\",18000]],\"in\":[[\"PenrilHerb\",1200]]}")).Rates[0];

        [Fact]
        public void A_herblore_rate_gives_a_whole_batchs_recipe()
        {
            PlanData.Use herbs = Assert.Single(Potion().Uses);
            Assert.Equal(10, herbs.Start);
        }

        [Fact]
        public void Herblore_plans_whole_batches()
        {
            // Once the batch has brewed, all of its bottles are worth filling.
            PlanData.Rate potion = Potion();

            Assert.Equal(10, potion.Needs("PenrilHerb", 1, potion.Out[0].PerHour), 6);
            Assert.Equal(10, potion.Needs("PenrilHerb", 150, potion.Out[0].PerHour), 6);
            Assert.Equal(20, potion.Needs("PenrilHerb", 151, potion.Out[0].PerHour), 6);
        }

        // A live Herblore rate: a batch of 10 bottles in 50 s, 8 potions a bottle (plan.json's Astrology Potion I), and
        // a 13.75% doubling chance, which the per-hour output has in it (91 a batch on average).
        static PlanData.Rate LivePotion() =>
            new PlanData.Rate("Herblore:AstrologyPotionP1A", "Herblore", "Astrology Potion I", 15, 50, 5040,
                new List<(string, double)> { ("AstrologyPotionP1A", 5760 * 1.1375) }, new List<(string, double)> { ("Stardust", 720) })
            { Batch = 10, Doubling = 1.1375 };

        [Fact]
        public void A_herblore_step_makes_whole_batches_of_potions()
        {
            // Stopping after the first bottle throws away the brewing of the other nine.
            PlanData.Rate potion = LivePotion();

            Assert.Equal(80, potion.Whole("AstrologyPotionP1A", 1), 6);
            Assert.Equal(80, potion.Whole("AstrologyPotionP1A", 80), 6);
            Assert.Equal(160, potion.Whole("AstrologyPotionP1A", 81), 6);
        }

        [Fact]
        public void A_batch_is_what_its_bottles_make_without_doubling()
        {
            // On average a batch makes 91, but one with no doubles makes 80: a step to 80 more always ends in its
            // first batch, where one to 91 would often start a second and stop after a bottle.
            Assert.Equal(80, LivePotion().PerBatch("AstrologyPotionP1A"), 6);
        }

        [Fact]
        public void An_action_that_is_no_batch_makes_what_is_wanted()
        {
            PlanData.Rate single = LivePotion() with { Batch = 1 };

            Assert.Equal(3, single.Whole("AstrologyPotionP1A", 3), 6);
        }

        [Fact]
        public void Live_herblore_uses_are_a_whole_batch_of_bottles()
        {
            // The game's recipe stats are per bottle: 1 herb to fill one, 0.8 on average with preservation.
            PlanData.Use herbs = Assert.Single(LiveRates.Uses(new[] { ("PenrilHerb", 1L, 0.8) }, bottles: 10));

            Assert.Equal(10, herbs.Start);
            Assert.Equal(8, herbs.PerAction, 6);
        }

        [Fact]
        public void A_rate_whose_inputs_are_not_whole_per_action_gives_no_per_action_amounts()
        {
            // Hunting's traps: an average over catches and escapes, not a recipe.
            PlanData data = Parse(Json("{\"id\":\"Hunting:WildChicken\",\"skill\":\"Hunting\",\"name\":\"Wild Chicken\",\"level\":1,\"sec\":166.374,\"xp\":1,\"out\":[[\"RawChicken\",21.6]],\"in\":[[\"BasicSnare\",50.93]]}"));

            Assert.Empty(data.Rates[0].Uses);
        }
    }
}
