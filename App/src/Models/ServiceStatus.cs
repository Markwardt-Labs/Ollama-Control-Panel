namespace Markwardt.OllamaControlPanel.Models;

/// <summary>A snapshot of the systemd unit that runs Ollama.</summary>
internal sealed record ServiceStatus
{
    /// <summary>Whether systemd loaded the unit file, such as <c>loaded</c> or <c>not-found</c>.</summary>
    public required string LoadState { get; init; }

    /// <summary>The high level state, such as <c>active</c>, <c>inactive</c> or <c>failed</c>.</summary>
    public required string ActiveState { get; init; }

    /// <summary>The detailed state, such as <c>running</c> or <c>auto-restart</c>.</summary>
    public string SubState { get; init; } = string.Empty;

    /// <summary>The boot enablement state, such as <c>enabled</c> or <c>disabled</c>.</summary>
    public string UnitFileState { get; init; } = string.Empty;

    /// <summary>The path of the main unit file.</summary>
    public string FragmentPath { get; init; } = string.Empty;

    /// <summary>The account the service runs as; empty means root.</summary>
    public string User { get; init; } = string.Empty;

    /// <summary>The capabilities the service keeps although it does not run as root.</summary>
    public string AmbientCapabilities { get; init; } = string.Empty;

    /// <summary>The drop-in files systemd currently applies, in the order it applies them.</summary>
    public IReadOnlyList<string> DropInPaths { get; init; } = [];

    /// <summary>Whether the unit exists.</summary>
    public bool IsInstalled => LoadState is not ("not-found" or "");

    /// <summary>Whether the service is up or on its way up, and can therefore be stopped.</summary>
    public bool IsRunning => ActiveState is "active" or "activating" or "reloading";

    /// <summary>Whether the service starts at boot.</summary>
    public bool IsEnabled => UnitFileState.StartsWith("enabled", StringComparison.Ordinal);
}
