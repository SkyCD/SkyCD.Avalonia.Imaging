using System;

namespace SkyCD.Imaging;

internal sealed class UnsupportedSvgArtworkException(string reason)
    : InvalidOperationException($"The flat renderer cannot draw this SVG: {reason}.");
