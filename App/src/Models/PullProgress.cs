namespace Markwardt.OllamaControlPanel.Models;

/// <summary>One progress update while downloading a model.</summary>
internal sealed record PullProgress
{
    /// <summary>What the server is doing.</summary>
    public string Status { get; init; } = string.Empty;

    /// <summary>The size in bytes of the layer being downloaded.</summary>
    public long Total { get; init; }

    /// <summary>The bytes of the layer downloaded so far.</summary>
    public long Completed { get; init; }

    /// <summary>The failure reported by the server, if any.</summary>
    public string? Error { get; init; }

    /// <summary>The percentage of the current layer, or <see langword="null"/> if unknown.</summary>
    [JsonIgnore]
    public double? Percent => Total > 0 ? Math.Clamp(100.0 * Completed / Total, 0, 100) : null;

    /// <summary>A readable description of the update.</summary>
    [JsonIgnore]
    public string Description => Total > 0 ? $"{Status}: {ByteSize.Format(Completed)} of {ByteSize.Format(Total)}" : Status;
}
