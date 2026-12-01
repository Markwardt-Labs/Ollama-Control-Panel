namespace Markwardt.OllamaControlPanel.ViewModels;

/// <summary>The editor of this application's own settings.</summary>
/// <param name="store">Persists the preferences.</param>
/// <param name="status">Receives messages.</param>
internal sealed partial class PreferencesViewModel(IPreferencesStore store, IStatusReporter status) : ViewModelBase(status)
{
    /// <summary>Raised after new preferences are saved.</summary>
    public event EventHandler? Saved;

    /// <summary>The API address, or empty to derive it from the service.</summary>
    [ObservableProperty]
    public partial string ServerUrl { get; set; } = string.Empty;

    /// <summary>The systemd unit that runs Ollama.</summary>
    [ObservableProperty]
    public partial string ServiceName { get; set; } = string.Empty;

    /// <summary>Shows the preferences in effect.</summary>
    public void Show()
    {
        ServerUrl = store.Current.ServerUrl;
        ServiceName = store.Current.ServiceName;
    }

    [RelayCommand]
    private async Task Save()
    {
        bool saved = await Guard(async () =>
        {
            Preferences preferences = new() { ServerUrl = ServerUrl.Trim(), ServiceName = ServiceName.Trim() };
            UnitName.Normalize(preferences.ServiceName);
            if (preferences.ServerUrl.Length > 0)
            {
                new ServerAddress(null).Resolve(preferences.ServerUrl, null);
            }

            await store.Save(preferences);
            Status.Report("Preferences saved.");
        });

        if (saved)
        {
            Saved?.Invoke(this, EventArgs.Empty);
        }
    }
}
