namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="ByteSize"/>.</summary>
public sealed class ByteSizeTests
{
    /// <summary>Sizes use decimal units with one decimal place, as the Ollama command line does.</summary>
    /// <param name="bytes">The byte count.</param>
    /// <param name="expected">The text.</param>
    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(999, "999 B")]
    [InlineData(1_000, "1.0 KB")]
    [InlineData(1_500_000, "1.5 MB")]
    [InlineData(2_019_393_189, "2.0 GB")]
    [InlineData(18_731_025_644, "18.7 GB")]
    public void FormatsDecimalUnits(long bytes, string expected)
        => Assert.Equal(expected, ByteSize.Format(bytes));
}
