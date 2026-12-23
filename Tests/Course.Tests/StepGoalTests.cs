using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Xunit;

namespace Astrolabe.Course.Tests
{
    /// <summary>
    /// Tests steps with several goals and conditions: how they read, save and copy, what an edit keeps, and when a
    /// condition passes. Amounts stay under 1,000: the text groups thousands by the player's culture.
    /// </summary>
    public sealed class StepGoalTests
    {
        static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

        static StepGoal More(int amount, string item) => new() { Goal = Goal.MoreItems, Amount = amount, Item = item, ItemName = item };

        static Step Fish(Goal goal, int amount, string item = "", params StepGoal[] or)
        {
            var s = new Step { Action = new ActionRef { Entity = "Fishing", Target = "Shrimp" }, Goal = goal, Amount = amount, Item = item, ItemName = item };
            s.Or.AddRange(or);
            return s;
        }

        [Fact]
        public void Several_goals_read_with_or()
        {
            Step s = Fish(Goal.Minutes, 45, "", More(100, "Shrimp"), new StepGoal { Goal = Goal.UntilStops });

            Assert.Equal("for 45 min or until 100 more Shrimp or it stops by itself", s.GoalText());
        }

        [Theory]
        [InlineData(0, "until no Logs are left")]
        [InlineData(50, "until only 50 Logs are left")]
        public void An_items_left_goal_reads_as_what_remains(int amount, string expected)
        {
            Assert.Equal(expected, Fish(Goal.ItemLeft, amount, "Logs").GoalText());
        }

        [Theory]
        [InlineData(true, "skipped", "skipped")]
        [InlineData(true, "", "")]
        [InlineData(false, "running", "")]
        public void How_a_step_ended_is_saved_and_a_running_state_is_not(bool done, string state, string expected)
        {
            Step s = Fish(Goal.Minutes, 5);
            s.Done = done;
            s.State = state;

            Step back = System.Text.Json.JsonSerializer.Deserialize<Step>(System.Text.Json.JsonSerializer.Serialize(s))!;

            Assert.Equal(done, back.Done);
            Assert.Equal(expected, back.State);
        }

        [Fact]
        public void Conditions_read_with_and_and_say_what_happens_otherwise()
        {
            Step s = Fish(Goal.UntilStops, 0);
            Assert.Equal("", s.ConditionText());
            s.OnlyIf.Add(new StepCondition { Kind = ConditionKind.Level, Amount = 40, Name = "Fishing" });
            s.OnlyIf.Add(new StepCondition { Kind = ConditionKind.ItemVsItem, Below = true, Name = "Shrimp", OtherName = "Trout" });

            Assert.Equal("only if Fishing is level 40 or higher and the bank has fewer Shrimp than Trout, else it is skipped", s.ConditionText());
            s.IfNot = IfNot.Wait;
            Assert.EndsWith(", else it waits", s.ConditionText());
        }

        [Theory]
        [InlineData(false, 40, true)]
        [InlineData(false, 39, false)]
        [InlineData(true, 40, false)]
        [InlineData(true, 39, true)]
        public void A_condition_is_at_least_or_below_its_amount(bool below, long have, bool passes)
        {
            Assert.Equal(passes, new StepCondition { Kind = ConditionKind.Level, Below = below, Amount = 40 }.Passes(have));
        }

        [Theory]
        [InlineData(false, 5, 5, true)]
        [InlineData(true, 5, 5, false)]
        [InlineData(true, 4, 5, true)]
        public void Item_against_item_compares_the_two_counts(bool below, long have, long other, bool passes)
        {
            Assert.Equal(passes, new StepCondition { Kind = ConditionKind.ItemVsItem, Below = below, Amount = 999 }.Passes(have, other));
        }

        [Fact]
        public void A_step_saved_before_more_goals_reads_the_same()
        {
            const string old = """{"Action":{"Entity":"Fishing","Target":"Shrimp"},"Goal":"MoreItems","Amount":100,"Item":"Shrimp","ItemName":"Shrimp","Begun":true,"StartCount":20,"Held":7}""";

            Step s = JsonSerializer.Deserialize<Step>(old, Json)!;

            Assert.Equal((Goal.MoreItems, 100, "Shrimp", 20, (int?)7), (s.First.Goal, s.First.Amount, s.First.Item, s.First.StartCount, s.First.Held));
            Assert.Empty(s.Or);
            Assert.Empty(s.OnlyIf);
            Assert.Single(s.Goals);
        }

        [Fact]
        public void More_goals_and_conditions_survive_a_save_with_their_progress()
        {
            Step s = Fish(Goal.Minutes, 45, "", More(100, "Shrimp"));
            s.Or[0].StartCount = 12;
            s.OnlyIf.Add(new StepCondition { Kind = ConditionKind.BankCount, Below = true, Amount = 5, Id = "Trout" });
            s.IfNot = IfNot.Wait;

            Step read = JsonSerializer.Deserialize<Step>(JsonSerializer.Serialize(s, Json), Json)!;

            Assert.Equal((Goal.MoreItems, 100, "Shrimp", 12), (read.Or[0].Goal, read.Or[0].Amount, read.Or[0].Item, read.Or[0].StartCount));
            Assert.Equal((ConditionKind.BankCount, true, 5, "Trout"), (read.OnlyIf[0].Kind, read.OnlyIf[0].Below, read.OnlyIf[0].Amount, read.OnlyIf[0].Id));
            Assert.Equal(IfNot.Wait, read.IfNot);
        }

        [Fact]
        public void A_copy_has_its_own_goals_and_no_progress()
        {
            Step s = Fish(Goal.Minutes, 45, "", More(100, "Shrimp"));
            s.Or[0].StartCount = 12;
            s.OnlyIf.Add(new StepCondition { Kind = ConditionKind.Level, Amount = 40 });

            Step copy = s.Copy();
            copy.Or[0].Amount = 5;
            copy.OnlyIf[0].Amount = 5;

            Assert.Equal((100, 40), (s.Or[0].Amount, s.OnlyIf[0].Amount));
            Assert.Equal(0, copy.Or[0].StartCount);
        }

        [Fact]
        public void Changing_a_running_step_to_gain_items_starts_counting_from_now()
        {
            Step was = Fish(Goal.Times, 30);
            was.Begun = true;
            was.TimesDone = 20;
            Step now = Fish(Goal.MoreItems, 100, "Shrimp");

            Queue.KeepProgress(was, now, _ => 5000);

            Assert.True(now.Begun);
            Assert.Equal((5000, (int?)0, 0L), (now.StartCount, now.Held, now.TimesDone));
        }

        [Fact]
        public void A_goal_that_still_counts_the_same_keeps_its_count_wherever_it_moved()
        {
            Step was = Fish(Goal.MoreItems, 100, "Shrimp");
            was.Begun = true;
            was.StartCount = 40;
            Step now = Fish(Goal.Minutes, 60, "", More(200, "Shrimp"), More(50, "Trout"));

            Queue.KeepProgress(was, now, _ => 900);

            Assert.Equal(new[] { 900, 40, 900 }, now.Goals.Select(g => g.StartCount));
            Assert.Equal(new int?[] { null, null, 0 }, now.Goals.Select(g => g.Held));
        }
    }
}
