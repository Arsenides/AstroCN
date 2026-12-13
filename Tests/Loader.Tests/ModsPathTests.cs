using System.IO;
using Astrolabe.UI;
using Xunit;

namespace MelvorModLoader.Tests
{
    /// <summary>
    /// Tests where the loader and the UI kit put the mods folder, given the game executable's path. Paths are built for
    /// each platform's install layout; nothing is created on disk.
    /// </summary>
    public sealed class ModsPathTests
    {
        static readonly string s_game = Path.Combine(Path.GetTempPath(), "steamapps", "common", "Melvor Idle 2");

        [Theory]
        [InlineData("Melvor2.exe")]
        [InlineData("Melvor2.x86_64")]
        public void Is_next_to_the_executable_on_windows_and_linux(string executable)
        {
            Assert.Equal(Path.Combine(s_game, "mods"), ModsPath.ForExecutable(Path.Combine(s_game, executable)));
        }

        [Fact]
        public void Is_next_to_the_app_bundle_on_mac()
        {
            string executable = Path.Combine(s_game, "Melvor2.app", "Contents", "MacOS", "Melvor2");

            Assert.Equal(Path.Combine(s_game, "mods"), ModsPath.ForExecutable(executable));
        }

        [Theory]
        [InlineData("Melvor2", "Contents")]
        [InlineData("Melvor2.app", "Resources")]
        public void Stays_next_to_the_executable_when_its_folders_only_look_like_an_app_bundle(string app, string contents)
        {
            string folder = Path.Combine(s_game, app, contents, "MacOS");

            Assert.Equal(Path.Combine(folder, "mods"), ModsPath.ForExecutable(Path.Combine(folder, "Melvor2.x86_64")));
        }
    }
}
