namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="CommandResult"/>.</summary>
public sealed class CommandResultTests
{
    /// <summary>Only exit code zero is a success.</summary>
    /// <param name="exitCode">The exit code.</param>
    /// <param name="expected">Whether it counts as success.</param>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(127, false)]
    public void SuccessMeansExitCodeZero(int exitCode, bool expected)
        => Assert.Equal(expected, new CommandResult { ExitCode = exitCode }.IsSuccess);

    /// <summary>The explanation prefers the error stream, then the output, then the exit code.</summary>
    [Fact]
    public void FailureTextPrefersMostSpecificSource()
    {
        Assert.Equal("denied", new CommandResult { ExitCode = 1, Error = " denied \n", Output = "out" }.FailureText);
        Assert.Equal("out", new CommandResult { ExitCode = 1, Error = "  ", Output = "out\n" }.FailureText);
        Assert.Equal("Exit code 3.", new CommandResult { ExitCode = 3 }.FailureText);
    }
}
