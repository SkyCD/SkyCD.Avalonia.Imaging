using Avalonia;
using SkyCD.Imaging.Tests.Fixtures;
using Xunit;

namespace SkyCD.Imaging.Tests.Rendering;

[Collection(nameof(AvaloniaRenderingFixture))]
public sealed class BitmapLoaderTests
{
    [Theory]
    [InlineData("")]
    [InlineData("base64:")]
    [InlineData("data:image/png;base64,")]
    public void LoadsBitmapFromEmbeddedData(string prefix)
    {
        using var bitmap = BitmapLoader.TryLoadEmbedded($" {prefix}{TestImages.PngBase64} ");

        Assert.NotNull(bitmap);
        Assert.Equal(new PixelSize(1, 1), bitmap.PixelSize);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("bad/path.png")]
    [InlineData("data:image/png;base64")]
    [InlineData("data:image/png;base64,not!base64")]
    [InlineData("base64:bm90IGFuIGltYWdl")]
    public void ReturnsNullForMissingOrInvalidEmbeddedData(string data)
    {
        Assert.Null(BitmapLoader.TryLoadEmbedded(data));
    }
}
