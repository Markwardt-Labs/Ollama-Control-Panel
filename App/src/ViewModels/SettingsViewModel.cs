namespace Markwardt.OllamaControlPanel.ViewModels;

/// <summary>The editor of the service environment.</summary>
internal sealed partial class SettingsViewModel : ViewModelBase
{
    /// <summary>Initializes a new instance of the <see cref="SettingsViewModel"/> class.</summary>
    /// <param name="store">Reads and writes the configuration.</param>
    /// <param name="catalog">The settings that have their own editor.</param>
    /// <param name="validator">Finds settings that would not work.</param>
    /// <param name="dialogs">Asks for confirmation.</param>
    /// <param name="status">Receives messages.</param>
    public SettingsViewModel(IConfigurationStore store, ISettingCatalog catalog, ISettingsValidator validator, IDialogService dialogs, IStatusReporter status)
        : base(status)
    {
        this.store = store;
        this.validator = validator;
        this.dialogs = dialogs;
        Settings = [.. catalog.Definitions.Select(definition => new SettingViewModel(definition))];
        foreach (SettingViewModel setting in Settings)
        {
            setting.PropertyChanged += OnEditorChanged;
        }

        CustomVariables.CollectionChanged += (_, change) =>
        {
            foreach (CustomVariableViewModel added in change.NewItems?.OfType<CustomVariableViewModel>() ?? [])
            {
                added.PropertyChanged += OnEditorChanged;
            }

            Check();
        };
    }

    private readonly IConfigurationStore store;
    private readonly ISettingsValidator validator;
    private readonly IDialogService dialogs;
    private ServiceConfiguration? current;

    /// <summary>Raised after the configuration has been read from disk.</summary>
    public event EventHandler<ServiceConfiguration>? ConfigurationRead;

    /// <summary>The editors of the known settings.</summary>
    public IReadOnlyList<SettingViewModel> Settings { get; }

    /// <summary>The editors of other variables.</summary>
    public ObservableCollection<CustomVariableViewModel> CustomVariables { get; } = [];

    /// <summary>The drop-in that Apply writes.</summary>
    [ObservableProperty]
    public partial string ManagedPath { get; set; } = string.Empty;

    /// <summary>Problems with the configuration.</summary>
    [ObservableProperty]
    public partial string WarningText { get; set; } = string.Empty;

    /// <summary>Why the settings as edited cannot be applied, or empty.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    public partial string BlockingText { get; set; } = string.Empty;

    /// <summary>Settings from other unit files that would not work, which do not block applying, or empty.</summary>
    [ObservableProperty]
    public partial string ConcernText { get; set; } = string.Empty;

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

    private bool MayApply => CanApply && BlockingText.Length == 0;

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
        current = configuration;
        Check();
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs change)
    {
        // The other properties of an editor are derived from these or only descriptive.
        if (change.PropertyName is nameof(SettingViewModel.Value) or nameof(CustomVariableViewModel.Name))
        {
            Check();
        }
    }

    private IReadOnlyList<SettingsProblem> Check()
    {
        if (current is null)
        {
            return [];
        }

        IReadOnlyList<EnvironmentVariable> overrides = CollectOverrides();
        List<SettingsProblem> problems = [.. validator.Validate(overrides, current)];

        // Rendering covers what makes the file itself invalid, such as bad or repeated names.
        try
        {
            store.Render(overrides);
        }
        catch (InvalidOperationException exception)
        {
            problems.Insert(0, new() { Message = exception.Message, IsBlocking = true });
        }

        BlockingText = Join(problems.Where(problem => problem.IsBlocking));
        ConcernText = Join(problems.Where(problem => !problem.IsBlocking));
        return problems;
    }

    private string Join(IEnumerable<SettingsProblem> problems)
        => string.Join('\n', problems.Select(problem => $"• {problem.Message}"));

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

    [RelayCommand(CanExecute = nameof(MayApply))]
    private async Task Apply()
        => await Guard(async () =>
        {
            // Re-read first, so that nobody is asked to confirm something that another file has since made invalid.
            current = await store.Read();
            IReadOnlyList<SettingsProblem> problems = Check();
            if (BlockingText.Length > 0)
            {
                Status.ReportError($"Settings not applied.\n{BlockingText}");
                return;
            }

            IReadOnlyList<EnvironmentVariable> overrides = CollectOverrides();
            string content = store.Render(overrides);
            bool restart = RestartAfterApply;
            string change = content.Length == 0 ? $"Remove {ManagedPath}" : $"Write {ManagedPath}:\n\n{content}";
            string effect = restart
                ? "If the service is running it will restart, which unloads all models and interrupts requests."
                : "The service keeps its old settings until it restarts.";
            string concerns = problems.Count > 0 ? $"\n\nWarning, from other unit files:\n{ConcernText}" : string.Empty;
            if (!await dialogs.Confirm("Apply settings", $"{change}\n\n{effect}{concerns}"))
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
