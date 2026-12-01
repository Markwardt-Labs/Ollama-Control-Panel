namespace Markwardt.OllamaControlPanel.Models;

/// <summary>A value together with the unit file that set it.</summary>
internal sealed record SourcedValue
{
    /// <summary>The value.</summary>
    public required string Value { get; init; }

    /// <summary>The full path of the file that set the value.</summary>
    public required string Source { get; init; }

    /// <summary>The file name of <see cref="Source"/>.</summary>
    public string SourceName => Path.GetFileName(Source);
}
