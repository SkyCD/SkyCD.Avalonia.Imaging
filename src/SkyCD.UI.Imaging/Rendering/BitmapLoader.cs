using System;
using System.IO;
using Avalonia.Media.Imaging;

namespace SkyCD.Imaging;

public static class BitmapLoader
{
    /// <summary>Decodes base64 bitmap data, including base64-prefixed strings and image data URIs.</summary>
    public static Bitmap? TryLoadEmbedded(string? data)
    {
        if (string.IsNullOrWhiteSpace(data))
        {
            return null;
        }

        var payload = data.Trim();
        if (payload.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            var separator = payload.IndexOf(',');
            if (separator < 0)
            {
                return null;
            }

            payload = payload[(separator + 1)..].Trim();
        }
        else if (payload.StartsWith("base64:", StringComparison.OrdinalIgnoreCase))
        {
            payload = payload["base64:".Length..].Trim();
        }

        if (payload.Length == 0)
        {
            return null;
        }

        try
        {
            return TryLoadBytes(Convert.FromBase64String(payload));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    internal static Bitmap? TryLoadBytes(byte[]? encodedImage)
    {
        if (encodedImage is not { Length: > 0 })
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream(encodedImage, writable: false);
            return ArtworkRenderer.LoadBitmap(stream);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or
            NotSupportedException or InvalidDataException)
        {
            return null;
        }
    }
}
