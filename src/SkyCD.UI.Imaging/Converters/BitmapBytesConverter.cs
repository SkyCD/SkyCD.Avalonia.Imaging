using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace SkyCD.Imaging.Converters;

/// <summary>Converts encoded bitmap bytes to an Avalonia bitmap for one-way bindings.</summary>
public sealed class BitmapBytesConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Decode(value as byte[]);

    /// <summary>Decodes a bitmap or returns null for missing or unreadable image data. The caller owns the bitmap.</summary>
    public static Bitmap? Decode(byte[]? encodedImage) => BitmapLoader.TryLoadBytes(encodedImage);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
