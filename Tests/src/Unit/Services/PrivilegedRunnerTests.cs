namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="PrivilegedRunner"/>.</summary>
public sealed class PrivilegedRunnerTests
{
    private readonly Mock<ICommandRunner> commands = new();

    private void Answer(CommandResult result)
        => commands
            .Setup(runner => runner.Run(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(result);

    /// <summary>Unprivileged processes elevate through pkexec, passing input along.</summary>
    [Fact]
    public async Task ElevatesThroughPkexec()
    {
        Answer(new() { ExitCode = 0 });

        await new PrivilegedRunner(commands.Object, false).Run("/bin/systemctl", ["stop", "x"], "input", TestContext.Current.CancellationToken);

        commands.Verify(runner => runner.Run("pkexec", new[] { "/bin/systemctl", "stop", "x" }, "input", It.IsAny<CancellationToken>()));
    }

    /// <summary>A dismissed or denied prompt is explained in plain words.</summary>
    [Fact]
    public async Task ExplainsDismissedPrompt()
    {
        Answer(new() { ExitCode = 126 });

        CommandResult result = await new PrivilegedRunner(commands.Object, false).Run("systemctl", ["stop", "x"], cancellation: TestContext.Current.CancellationToken);

        Assert.Equal("Authorization was dismissed or denied.", result.FailureText);
    }

    /// <summary>A missing pkexec or authentication agent is explained and keeps the original detail.</summary>
    [Fact]
    public async Task ExplainsMissingAuthenticationAgent()
    {
        Answer(new() { ExitCode = 127, Error = "Error getting authority" });

        CommandResult result = await new PrivilegedRunner(commands.Object, false).Run("systemctl", ["stop", "x"], cancellation: TestContext.Current.CancellationToken);

        Assert.Contains("polkit authentication agent", result.FailureText);
        Assert.Contains("Error getting authority", result.FailureText);
    }

    /// <summary>The command's own failure passes through untouched.</summary>
    [Fact]
    public async Task PassesOtherFailuresThrough()
    {
        Answer(new() { ExitCode = 5, Error = "Unit not loaded." });

        CommandResult result = await new PrivilegedRunner(commands.Object, false).Run("systemctl", ["stop", "x"], cancellation: TestContext.Current.CancellationToken);

        Assert.Equal((5, "Unit not loaded."), (result.ExitCode, result.Error));
    }

    /// <summary>A root process runs commands directly.</summary>
    [Fact]
    public async Task RunsDirectlyAsRoot()
    {
        Answer(new() { ExitCode = 0 });

        await new PrivilegedRunner(commands.Object, true).Run("systemctl", ["stop", "x"], cancellation: TestContext.Current.CancellationToken);

        commands.Verify(runner => runner.Run("systemctl", new[] { "stop", "x" }, null, It.IsAny<CancellationToken>()));
    }
}
