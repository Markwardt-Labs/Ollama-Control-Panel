namespace Markwardt.OllamaControlPanel.Models;

/// <summary>A model currently loaded into memory.</summary>
internal sealed record RunningModel
{
    /// <summary>The model name including its tag.</summary>
    public required string Name { get; init; }

    /// <summary>The total memory used in bytes.</summary>
    public long Size { get; init; }

    /// <summary>The part of <see cref="Size"/> held in GPU memory.</summary>
    public long SizeVram { get; init; }

    /// <summary>When the model will be unloaded if it stays idle.</summary>
    public DateTimeOffset ExpiresAt { get; init; }

    /// <summary>The context length the model was loaded with, if reported.</summary>
    public long? ContextLength { get; init; }

    /// <summary>The memory used as readable text.</summary>
    [JsonIgnore]
    public string SizeText => ByteSize.Format(Size);

    /// <summary>How the model is split between processor and GPU.</summary>
    [JsonIgnore]
    public string ProcessorText
    {
        get
        {
            if (SizeVram <= 0)
            {
                return "100% CPU";
            }

            if (SizeVram >= Size)
            {
                return "100% GPU";
            }

            long gpu = (long)Math.Round(100.0 * SizeVram / Size);
            return $"{100 - gpu}% CPU / {gpu}% GPU";
        }
    }

    /// <summary>Describes when the model will be unloaded.</summary>
    /// <param name="now">The current time.</param>
    /// <returns>The readable time remaining.</returns>
    public string DescribeExpiry(DateTimeOffset now)
    {
        TimeSpan remaining = ExpiresAt - now;

        // Ollama reports "keep loaded forever" as a time centuries away.
        if (remaining > TimeSpan.FromDays(365))
        {
            return "never";
        }

        if (remaining <= TimeSpan.Zero)
        {
            return "now";
        }

        return remaining.TotalHours >= 1 ? $"in {(int)remaining.TotalHours}h {remaining.Minutes}m"
            : remaining.TotalMinutes >= 1 ? $"in {remaining.Minutes}m {remaining.Seconds}s"
            : $"in {remaining.Seconds}s";
    }
}
