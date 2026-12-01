namespace Markwardt.OllamaControlPanel.Models;

/// <summary>This application's own settings.</summary>
internal sealed record Preferences
{
    /// <summary>The Ollama API address, or empty to derive it from the service configuration.</summary>
    public string ServerUrl { get; init; } = string.Empty;

    /// <summary>The name of the systemd unit that runs Ollama.</summary>
    public string ServiceName { get; init; } = "ollama";
}
