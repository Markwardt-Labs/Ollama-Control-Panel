namespace Markwardt.OllamaControlPanel.Models;

/// <summary>The environment of the Ollama service, split by who sets each variable.</summary>
internal sealed record ServiceConfiguration
{
    /// <summary>The full path of the drop-in this application manages.</summary>
    public required string ManagedPath { get; init; }

    /// <summary>The variables set by the managed drop-in.</summary>
    public IReadOnlyDictionary<string, string> Overrides { get; init; } = new Dictionary<string, string>();

    /// <summary>The variables that apply when the managed drop-in does not set them.</summary>
    public IReadOnlyDictionary<string, SourcedValue> Inherited { get; init; } = new Dictionary<string, SourcedValue>();

    /// <summary>The variables set by files applied after the managed drop-in, which therefore win over it.</summary>
    public IReadOnlyDictionary<string, SourcedValue> Shadowing { get; init; } = new Dictionary<string, SourcedValue>();

    /// <summary>Problems that affect how trustworthy or editable the configuration is.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Whether the managed drop-in can be rewritten without losing anything.</summary>
    public bool CanApply { get; init; } = true;

    /// <summary>The lowest port the service can listen on; 0 means any.</summary>
    public int FirstUnprivilegedPort { get; init; }

    /// <summary>Gets the value the unit files give a variable.</summary>
    /// <param name="name">The variable name.</param>
    /// <returns>The effective value, or <see langword="null"/> if no unit file sets it.</returns>
    public string? Effective(string name)
        => Shadowing.TryGetValue(name, out SourcedValue? later) ? later.Value
            : Overrides.TryGetValue(name, out string? own) ? own
            : Inherited.TryGetValue(name, out SourcedValue? earlier) ? earlier.Value
            : null;
}
