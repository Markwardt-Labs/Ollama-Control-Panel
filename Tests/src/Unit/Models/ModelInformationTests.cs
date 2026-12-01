namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="ModelInformation"/>.</summary>
public sealed class ModelInformationTests
{
    /// <summary>Each reported part gets a heading, and missing parts are left out.</summary>
    [Fact]
    public void DescribeListsReportedParts()
    {
        ModelInformation information = new() { Parameters = "temperature 1\n", Modelfile = "FROM x\n" };

        Assert.Equal("== Parameters ==\ntemperature 1\n\n== Modelfile ==\nFROM x", information.Describe());
    }

    /// <summary>A model with no details says so.</summary>
    [Fact]
    public void DescribeSaysWhenThereIsNothing()
        => Assert.Equal("No details reported.", new ModelInformation { Parameters = "  " }.Describe());
}
