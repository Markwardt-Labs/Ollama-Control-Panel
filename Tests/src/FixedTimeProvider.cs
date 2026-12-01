namespace Markwardt.OllamaControlPanel.Tests;

/// <summary>A clock that always reports the same moment.</summary>
/// <param name="now">The moment to report.</param>
internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow()
        => now;
}
