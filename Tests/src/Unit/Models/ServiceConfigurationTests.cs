namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="ServiceConfiguration"/>.</summary>
public sealed class ServiceConfigurationTests
{
    private SourcedValue Value(string value)
        => new() { Value = value, Source = "/d/x.conf" };

    /// <summary>A later file wins over the managed drop-in, which wins over earlier files.</summary>
    [Fact]
    public void EffectiveFollowsApplicationOrder()
    {
        ServiceConfiguration configuration = new()
        {
            ManagedPath = "/m.conf",
            Inherited = new Dictionary<string, SourcedValue> { ["A"] = Value("early"), ["B"] = Value("early"), ["C"] = Value("early") },
            Overrides = new Dictionary<string, string> { ["A"] = "own", ["B"] = "own" },
            Shadowing = new Dictionary<string, SourcedValue> { ["A"] = Value("late") },
        };

        Assert.Equal("late", configuration.Effective("A"));
        Assert.Equal("own", configuration.Effective("B"));
        Assert.Equal("early", configuration.Effective("C"));
        Assert.Null(configuration.Effective("D"));
    }

    /// <summary>The source is reported by file name.</summary>
    [Fact]
    public void SourceNameIsTheFileName()
        => Assert.Equal("x.conf", Value("v").SourceName);
}
