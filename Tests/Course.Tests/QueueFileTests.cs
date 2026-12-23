using System.Text.Json;
using System.Text.Json.Serialization;
using Xunit;

namespace Astrolabe.Course.Tests
{
    /// <summary>Tests that a queue file from a newer Course loses only the parts this one can't read (<see cref="QueueFile"/>).</summary>
    public sealed class QueueFileTests
    {
        static readonly JsonSerializerOptions Options = new() { Converters = { new JsonStringEnumConverter() } };

        [Fact]
        public void A_file_this_version_knows_reads_whole()
        {
            QueueState q = QueueFile.Read("""{"Name":"Mine","Steps":[{"Goal":"Minutes","Amount":5}]}""", Options, out string lost)!;

            Assert.Equal("", lost);
            Assert.Equal("Mine", q.Name);
            Assert.Single(q.Steps);
        }

        [Fact]
        public void Only_the_steps_and_settings_it_cannot_read_are_left_out()
        {
            QueueState q = QueueFile.Read(
                """{"Name":"Mine","Loop":true,"FoodOut":"OrderIn","Steps":[{"Goal":"Minutes","Amount":5},{"Goal":"FromTheFuture","Amount":1},{"Goal":"Times","Amount":7,"Funding":"Loan"}]}""",
                Options, out string lost)!;

            Assert.Equal("2 steps, the setting FoodOut", lost);
            Assert.Equal("Mine", q.Name);
            Assert.True(q.Loop);
            Assert.Equal(5, Assert.Single(q.Steps).Amount);
        }

        [Theory]
        [InlineData("{\"Name\":")]
        [InlineData("[]")]
        public void A_damaged_file_is_still_an_error(string json)
        {
            Assert.ThrowsAny<JsonException>(() => QueueFile.Read(json, Options, out _));
        }
    }
}
