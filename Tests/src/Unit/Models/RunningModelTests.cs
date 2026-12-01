namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="RunningModel"/>.</summary>
public sealed class RunningModelTests
{
    /// <summary>The processor split follows how much of the model is held in GPU memory.</summary>
    /// <param name="size">The total memory used.</param>
    /// <param name="vram">The part in GPU memory.</param>
    /// <param name="expected">The text.</param>
    [Theory]
    [InlineData(1000, 0, "100% CPU")]
    [InlineData(1000, 1000, "100% GPU")]
    [InlineData(1000, 2000, "100% GPU")]
    [InlineData(1000, 750, "25% CPU / 75% GPU")]
    [InlineData(3, 1, "67% CPU / 33% GPU")]
    public void DescribesProcessorSplit(long size, long vram, string expected)
        => Assert.Equal(expected, new RunningModel { Name = "a", Size = size, SizeVram = vram }.ProcessorText);

    /// <summary>The unload time is described relative to now, and a far future time means never.</summary>
    /// <param name="seconds">Seconds from now until the model expires.</param>
    /// <param name="expected">The text.</param>
    [Theory]
    [InlineData(-5, "now")]
    [InlineData(0, "now")]
    [InlineData(42, "in 42s")]
    [InlineData(150, "in 2m 30s")]
    [InlineData(3_900, "in 1h 5m")]
    [InlineData(400L * 24 * 3600, "never")]
    public void DescribesExpiry(long seconds, string expected)
    {
        DateTimeOffset now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        RunningModel model = new() { Name = "a", ExpiresAt = now.AddSeconds(seconds) };

        Assert.Equal(expected, model.DescribeExpiry(now));
    }
}
