namespace Markwardt.OllamaControlPanel.ViewModels;

/// <summary>The editor of the service environment.</summary>
/// <param name="store">Reads and writes the configuration.</param>
/// <param name="catalog">The settings that have their own editor.</param>
/// <param name="dialogs">Asks for confirmation.</param>
/// <param name="status">Receives messages.</param>
internal sealed partial class SettingsViewModel(IConfigurationStore store, ISettingCatalog catalog, IDialogService dialogs, IStatusReporter status) : ViewModelBase(status)
{
    /// <summary>Raised after the configuration has been read from disk.</summary>
    public event EventHandler<ServiceConfiguration>? ConfigurationRead;

    /// <summary>The editors of the known settings.</summary>
    public IReadOnlyList<SettingViewModel> Settings { get; } = [.. catalog.Definitions.Select(definition => new SettingViewModel(definition))];

    /// <summary>The editors of other variables.</summary>
    public ObservableCollection<CustomVariableViewModel> CustomVariables { get; } = [];

    /// <summary>The drop-in that Apply writes.</summary>
    [ObservableProperty]
    public partial string ManagedPath { get; set; } = string.Empty;

    /// <summary>Problems with the configuration.</summary>
    [ObservableProperty]
    public partial string WarningText { get; set; } = string.Empty;

    /// <summary>The variables that other files set and that have no editor.</summary>
    [ObservableProperty]
    public partial string OtherText { get; set; } = string.Empty;

    /// <summary>Whether Apply also restarts a running service.</summary>
    [ObservableProperty]
    public partial bool RestartAfterApply { get; set; } = true;

    /// <summary>Whether the managed drop-in may be rewritten.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    public partial bool CanApply { get; set; }

    /// <summary>Reads the configuration, discarding unapplied edits.</summary>
    /// <returns>A task that completes when the editors are up to date.</returns>
    [RelayCommand]
    public async Task Reload()
    {
        bool read = await Guard(async () =>
        {
            ServiceConfiguration configuration = await store.Read();
            Show(configuration);
            ConfigurationRead?.Invoke(this, configuration);
        });

        // Applying from editors that never matched the files would erase the managed drop-in.
        if (!read)
        {
            CanApply = false;
        }
    }

    private void Show(ServiceConfiguration configuration)
    {
        foreach (SettingViewModel setting in Settings)
        {
            setting.Show(configuration);
        }

        HashSet<string> known = [.. Settings.Select(setting => setting.Definition.Name)];
        CustomVariables.Clear();
        foreach ((string name, string value) in configuration.Overrides.Where(pair => !known.Contains(pair.Key)))
        {
            CustomVariables.Add(new() { Name = name, Value = value });
        }

        ManagedPath = configuration.ManagedPath;
        WarningText = string.Join('\n', configuration.Warnings);
        OtherText = string.Join('\n', configuration.Inherited
            .Where(pair => !known.Contains(pair.Key))
            .Select(pair => $"{pair.Key}={pair.Value.Value}  (from {pair.Value.SourceName})"));
        CanApply = configuration.CanApply;
    }

    private IReadOnlyList<EnvironmentVariable> CollectOverrides()
    {
        List<EnvironmentVariable> overrides = [];
        foreach (SettingViewModel setting in Settings)
        {
            string value = setting.Value?.Trim() ?? string.Empty;
            if (value.Length == 0)
            {
                continue;
            }

            if (setting.Definition.IsNumber && !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                throw new InvalidOperationException($"{setting.Definition.Title} must be a whole number.");
            }

            overrides.Add(new() { Name = setting.Definition.Name, Value = value });
        }

        foreach (CustomVariableViewModel variable in CustomVariables.Where(variable => variable.Name.Length > 0 || variable.Value.Length > 0))
        {
            overrides.Add(new() { Name = variable.Name.Trim(), Value = variable.Value });
        }

        return overrides;
    }

    [RelayCommand]
    private void AddVariable()
        => CustomVariables.Add(new());

    [RelayCommand]
    private void RemoveVariable(CustomVariableViewModel variable)
        => CustomVariables.Remove(variable);

    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task Apply()
        => await Guard(async () =>
        {
            IReadOnlyList<EnvironmentVariable> overrides = CollectOverrides();
            string content = store.Render(overrides);
            bool restart = RestartAfterApply;
            string change = content.Length == 0 ? $"Remove {ManagedPath}" : $"Write {ManagedPath}:\n\n{content}";
            string effect = restart
                ? "If the service is running it will restart, which unloads all models and interrupts requests."
                : "The service keeps its old settings until it restarts.";
            if (!await dialogs.Confirm("Apply settings", $"{change}\n\n{effect}"))
            {
                return;
            }

            CommandResult result = await store.Apply(overrides, restart);
            if (!result.IsSuccess)
            {
                // The editors are left alone so that nothing typed is lost.
                Status.ReportError($"Apply failed: {result.FailureText}");
                return;
            }

            Status.Report(restart ? "Settings applied. Check the service state and logs to confirm it came back." : "Settings saved.");
            await Reload();
        });
}
