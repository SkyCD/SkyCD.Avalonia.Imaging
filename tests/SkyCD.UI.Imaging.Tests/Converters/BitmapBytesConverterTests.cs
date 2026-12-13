using System;
using System.Globalization;
using Avalonia;
using Avalonia.Media.Imaging;
using SkyCD.Imaging.Converters;
using SkyCD.Imaging.Tests.Fixtures;
using Xunit;

namespace SkyCD.Imaging.Tests.Converters;

[Collection(nameof(AvaloniaRenderingFixture))]
public sealed class BitmapBytesConverterTests
{
    private readonly BitmapBytesConverter converter = new();

    [Fact]
    public void ConvertsEncodedPngToBitmap()
    {
        var bytes = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/iZk9HQAAAABJRU5ErkJggg==");

        using var bitmap = Assert.IsType<Bitmap>(converter.Convert(bytes, typeof(Bitmap), null, CultureInfo.InvariantCulture));

        Assert.Equal(new PixelSize(1, 1), bitmap.PixelSize);
    }

    [Fact]
    public void ReturnsNullForMissingOrUnreadableBytes()
    {
        Assert.Null(BitmapBytesConverter.Decode(null));
        Assert.Null(BitmapBytesConverter.Decode([]));
        Assert.Null(BitmapBytesConverter.Decode([1, 2, 3]));
        Assert.Null(converter.Convert("image.png", typeof(Bitmap), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void RejectsReverseConversion()
    {
        Assert.Throws<NotSupportedException>(() =>
            converter.ConvertBack(null, typeof(byte[]), null, CultureInfo.InvariantCulture));
    }
}
