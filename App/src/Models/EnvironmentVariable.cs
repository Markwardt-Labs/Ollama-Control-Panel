namespace Markwardt.OllamaControlPanel.Models;

/// <summary>An environment variable assignment.</summary>
internal sealed record EnvironmentVariable
{
    /// <summary>The variable name.</summary>
    public required string Name { get; init; }

    /// <summary>The variable value.</summary>
    public required string Value { get; init; }
}
