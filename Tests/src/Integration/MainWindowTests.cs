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
        services.Setup(controller => controller.Execute(It.IsAny<ServiceAction>(), It.IsAny<CancellationToken>())).ReturnsAsync(new CommandResult { ExitCode = 0 });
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
            new(configuration.Object, new SettingCatalog(), new SettingsValidator(new SettingCatalog()), dialogs, status),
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

    private void Click(Button button)
    {
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private void DoubleClick(MainWindow window, Point point)
    {
        for (int press = 0; press < 2; press++)
        {
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
        }

        Dispatcher.UIThread.RunJobs();
    }

    private Point Center(MainWindow window, Control control)
        => control.TranslatePoint(new(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    /// <summary>A double click on the top bar maximizes and restores the window, as on a title bar.</summary>
    [AvaloniaFact]
    public void DoubleClickingTheTopBarTogglesMaximized()
    {
        (MainWindow window, MainViewModel _) = CreateWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Border bar = Find<Border>(window, "TopBar");
        Point empty = bar.TranslatePoint(new(500, bar.Bounds.Height / 2), window)!.Value;

        DoubleClick(window, empty);
        Assert.Equal(WindowState.Maximized, window.WindowState);

        // Elsewhere, so that this is a new double click and not the third and fourth click of the first.
        DoubleClick(window, empty - new Point(80, 0));
        Assert.Equal(WindowState.Normal, window.WindowState);
        window.Close();
    }

    /// <summary>Double clicking a button of the top bar never maximizes the window, whether or not the button is enabled.</summary>
    [AvaloniaFact]
    public async Task DoubleClickingATopBarButtonLeavesTheWindowAlone()
    {
        (MainWindow window, MainViewModel viewModel) = CreateWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Button disabled = Find<Button>(window, "RestartButton");
        Assert.False(disabled.IsEffectivelyEnabled);

        DoubleClick(window, Center(window, disabled));
        Assert.Equal(WindowState.Normal, window.WindowState);

        await viewModel.Initialize(TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
        Button enabled = Find<Button>(window, "StopButton");
        Assert.True(enabled.IsEffectivelyEnabled);
        DoubleClick(window, Center(window, enabled) + new Point(0, 1));

        Assert.Equal(WindowState.Normal, window.WindowState);
        window.Close();
    }

    /// <summary>A single press and a small movement on the top bar leaves the window alone; only real travel starts a move.</summary>
    [AvaloniaFact]
    public void PressingTheTopBarDoesNotMaximize()
    {
        (MainWindow window, MainViewModel _) = CreateWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Border bar = Find<Border>(window, "TopBar");
        Point start = bar.TranslatePoint(new(500, bar.Bounds.Height / 2), window)!.Value;

        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(2, 1));
        window.MouseMove(start + new Point(40, 20));
        window.MouseUp(start + new Point(40, 20), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(WindowState.Normal, window.WindowState);
        window.Close();
    }

    /// <summary>The window draws its own title bar, so its buttons must do what a title bar's would.</summary>
    [AvaloniaFact]
    public void WindowControlsReplaceTitleBar()
    {
        (MainWindow window, MainViewModel _) = CreateWindow();
        bool closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(WindowDecorations.None, window.WindowDecorations);
        Panel grips = Find<Panel>(window, "ResizeGrips");
        Assert.Equal(
            Enum.GetValues<WindowEdge>().Order(),
            grips.Children.Select(grip => (WindowEdge)((Control)grip).Tag!).Order());

        Click(Find<Button>(window, "MaximizeButton"));
        Assert.Equal(WindowState.Maximized, window.WindowState);
        Assert.False(Find<Button>(window, "MaximizeButton").IsVisible);
        Assert.False(grips.IsVisible);
        Click(Find<Button>(window, "RestoreButton"));
        Assert.Equal(WindowState.Normal, window.WindowState);
        Assert.True(Find<Button>(window, "MaximizeButton").IsVisible);
        Assert.True(grips.IsVisible);
        Click(Find<Button>(window, "MinimizeButton"));
        Assert.Equal(WindowState.Minimized, window.WindowState);
        Click(Find<Button>(window, "CloseButton"));
        Assert.True(closed);
    }

    /// <summary>The status bar is grey while idle, marks work in progress and turns red after a failure.</summary>
    [AvaloniaFact]
    public async Task StatusBarAndBadgeFollowState()
    {
        (MainWindow window, MainViewModel viewModel) = CreateWindow();
        window.Show();
        await viewModel.Initialize(TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
        Border bar = Find<Border>(window, "StatusBar");
        Assert.DoesNotContain("working", bar.Classes);
        Assert.DoesNotContain("error", bar.Classes);
        Assert.True(Find<Border>(window, "LoadedCount").IsVisible);

        viewModel.Service.IsBusy = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("working", bar.Classes);
        Capture(window, "headless-working");
        viewModel.Service.IsBusy = false;
        viewModel.Status.ReportError("Apply failed: Job for ollama.service failed because the control process exited with error code.");
        viewModel.Running.Clear();
        Dispatcher.UIThread.RunJobs();

        Assert.DoesNotContain("working", bar.Classes);
        Assert.Contains("error", bar.Classes);
        Assert.False(Find<Border>(window, "LoadedCount").IsVisible);
        Capture(window, "headless-error");
        window.Close();
    }

    /// <summary>At the smallest window size every section's controls stay inside the window.</summary>
    [AvaloniaFact]
    public async Task ControlsFitAtMinimumSize()
    {
        (MainWindow window, MainViewModel viewModel) = CreateWindow();
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        window.Show();
        await viewModel.Initialize(TestContext.Current.CancellationToken);
        viewModel.Models.SelectedModel = viewModel.Models.Models[0];
        TabControl sections = Find<TabControl>(window, "Sections");

        foreach (int index in new[] { 0, 1, 2, 3, 4 })
        {
            sections.SelectedIndex = index;
            Dispatcher.UIThread.RunJobs();
            Capture(window, $"minimum-{index}");

            // Controls inside scrolling areas may be off screen; everything pinned to the window may not.
            foreach (Button button in window.GetVisualDescendants().OfType<Button>().Where(IsPinned))
            {
                Point corner = button.TranslatePoint(new(button.Bounds.Width, button.Bounds.Height), window)!.Value;
                Assert.True(corner.X <= window.MinWidth + 0.5 && corner.Y <= window.MinHeight + 0.5, $"{button.Name ?? button.Content} in section {index} ends at {corner}.");
            }
        }

        window.Close();
    }

    private bool IsPinned(Button button)
        => button.IsEffectivelyVisible && button.TemplatedParent is null && !button.GetVisualAncestors().OfType<ScrollViewer>().Any();

    /// <summary>The question dialog has the app's own title strip, defaults to Cancel and reports the answer.</summary>
    /// <param name="button">The button pressed.</param>
    /// <param name="expected">The answer.</param>
    [AvaloniaTheory]
    [InlineData("ConfirmButton", true)]
    [InlineData("CancelButton", false)]
    public async Task ConfirmDialogReportsAnswer(string button, bool expected)
    {
        (MainWindow window, MainViewModel _) = CreateWindow();
        window.Show();
        ConfirmDialog dialog = new() { Title = "Delete model", Message = "Delete llama:3b?" };
        Task<bool> answer = dialog.ShowDialog<bool>(window);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(WindowDecorations.None, dialog.WindowDecorations);
        Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Delete model" && text.IsEffectivelyVisible);
        Assert.True(Find<Button>(dialog, "CancelButton").IsFocused);
        Capture(dialog, "headless-dialog");
        Click(Find<Button>(dialog, button));

        Assert.Equal(expected, await answer);
        window.Close();
    }

    /// <summary>Choosing a broken combination in the dropdowns disables Apply and shows why next to it.</summary>
    [AvaloniaFact]
    public async Task BrokenCombinationShowsReasonAndDisablesApply()
    {
        (MainWindow window, MainViewModel viewModel) = CreateWindow();
        window.Show();
        await viewModel.Initialize(TestContext.Current.CancellationToken);
        Find<TabControl>(window, "Sections").SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<Button>(window, "ApplyButton").IsEffectivelyEnabled);
        Assert.False(Find<ScrollViewer>(window, "ProblemPanel").IsVisible);

        Choose(window, "OLLAMA_KV_CACHE_TYPE", "q8_0");
        Choose(window, "OLLAMA_FLASH_ATTENTION", "0");

        Assert.False(Find<Button>(window, "ApplyButton").IsEffectivelyEnabled);
        Assert.True(Find<ScrollViewer>(window, "ProblemPanel").IsVisible);
        SelectableTextBlock reason = Find<SelectableTextBlock>(window, "BlockingMessage");
        Assert.True(reason.IsEffectivelyVisible);
        Assert.Contains("every model load would fail", reason.Text);
        Capture(window, "headless-blocked");

        Choose(window, "OLLAMA_FLASH_ATTENTION", "1");

        Assert.True(Find<Button>(window, "ApplyButton").IsEffectivelyEnabled);
        Assert.False(Find<ScrollViewer>(window, "ProblemPanel").IsVisible);
        window.Close();
    }

    private void Choose(Window window, string name, string value)
    {
        ComboBox choices = window.GetVisualDescendants().OfType<ComboBox>()
            .Single(box => box.DataContext is SettingViewModel setting && setting.Definition.Name == name);
        choices.SelectedItem = value;
        Dispatcher.UIThread.RunJobs();
    }

    private void Capture(Window window, string name)
    {
        using Avalonia.Media.Imaging.Bitmap? frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("OCP_CAPTURE_DIR") is string directory)
        {
            frame.Save(Path.Combine(directory, $"{name}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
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
