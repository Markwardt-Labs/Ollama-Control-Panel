namespace Markwardt.OllamaControlPanel.Models;

/// <summary>Formats byte counts for display.</summary>
internal static class ByteSize
{
    /// <summary>Formats a byte count using decimal units, matching the Ollama command line.</summary>
    /// <param name="bytes">The byte count.</param>
    /// <returns>The readable size.</returns>
    public static string Format(long bytes)
        => bytes >= 1_000_000_000 ? string.Create(CultureInfo.InvariantCulture, $"{bytes / 1e9:0.0} GB")
            : bytes >= 1_000_000 ? string.Create(CultureInfo.InvariantCulture, $"{bytes / 1e6:0.0} MB")
            : bytes >= 1_000 ? string.Create(CultureInfo.InvariantCulture, $"{bytes / 1e3:0.0} KB")
            : $"{bytes} B";
}
