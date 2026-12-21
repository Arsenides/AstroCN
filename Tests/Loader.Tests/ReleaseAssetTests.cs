using MelvorModLoader;
using Xunit;

namespace MelvorModLoader.Tests
{
    /// <summary>
    /// Tests which GitHub release zips the update check reads as a loader or mod update, and which it ignores. Only the
    /// Windows names count: they carry the same versions as the Linux and Mac zips.
    /// </summary>
    public sealed class ReleaseAssetTests
    {
        [Theory]
        [InlineData("AstrolabeLoader-0.5.8.zip", "Loader", "0.5.8")]
        [InlineData("AstrolabeCourse-0.15.1.zip", "Course", "0.15.1")]
        [InlineData("AstrolabeLoader-0.5.13.1.zip", "Loader", "0.5.13.1")]
        [InlineData("AstrolabeCourse-0.16.4.1.zip", "Course", "0.16.4.1")]
        public void A_loader_or_mod_zip_gives_its_name_and_version(string asset, string name, string version)
        {
            Assert.Equal((name, version), ReleaseAsset.Parse(asset));
        }

        [Theory]
        [InlineData("AstrolabeLoader-Mac-0.5.8.zip")]
        [InlineData("AstrolabeAll-Mac-0.5.8.zip")]
        [InlineData("AstrolabeLoader-Linux-0.5.8.zip")]
        [InlineData("AstrolabeAll-Linux-0.5.8.zip")]
        [InlineData("AstrolabeAll-0.5.8.zip")]
        [InlineData("Source code.zip")]
        public void Platform_zips_and_the_all_in_one_zip_are_not_updates_of_their_own(string asset)
        {
            Assert.Null(ReleaseAsset.Parse(asset));
        }
    }
}
