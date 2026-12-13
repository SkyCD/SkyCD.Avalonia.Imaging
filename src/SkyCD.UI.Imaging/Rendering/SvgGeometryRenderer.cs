using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Media;
using SkyCD.Imaging.Rendering.Exceptions;

namespace SkyCD.Imaging.Rendering;

internal static class SvgGeometryRenderer
{
    internal static DrawingImage? TryCreate(XElement root, bool useViewBoxSize, Color? currentColor = null)
    {
        if (!TryReadFlatCanvas(root, useViewBoxSize, out var width, out var height))
        {
            return null;
        }

        try
        {
            return CreateDrawing(root, width, height, currentColor);
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException or
            InvalidOperationException or OverflowException)
        {
            return null;
        }
    }

    private static bool TryReadFlatCanvas(XElement root, bool useViewBoxSize, out double width, out double height)
    {
        width = 0;
        height = 0;
        if (root.Name.LocalName != "svg" ||
            root.Attributes().Any(attribute => !IsFlatRootAttribute(attribute, useViewBoxSize)))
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
                (useViewBoxSize || (MatchesDimension(root.Attribute("width"), width) &&
                    MatchesDimension(root.Attribute("height"), height)));
        }

        return TryReadNumber(root.Attribute("width")?.Value, out width) && width > 0 &&
            TryReadNumber(root.Attribute("height")?.Value, out height) && height > 0;
    }

    private static bool IsFlatRootAttribute(XAttribute attribute, bool useViewBoxSize) =>
        attribute.IsNamespaceDeclaration ||
        (attribute.Name.Namespace == XNamespace.None && attribute.Name.LocalName switch
        {
            "width" or "height" or "viewBox" or "fill" or "fill-rule" => true,
            "style" when useViewBoxSize => attribute.Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .All(declaration => declaration.Split(':', 2, StringSplitOptions.TrimEntries) is ["flex" or "line-height", _]),
            _ => false
        });

    private static bool MatchesDimension(XAttribute? attribute, double expected) =>
        attribute is null || (TryReadNumber(attribute.Value, out var dimension) && dimension == expected);

    private static bool TryReadNumber(string? text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    /// <summary>One painted layer: the artwork's own color and the path data it fills.</summary>
    private sealed record Layer(Color Fill, string FillRulePrefix, string PathData);

    /// <summary>Builds a drawing from SVG data using the dimensions of the artwork canvas.</summary>
    private static DrawingImage CreateDrawing(XElement svg, double width, double height, Color? currentColor)
    {
        var drawing = new DrawingGroup();

        // The transparent canvas fixes the drawing bounds, so a glyph that does not reach the edge of its
        // slot keeps its position and proportions inside the intended canvas.
        drawing.Children.Add(new GeometryDrawing
        {
            Brush = Brushes.Transparent,
            Geometry = new RectangleGeometry(new Rect(0, 0, width, height))
        });

        foreach (var layer in ReadLayers(svg, currentColor))
        {
            drawing.Children.Add(new GeometryDrawing
            {
                Brush = new SolidColorBrush(layer.Fill),
                Geometry = StreamGeometry.Parse(layer.FillRulePrefix + layer.PathData)
            });
        }

        return new DrawingImage { Drawing = drawing };
    }

    /// <summary>
    /// Reads the painted layers of an icon in document order. A solid <c>path</c>, <c>circle</c> or
    /// <c>ellipse</c> is a layer; anything else, a group or a stroke-driven shape, cannot be painted flat.
    /// </summary>
    private static IReadOnlyList<Layer> ReadLayers(XElement svg, Color? currentColor)
    {
        var layers = new List<Layer>();
        foreach (var element in svg.Elements())
        {
            var name = element.Name.LocalName;
            if (name is "title" or "desc")
            {
                continue;
            }

            if (name is not ("path" or "circle" or "ellipse"))
            {
                throw new UnsupportedSvgArtworkException(name);
            }

            var unsupported = element.Attributes().FirstOrDefault(attribute => !IsFlatAttribute(name, attribute));
            if (unsupported is not null)
            {
                throw new UnsupportedSvgArtworkException($"a '{unsupported.Name}' attribute");
            }

            var fill = (element.Attribute("fill") ?? svg.Attribute("fill"))?.Value switch
            {
                "currentColor" when currentColor is { } tint => tint,
                { Length: 4 or 7 } hex when hex[0] == '#' => Color.Parse(hex),
                _ => throw new UnsupportedSvgArtworkException("a shape without a solid color fill")
            };
            var fillRulePrefix = (element.Attribute("fill-rule") ?? svg.Attribute("fill-rule"))?.Value switch
            {
                "evenodd" => "F0 ",
                null or "nonzero" => "F1 ",
                _ => throw new UnsupportedSvgArtworkException("an unrecognized fill rule")
            };

            layers.Add(new Layer(fill, fillRulePrefix, name switch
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
            ("fill" or "fill-rule" or "clip-rule", _) or ("d", "path") or ("r", "circle") or ("rx" or "ry", "ellipse") => true,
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
