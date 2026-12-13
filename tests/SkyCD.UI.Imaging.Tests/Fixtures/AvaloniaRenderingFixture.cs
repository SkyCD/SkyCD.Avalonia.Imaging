using Avalonia;
using Xunit;

namespace SkyCD.Imaging.Tests.Fixtures;

[CollectionDefinition(nameof(AvaloniaRenderingFixture))]
public sealed class AvaloniaRenderingCollection : ICollectionFixture<AvaloniaRenderingFixture>;

public sealed class AvaloniaRenderingFixture
{
    public AvaloniaRenderingFixture()
    {
        var builder = AppBuilder.Configure<Application>()
            .UseStandardRuntimePlatformSubsystem()
            .UseSkia();
        builder.RuntimePlatformServicesInitializer?.Invoke();
        builder.RenderingSubsystemInitializer?.Invoke();
    }
}
