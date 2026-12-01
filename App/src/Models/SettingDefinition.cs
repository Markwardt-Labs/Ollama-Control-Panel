namespace Markwardt.OllamaControlPanel.Models;

/// <summary>Describes an Ollama environment variable that has its own editor.</summary>
internal sealed record SettingDefinition
{
    /// <summary>The environment variable name.</summary>
    public required string Name { get; init; }

    /// <summary>A short human readable label.</summary>
    public required string Title { get; init; }

    /// <summary>What the setting does.</summary>
    public required string Description { get; init; }

    /// <summary>What Ollama does when nothing sets the variable.</summary>
    public required string DefaultText { get; init; }

    /// <summary>The allowed values, or empty if the setting is free text.</summary>
    public IReadOnlyList<string> Choices { get; init; } = [];

    /// <summary>Whether the value must be a non-negative whole number.</summary>
    public bool IsNumber { get; init; }
}
