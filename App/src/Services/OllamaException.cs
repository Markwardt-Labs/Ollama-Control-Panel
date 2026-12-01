namespace Markwardt.OllamaControlPanel.Services;

/// <summary>A failure reported by the Ollama server.</summary>
/// <param name="message">What the server reported.</param>
internal sealed class OllamaException(string message) : Exception(message);
