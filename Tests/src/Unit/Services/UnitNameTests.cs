namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="UnitName"/>.</summary>
public sealed class UnitNameTests
{
    /// <summary>The suffix is added once and surrounding white space is ignored.</summary>
    /// <param name="name">The name as entered.</param>
    /// <param name="expected">The unit name.</param>
    [Theory]
    [InlineData("ollama", "ollama.service")]
    [InlineData("ollama.service", "ollama.service")]
    [InlineData("  ollama  ", "ollama.service")]
    [InlineData("my-ollama_2", "my-ollama_2.service")]
    [InlineData("ollama@gpu0", "ollama@gpu0.service")]
    public void NormalizesNames(string name, string expected)
        => Assert.Equal(expected, UnitName.Normalize(name));

    /// <summary>Names that systemctl could read as options or paths are refused.</summary>
    /// <param name="name">The bad name.</param>
    [Theory]
    [InlineData("--force")]
    [InlineData("-x")]
    [InlineData("../x")]
    [InlineData("/etc/passwd")]
    [InlineData("a b")]
    [InlineData("a;b")]
    [InlineData("a\nb")]
    [InlineData("")]
    [InlineData("   ")]
    public void RejectsUnsafeNames(string name)
        => Assert.Throws<InvalidOperationException>(() => UnitName.Normalize(name));
}
