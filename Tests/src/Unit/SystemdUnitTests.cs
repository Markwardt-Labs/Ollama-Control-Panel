namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="SystemdUnit"/>.</summary>
public sealed class SystemdUnitTests
{
    /// <summary>Comments, sections and continuation lines are understood.</summary>
    [Fact]
    public void ParsesDirectives()
    {
        IReadOnlyList<UnitDirective> directives = SystemdUnit.Parse("# c\n[Unit]\nDescription=x\n[Service]\n; c\nEnvironment=A=1 \\\n# inside\n  B=2\nEnvironment=\n");

        Assert.Equal(3, directives.Count);
        Assert.Equal(["A=1", "B=2"], SystemdUnit.SplitWords(directives[1].Value));
        Assert.Equal("Service", directives[2].Section);
        Assert.Empty(directives[2].Value);
    }

    /// <summary>Quoting styles that appear in hand written files are unquoted.</summary>
    [Fact]
    public void SplitsQuotedWords()
        => Assert.Equal(["A=two words", "B=single quoted", "C=mid quote", "D=100%"], SystemdUnit.SplitWords("\"A=two words\" 'B=single quoted' C=\"mid quote\"  D=100%%"));

    /// <summary>Whatever is written is read back unchanged.</summary>
    /// <param name="value">A value with characters that need escaping.</param>
    [Theory]
    [InlineData("plain")]
    [InlineData("with spaces")]
    [InlineData("quote\"and'apostrophe")]
    [InlineData("back\\slash\\")]
    [InlineData("100% %h $HOME ; # =")]
    [InlineData("tab\there")]
    [InlineData("")]
    public void FormatRoundTrips(string value)
    {
        string line = SystemdUnit.FormatEnvironment(new() { Name = "A", Value = value });

        UnitDirective directive = Assert.Single(SystemdUnit.Parse($"[Service]\n{line}\n"));

        Assert.Equal($"A={value}", Assert.Single(SystemdUnit.SplitWords(directive.Value)));
    }

    /// <summary>Nothing that could add lines to a root owned unit file is accepted.</summary>
    /// <param name="name">The variable name.</param>
    /// <param name="value">The variable value.</param>
    [Theory]
    [InlineData("A", "x\nExecStart=/bin/evil")]
    [InlineData("A", "x\r")]
    [InlineData("A\nB", "x")]
    [InlineData("1A", "x")]
    [InlineData("A=B", "x")]
    [InlineData("", "x")]
    public void RejectsUnsafeVariables(string name, string value)
        => Assert.Throws<InvalidOperationException>(() => SystemdUnit.FormatEnvironment(new() { Name = name, Value = value }));
}
