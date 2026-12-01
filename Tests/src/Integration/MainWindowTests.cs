namespace Markwardt.OllamaControlPanel.Tests.Integration;

/// <summary>Renders the real window headlessly, with the machine facing services mocked.</summary>
public sealed class MainWindowTests
{
    private (MainWindow Window, MainViewModel ViewModel) CreateWindow()
    {
        Mock<IOllamaClient> client = new();
        client.Setup(api => api.GetVersion(It.IsAny<CancellationToken>())).ReturnsAsync("1.2.3");
        client.Setup(api => api.ListModels(It.IsAny<CancellationToken>())).ReturnsAsync([new() { Name = "llama:3b", Size = 2_000_000_000, Capabilities = ["completion"] }]);
        client.Setup(api => api.ListRunning(It.IsAny<CancellationToken>())).ReturnsAsync([new() { Name = "llama:3b", Size = 3_000_000_000, ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(4) }]);
        client.Setup(api => api.Show(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ModelInformation { Parameters = "temperature 1" });

        Mock<IServiceController> services = new();
        services.Setup(controller => controller.GetStatus(It.IsAny<CancellationToken>())).ReturnsAsync(new ServiceStatus { LoadState = "loaded", ActiveState = "active", SubState = "running", UnitFileState = "enabled" });
        services.Setup(controller => controller.ReadLogs(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(string.Join('\n', Enumerable.Range(1, 300).Select(line => $"log line {line}")));

        Mock<IConfigurationStore> configuration = new();
        configuration.Setup(store => store.Read(It.IsAny<CancellationToken>())).ReturnsAsync(new ServiceConfiguration
        {
            ManagedPath = "/etc/systemd/system/ollama.service.d/zz-ollama-control-panel.conf",
            Overrides = new Dictionary<string, string> { ["OLLAMA_HOST"] = "0.0.0.0:11500", ["OLLAMA_DEBUG"] = "true", ["CUSTOM"] = "x" },
        });

        Mock<IPreferencesStore> preferences = new();
        preferences.SetupGet(store => store.Current).Returns(new Preferences());

        ServerAddress address = new(null);
        StatusViewModel status = new();
        RunningViewModel running = new(client.Object, TimeProvider.System, status);
        IDialogService dialogs = Mock.Of<IDialogService>();
        MainViewModel viewModel = new(
            preferences.Object,
            address,
            status,
            new(services.Object, client.Object, address, status),
            new(client.Object, dialogs, running, status),
            running,
            new(configuration.Object, new SettingCatalog(), dialogs, status),
            new(services.Object, status),
            new(preferences.Object, status));
        return (new() { DataContext = viewModel }, viewModel);
    }

    private T Find<T>(Window window, string name)
        where T : Control
        => window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    /// <summary>The newest journal entries are on screen whenever the logs are opened.</summary>
    [AvaloniaFact]
    public async Task LogsOpenAtNewestEntry()
    {
        (MainWindow window, MainViewModel viewModel) = CreateWindow();
        window.Show();
        await viewModel.Initialize(TestContext.Current.CancellationToken);
        TabControl sections = Find<TabControl>(window, "Sections");

        foreach (int index in new[] { 3, 0, 3 })
        {
            sections.SelectedIndex = index;
            Dispatcher.UIThread.RunJobs();
            using Avalonia.Media.Imaging.Bitmap? frame = window.CaptureRenderedFrame();
            Dispatcher.UIThread.RunJobs();
        }

        // The real journal arrives while the view is already on screen.
        viewModel.Logs.Text = string.Join('\n', Enumerable.Range(1, 600).Select(line => $"newer line {line}"));
        Dispatcher.UIThread.RunJobs();
        using Avalonia.Media.Imaging.Bitmap? updated = window.CaptureRenderedFrame();
        Dispatcher.UIThread.RunJobs();

        ScrollViewer scroll = Find<TextBox>(window, "LogText").GetVisualDescendants().OfType<ScrollViewer>().Single();
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
        Assert.Equal(scroll.Extent.Height - scroll.Viewport.Height, scroll.Offset.Y, 1.0);
        window.Close();
    }

    /// <summary>Every section renders, the service bar reflects the state and tab changes keep settings intact.</summary>
    [AvaloniaFact]
    public async Task SectionsRenderAndKeepEdits()
    {
        (MainWindow window, MainViewModel viewModel) = CreateWindow();
        window.Show();
        await viewModel.Initialize(TestContext.Current.CancellationToken);
        viewModel.Models.SelectedModel = viewModel.Models.Models[0];
        Dispatcher.UIThread.RunJobs();

        Assert.False(Find<Button>(window, "StartButton").IsEffectivelyEnabled);
        Assert.True(Find<Button>(window, "StopButton").IsEffectivelyEnabled);
        Assert.True(Find<Button>(window, "LoadButton").IsEffectivelyEnabled);

        TabControl sections = Find<TabControl>(window, "Sections");
        string[] expected = [.. viewModel.Settings.Settings.Select(setting => setting.Value ?? "<null>")];
        string? captureDirectory = Environment.GetEnvironmentVariable("OCP_CAPTURE_DIR");
        foreach (int index in new[] { 0, 1, 2, 3, 4, 2, 0 })
        {
            sections.SelectedIndex = index;
            Dispatcher.UIThread.RunJobs();
            using Avalonia.Media.Imaging.Bitmap? frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            if (captureDirectory is not null)
            {
                frame.Save(Path.Combine(captureDirectory, $"headless-{index}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }
        }

        Assert.Equal(expected, viewModel.Settings.Settings.Select(setting => setting.Value ?? "<null>"));
        Assert.Equal("0.0.0.0:11500", viewModel.Settings.Settings.Single(setting => setting.Definition.Name == "OLLAMA_HOST").Value);
        Assert.Equal("true", viewModel.Settings.Settings.Single(setting => setting.Definition.Name == "OLLAMA_DEBUG").Value);
        Assert.Contains("127.0.0.1:11500", viewModel.Service.ServerText);
        Assert.Equal("CUSTOM", Assert.Single(viewModel.Settings.CustomVariables).Name);
        window.Close();
    }
}
