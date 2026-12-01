[assembly: AvaloniaTestApplication(typeof(Markwardt.OllamaControlPanel.Tests.TestApplication))]

namespace Markwardt.OllamaControlPanel.Tests;

/// <summary>Configures the application for headless UI tests, rendering with Skia so frames can be captured.</summary>
public sealed class TestApplication
{
    /// <summary>Builds the headless application.</summary>
    /// <returns>The app builder.</returns>
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new() { UseHeadlessDrawing = false });
}
