namespace Markwardt.OllamaControlPanel.ViewModels;

/// <summary>The editor of one known setting.</summary>
/// <param name="definition">The setting being edited.</param>
internal sealed partial class SettingViewModel(SettingDefinition definition) : ObservableObject
{
    /// <summary>The setting being edited.</summary>
    public SettingDefinition Definition => definition;

    /// <summary>Whether the value is picked from a list.</summary>
    public bool HasChoices => definition.Choices.Count > 0;

    /// <summary>The values that can be picked; the empty one inherits.</summary>
    public ObservableCollection<string> Choices { get; } = [string.Empty, .. definition.Choices];

    /// <summary>The value to set, or empty to leave the setting to other files or the Ollama default.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedChoice), nameof(IsModified))]
    public partial string? Value { get; set; } = string.Empty;

    /// <summary>Whether this application sets the value.</summary>
    public bool IsModified => !string.IsNullOrWhiteSpace(Value);

    /// <summary>What applies while <see cref="Value"/> is empty.</summary>
    [ObservableProperty]
    public partial string FallbackText { get; set; } = string.Empty;

    /// <summary>Explains why editing the value has no effect, or empty.</summary>
    [ObservableProperty]
    public partial string ShadowText { get; set; } = string.Empty;

    /// <summary>
    /// The binding for the list editor. A hidden list still writes back when the value is not among its items, so
    /// writes are ignored for free text settings.
    /// </summary>
    public string? SelectedChoice
    {
        get => HasChoices ? Value : null;
        set
        {
            if (HasChoices && value is not null)
            {
                Value = value;
            }
        }
    }

    /// <summary>Shows what the unit files currently say.</summary>
    /// <param name="configuration">The service configuration.</param>
    public void Show(ServiceConfiguration configuration)
    {
        string value = configuration.Overrides.GetValueOrDefault(definition.Name, string.Empty);

        // A value set by hand, such as "true", must stay selectable rather than being silently dropped.
        if (HasChoices && !Choices.Contains(value))
        {
            Choices.Add(value);
        }

        Value = value;
        FallbackText = configuration.Inherited.TryGetValue(definition.Name, out SourcedValue? inherited)
            ? $"If blank: {inherited.Value} (from {inherited.SourceName})"
            : $"If blank: Ollama default, {definition.DefaultText}";
        ShadowText = configuration.Shadowing.TryGetValue(definition.Name, out SourcedValue? later)
            ? $"No effect: {later.SourceName} is applied later and sets {later.Value}."
            : string.Empty;
    }
}
