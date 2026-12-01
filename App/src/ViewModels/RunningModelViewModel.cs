namespace Markwardt.OllamaControlPanel.ViewModels;

/// <summary>A row in the list of loaded models, updated in place so the list does not flicker.</summary>
/// <param name="name">The model name.</param>
internal sealed partial class RunningModelViewModel(string name) : ObservableObject
{
    /// <summary>The model name.</summary>
    public string Name => name;

    /// <summary>Memory use, processor split and context length.</summary>
    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    /// <summary>When the model will be unloaded.</summary>
    [ObservableProperty]
    public partial string ExpiryText { get; set; } = string.Empty;

    /// <summary>Shows the latest facts about the model.</summary>
    /// <param name="model">The facts.</param>
    /// <param name="now">The current time.</param>
    public void Update(RunningModel model, DateTimeOffset now)
    {
        string context = model.ContextLength is long length ? $"  |  context {length}" : string.Empty;
        Summary = $"{model.SizeText}  |  {model.ProcessorText}{context}";
        ExpiryText = $"Unloads: {model.DescribeExpiry(now)}";
    }
}
