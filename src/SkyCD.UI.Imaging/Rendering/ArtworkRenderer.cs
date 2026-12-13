using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Svg.Skia;
using SkyCD.Imaging.Rendering.Exceptions;

namespace SkyCD.Imaging;

/// <summary>
/// Loads artwork as Avalonia images. Simple SVG shapes use solid-filled geometry
/// and other SVG artwork uses the SVG renderer. Both preserve the artwork's original colors.
/// </summary>
public static class ArtworkRenderer
{
    // F1 selects the non-zero fill rule, the default for SVG paths.
    private const string FillRulePrefix = "F1 ";

    private static readonly ConcurrentDictionary<(string Source, string Name), Lazy<IImage>> Images = new();

    /// <summary>Shares an image for a stable source and name. Include the variant in the name when it affects rendering.</summary>
    public static IImage GetOrLoad(string source, string name, Func<IImage> load) =>
        Images.GetOrAdd((source, name), static (_, loader) => new(loader), load).Value;

    /// <summary>Loads an SVG document from a stream. The caller owns the stream.</summary>
    public static IImage LoadSvg(Stream stream)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        return LoadSvg(reader.ReadToEnd());
    }

    /// <summary>Loads an SVG document, using flat geometry when it preserves the SVG's appearance.</summary>
    public static IImage LoadSvg(string svg)
    {
        var root = XElement.Parse(svg);
        if (TryReadFlatCanvas(root, out var width, out var height))
        {
            try
            {
                return CreateDrawing(root, width, height);
            }
            catch (Exception exception) when (exception is UnsupportedSvgArtworkException or FormatException)
            {
                // Use the full renderer for SVG features the geometry renderer cannot represent.
            }
        }

        return new SvgImage { Source = SvgSource.LoadFromSvg(svg) };
    }

    /// <summary>Decodes a bitmap from a stream. The caller owns the bitmap and the stream.</summary>
    public static Bitmap LoadBitmap(Stream stream) => new(stream);

    private static bool TryReadFlatCanvas(XElement root, out double width, out double height)
    {
        width = 0;
        height = 0;
        if (root.Name.LocalName != "svg" ||
            root.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration &&
                (attribute.Name.Namespace != XNamespace.None || attribute.Name.LocalName is not ("width" or "height" or "viewBox"))))
        {
            return false;
        }

        if (root.Attribute("viewBox") is { } viewBox)
        {
            var parts = viewBox.Value.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            return parts.Length == 4 && TryReadNumber(parts[0], out var x) && x == 0 &&
                TryReadNumber(parts[1], out var y) && y == 0 &&
                TryReadNumber(parts[2], out width) && width > 0 &&
                TryReadNumber(parts[3], out height) && height > 0 &&
                MatchesDimension(root.Attribute("width"), width) && MatchesDimension(root.Attribute("height"), height);
        }

        return TryReadNumber(root.Attribute("width")?.Value, out width) && width > 0 &&
            TryReadNumber(root.Attribute("height")?.Value, out height) && height > 0;
    }

    private static bool MatchesDimension(XAttribute? attribute, double expected) =>
        attribute is null || (TryReadNumber(attribute.Value, out var dimension) && dimension == expected);

    private static bool TryReadNumber(string? text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    /// <summary>One painted layer: the artwork's own color and the path data it fills.</summary>
    private sealed record Layer(string Fill, string PathData);

    /// <summary>Builds a drawing from SVG data using the dimensions of the artwork canvas.</summary>
    private static DrawingImage CreateDrawing(XElement svg, double width, double height)
    {
        var drawing = new DrawingGroup();

        // The transparent canvas fixes the drawing bounds, so a glyph that does not reach the edge of its
        // slot keeps the relative size the emoji set gives it instead of being scaled up to fill the icon.
        drawing.Children.Add(new GeometryDrawing
        {
            Brush = Brushes.Transparent,
            Geometry = new RectangleGeometry(new Rect(0, 0, width, height))
        });

        foreach (var layer in ReadLayers(svg))
        {
            drawing.Children.Add(new GeometryDrawing
            {
                Brush = new SolidColorBrush(Color.Parse(layer.Fill)),
                Geometry = StreamGeometry.Parse(FillRulePrefix + layer.PathData)
            });
        }

        return new DrawingImage { Drawing = drawing };
    }

    /// <summary>
    /// Reads the painted layers of an icon in document order. A solid <c>path</c>, <c>circle</c> or
    /// <c>ellipse</c> is a layer; anything else, a group or a stroke-driven shape, cannot be painted flat.
    /// </summary>
    private static IReadOnlyList<Layer> ReadLayers(XElement svg)
    {
        var layers = new List<Layer>();
        foreach (var element in svg.Elements())
        {
            var name = element.Name.LocalName;
            if (name is not ("path" or "circle" or "ellipse"))
            {
                throw new UnsupportedSvgArtworkException(name);
            }

            var unsupported = element.Attributes().FirstOrDefault(attribute => !IsFlatAttribute(name, attribute));
            if (unsupported is not null)
            {
                throw new UnsupportedSvgArtworkException($"a '{unsupported.Name}' attribute");
            }

            var fill = element.Attribute("fill")?.Value;
            if (fill is not { Length: 4 or 7 } || fill[0] != '#')
            {
                throw new UnsupportedSvgArtworkException("a shape without a solid color fill");
            }

            layers.Add(new Layer(fill, name switch
            {
                "path" => RequiredAttribute(element, "d"),
                "circle" => EllipsePathData(element, "r", "r"),
                _ => EllipsePathData(element, "rx", "ry")
            }));
        }

        if (layers.Count == 0)
        {
            throw new UnsupportedSvgArtworkException("no painted shapes");
        }

        return layers;
    }

    private static bool IsFlatAttribute(string shape, XAttribute attribute) =>
        attribute.IsNamespaceDeclaration ||
        (attribute.Name.Namespace == XNamespace.None && (attribute.Name.LocalName, shape) switch
        {
            ("fill", _) or ("d", "path") or ("r", "circle") or ("rx" or "ry", "ellipse") => true,
            ("cx" or "cy", "circle" or "ellipse") => true,
            _ => false
        });

    private static string EllipsePathData(XElement element, string horizontalName, string verticalName)
    {
        var cx = RequiredNumber(element, "cx");
        var cy = RequiredNumber(element, "cy");
        var rx = RequiredNumber(element, horizontalName);
        var ry = RequiredNumber(element, verticalName);

        // Two half arcs, so the closed figure is a whole ellipse expressed as path data like every layer.
        return FormattableString.Invariant(
            $"M {cx - rx} {cy} a {rx} {ry} 0 1 0 {rx * 2} 0 a {rx} {ry} 0 1 0 {rx * -2} 0 Z");
    }

    private static string RequiredAttribute(XElement element, string attributeName) =>
        element.Attribute(attributeName)?.Value is { Length: > 0 } value
            ? value
            : throw new UnsupportedSvgArtworkException($"'{element.Name.LocalName}' without a '{attributeName}' attribute");

    private static double RequiredNumber(XElement element, string attributeName)
    {
        var text = RequiredAttribute(element, attributeName);
        return TryReadNumber(text, out var value)
            ? value
            : throw new UnsupportedSvgArtworkException($"a non numeric '{attributeName}' attribute");
    }
}
