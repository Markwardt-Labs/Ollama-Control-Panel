namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="PullProgress"/>.</summary>
public sealed class PullProgressTests
{
    /// <summary>The percentage is unknown without a size and never leaves the range.</summary>
    [Fact]
    public void PercentIsUnknownWithoutTotalAndClamped()
    {
        Assert.Null(new PullProgress { Status = "pulling manifest" }.Percent);
        Assert.Equal(50, new PullProgress { Total = 200, Completed = 100 }.Percent);
        Assert.Equal(100, new PullProgress { Total = 100, Completed = 150 }.Percent);
        Assert.Equal(0, new PullProgress { Total = 100, Completed = -5 }.Percent);
    }

    /// <summary>The description adds the sizes only when they are known.</summary>
    [Fact]
    public void DescriptionShowsSizesWhenKnown()
    {
        Assert.Equal("verifying", new PullProgress { Status = "verifying" }.Description);
        Assert.Equal("pulling abc: 500.0 MB of 1.0 GB", new PullProgress { Status = "pulling abc", Total = 1_000_000_000, Completed = 500_000_000 }.Description);
    }
}
