using System;
using System.IO;
using System.Text;
using Avalonia;
using Avalonia.Media;
using Avalonia.Svg.Skia;
using Xunit;

namespace SkyCD.Imaging.Tests.Rendering;

public sealed class ArtworkRendererTests
{
    static ArtworkRendererTests()
    {
        var builder = AppBuilder.Configure<Application>()
            .UseStandardRuntimePlatformSubsystem()
            .UseSkia();
        builder.RuntimePlatformServicesInitializer?.Invoke();
        builder.RenderingSubsystemInitializer?.Invoke();
    }

    [Fact]
    public void FlatArtworkPreservesCanvasAndPaintOrder()
    {
        var image = Assert.IsType<DrawingImage>(ArtworkRenderer.LoadSvg(Document("""
            <path fill="#123456" d="M1 1h6v6z"/>
            <circle fill="#5dadec" cx="18" cy="18" r="9"/>
            <ellipse fill="#dd2e44" cx="10" cy="20" rx="4" ry="6"/>
            """)));
        var drawing = Assert.IsType<DrawingGroup>(image.Drawing);

        Assert.Equal(new Size(36, 40), image.Size);
        Assert.Collection(drawing.Children,
            layer => AssertFill(layer, Colors.Transparent),
            layer => AssertFill(layer, Color.Parse("#123456")),
            layer => AssertFill(layer, Color.Parse("#5dadec")),
            layer => AssertFill(layer, Color.Parse("#dd2e44")));
    }

    [Theory]
    [InlineData("""<g><path fill="#5dadec" d="M1 1h6v6z"/></g>""")]
    [InlineData("""<path fill="#5dadec" stroke="#dd2e44" d="M1 1h6v6z"/>""")]
    [InlineData("""<circle fill="#5dadec" cx="9" cy="9" r="4" transform="translate(2 2)"/>""")]
    [InlineData("""<rect fill="#5dadec" width="6" height="6"/>""")]
    public void ComplexArtworkUsesSvgFallback(string body)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Document(body)));

        var image = Assert.IsType<SvgImage>(ArtworkRenderer.LoadSvg(stream));

        Assert.NotNull(image.Source);
        Assert.Equal(new Size(36, 40), image.Size);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void CacheDistinguishesCollectionsWithTheSameAssetName()
    {
        const string name = "shared-name";
        const string body = """<path fill="#5dadec" d="M1 1h6v6z"/>""";
        var first = ArtworkRenderer.GetOrLoad("one", name, () => ArtworkRenderer.LoadSvg(Document(body)));
        var second = ArtworkRenderer.GetOrLoad("two", name, () => ArtworkRenderer.LoadSvg(Document(body)));

        Assert.NotSame(first, second);
        Assert.Same(first, ArtworkRenderer.GetOrLoad("one", name, () => throw new InvalidOperationException()));
    }

    [Fact]
    public void LoadsBitmapAndLeavesStreamOpen()
    {
        using var stream = new MemoryStream(Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/iZk9HQAAAABJRU5ErkJggg=="));
        using var bitmap = ArtworkRenderer.LoadBitmap(stream);

        Assert.Equal(new PixelSize(1, 1), bitmap.PixelSize);
        Assert.True(stream.CanRead);
    }

    private static string Document(string body) =>
        $"""<svg xmlns="http://www.w3.org/2000/svg" width="36" height="40" viewBox="0 0 36 40">{body}</svg>""";

    private static void AssertFill(Drawing layer, Color color)
    {
        var geometry = Assert.IsType<GeometryDrawing>(layer);
        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(geometry.Brush);
        Assert.Equal(color, brush.Color);
    }
}
