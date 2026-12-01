namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="OllamaModel"/>.</summary>
public sealed class OllamaModelTests
{
    /// <summary>A model that can only embed is loaded differently from one that can complete.</summary>
    /// <param name="capabilities">The capabilities, comma separated.</param>
    /// <param name="expected">Whether the model only embeds.</param>
    [Theory]
    [InlineData("embedding", true)]
    [InlineData("embedding,completion", false)]
    [InlineData("completion,tools", false)]
    [InlineData("", false)]
    public void RecognizesEmbeddingOnlyModels(string capabilities, bool expected)
    {
        OllamaModel model = new() { Name = "a", Capabilities = capabilities.Length == 0 ? [] : capabilities.Split(',') };

        Assert.Equal(expected, model.IsEmbeddingOnly);
    }

    /// <summary>The summary skips what the server did not report.</summary>
    [Fact]
    public void SummarySkipsMissingParts()
    {
        OllamaModel full = new() { Name = "a", Details = new() { Family = "llama", ParameterSize = "3B", QuantizationLevel = "Q4" }, Capabilities = ["completion", "tools"] };
        OllamaModel bare = new() { Name = "b" };

        Assert.Equal("llama  |  3B  |  Q4  |  completion, tools", full.Summary);
        Assert.Equal(string.Empty, bare.Summary);
    }

    /// <summary>The size on disk is shown in readable units.</summary>
    [Fact]
    public void ShowsSizeOnDisk()
        => Assert.Equal("2.0 GB", new OllamaModel { Name = "a", Size = 2_000_000_000 }.SizeText);
}
