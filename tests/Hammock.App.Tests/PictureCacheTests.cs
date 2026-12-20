using Hammock.App.Drawing;
using Hammock.Imaging;
using Hammock.Persistence;

namespace Hammock.App.Tests;

public sealed class PictureCacheTests
{
    [Theory]
    [InlineData(1, 64)]
    [InlineData(64, 64)]
    [InlineData(65, 128)]
    [InlineData(1500, 2048)]
    [InlineData(100_000, PictureCache.LargestSide)]
    public void Sizes_go_up_in_steps_so_small_changes_do_not_read_the_file_again(int side, int bucket)
    {
        Assert.Equal(bucket, PictureCache.Bucket(side));
    }

    [Fact]
    public void Every_kind_of_picture_a_project_holds_can_be_read()
    {
        Assert.Equal(ProjectFormat.AssetFileExtensions.Order(), PictureFiles.Extensions.Order());
    }
}
