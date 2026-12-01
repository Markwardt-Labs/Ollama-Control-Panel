namespace Markwardt.OllamaControlPanel.ViewModels;

/// <summary>The editor of an environment variable that has no dedicated setting.</summary>
internal sealed partial class CustomVariableViewModel : ObservableObject
{
    /// <summary>The variable name.</summary>
    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    /// <summary>The variable value.</summary>
    [ObservableProperty]
    public partial string Value { get; set; } = string.Empty;
}
