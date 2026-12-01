namespace Markwardt.OllamaControlPanel.Models;

/// <summary>Descriptive facts about a model, as reported by Ollama.</summary>
internal sealed record ModelDetails
{
    /// <summary>The architecture family.</summary>
    public string? Family { get; init; }

    /// <summary>The parameter count, such as <c>25.2B</c>.</summary>
    public string? ParameterSize { get; init; }

    /// <summary>The quantization, such as <c>Q4_K_M</c>.</summary>
    public string? QuantizationLevel { get; init; }

    /// <summary>The longest context the model supports, if reported.</summary>
    public long? ContextLength { get; init; }
}
