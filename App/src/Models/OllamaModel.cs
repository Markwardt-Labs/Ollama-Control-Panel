namespace Markwardt.OllamaControlPanel.Models;

/// <summary>A model installed on the Ollama server.</summary>
internal sealed record OllamaModel
{
    /// <summary>The model name including its tag.</summary>
    public required string Name { get; init; }

    /// <summary>The size on disk in bytes.</summary>
    public long Size { get; init; }

    /// <summary>The content digest.</summary>
    public string Digest { get; init; } = string.Empty;

    /// <summary>When the model was last changed.</summary>
    public DateTimeOffset ModifiedAt { get; init; }

    /// <summary>Descriptive facts about the model.</summary>
    public ModelDetails? Details { get; init; }

    /// <summary>What the model can do, such as <c>completion</c> or <c>embedding</c>.</summary>
    public IReadOnlyList<string> Capabilities { get; init; } = [];

    /// <summary>Whether the model only produces embeddings, which changes how it is loaded.</summary>
    [JsonIgnore]
    public bool IsEmbeddingOnly => Capabilities.Contains("embedding") && !Capabilities.Contains("completion");

    /// <summary>The size on disk as readable text.</summary>
    [JsonIgnore]
    public string SizeText => ByteSize.Format(Size);

    /// <summary>A one line description of the model.</summary>
    [JsonIgnore]
    public string Summary
        => string.Join(
            "  |  ",
            new[] { Details?.Family, Details?.ParameterSize, Details?.QuantizationLevel, string.Join(", ", Capabilities) }
                .Where(part => !string.IsNullOrEmpty(part)));
}
