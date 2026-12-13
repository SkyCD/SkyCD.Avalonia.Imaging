# SkyCD.UI.Imaging

Load SVG artwork and encoded bitmap images in Avalonia on .NET 10. The
package accepts markup and streams from any source.

```csharp
using SkyCD.Imaging;

image.Source = ArtworkRenderer.LoadSvg(svgMarkup);

using var stream = File.OpenRead("example.png");
using var bitmap = ArtworkRenderer.LoadBitmap(stream);
```

SVG paths, circles, and ellipses with solid fills can use Avalonia geometry.
The full SVG renderer handles artwork with features such as groups, strokes,
and gradients. `LoadSvg` and `LoadBitmap` leave supplied streams open.

For solid icons, `ArtworkRenderer.TryLoadFlatSvg(stream, tint)` renders in
viewBox coordinates and uses the caller's tint for `currentColor`. Use
`BitmapLoader.TryLoadEmbedded(data)` for base64 bitmap text or image data
URIs. Bitmap decoding rejects images with an empty pixel size.

Use `GetOrLoad(source, name, loader)` to share long-lived artwork under a
stable key. Include any size or theme variant in the key. Cached images are
shared and should be kept alive for the lifetime of the application.

For Avalonia bindings backed by encoded `byte[]` values, use the one-way
`SkyCD.Imaging.Converters.BitmapBytesConverter`. Its `Decode` method also
accepts byte arrays from code. Missing or unreadable data returns `null`.

Install `SkyCD.UI.Imaging` from the SkyCD GitHub Packages feed.

## Build and test

From the repository root, using the .NET 10 SDK:

```sh
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
dotnet pack src/SkyCD.UI.Imaging -c Release --no-build -o artifacts
```
