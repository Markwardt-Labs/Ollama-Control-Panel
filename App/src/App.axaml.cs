namespace Markwardt.OllamaControlPanel;

/// <summary>The Avalonia application and composition root.</summary>
internal sealed class App : Application
{
    /// <inheritdoc />
    public override void Initialize()
        => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            MainWindow window = new();
            HttpClient http = new() { Timeout = Timeout.InfiniteTimeSpan };
            CancellationTokenSource shutdown = new();
            window.DataContext = Compose(window, http);
            window.Opened += async (_, _) => await ((MainViewModel)window.DataContext).Run(shutdown.Token);
            desktop.Exit += (_, _) =>
            {
                shutdown.Cancel();
                shutdown.Dispose();
                http.Dispose();
            };
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private MainViewModel Compose(Window window, HttpClient http)
    {
        string preferencesPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
            "ollama-control-panel",
            "preferences.json");

        PreferencesStore preferences = new(preferencesPath);
        CommandRunner commands = new();
        PrivilegedRunner privileged = new(commands, Environment.IsPrivilegedProcess);
        ServiceController services = new(commands, privileged, preferences);
        SettingCatalog catalog = new();
        SettingsValidator validator = new(catalog);
        ConfigurationStore configuration = new(services, privileged, preferences, validator, "/etc/systemd/system");
        ServerAddress address = new(Environment.GetEnvironmentVariable("OLLAMA_HOST"));
        OllamaClient client = new(http, address);
        DialogService dialogs = new(() => window);
        StatusViewModel status = new();
        RunningViewModel running = new(client, TimeProvider.System, status);

        return new(
            preferences,
            address,
            status,
            new(services, client, address, status),
            new(client, dialogs, running, status),
            running,
            new(configuration, catalog, validator, dialogs, status),
            new(services, status),
            new(preferences, status));
    }
}
