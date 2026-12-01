namespace Markwardt.OllamaControlPanel.Tests.Integration;

/// <summary>Tests of <see cref="CommandRunner"/> and <see cref="PreferencesStore"/> with real processes and files.</summary>
public sealed class LocalIoTests
{
    /// <summary>Input reaches the program and both outputs come back.</summary>
    [Fact]
    public async Task CommandRunnerPipesStreams()
    {
        CommandResult result = await new CommandRunner().Run("/bin/sh", ["-c", "cat; echo problem >&2; exit 3"], "hello", TestContext.Current.CancellationToken);

        Assert.Equal((3, "hello", "problem\n"), (result.ExitCode, result.Output, result.Error));
    }

    /// <summary>A missing program is a result, not a crash.</summary>
    [Fact]
    public async Task CommandRunnerReportsMissingProgram()
        => Assert.Equal(127, (await new CommandRunner().Run("no-such-program-ocp", [], cancellation: TestContext.Current.CancellationToken)).ExitCode);

    /// <summary>A program in the working directory or beside the executable never stands in for one on the path.</summary>
    [Fact]
    public async Task CommandRunnerIgnoresPlantedPrograms()
    {
        string name = $"ocp-planted-{Guid.NewGuid():N}";
        string[] planted = [Path.Combine(Environment.CurrentDirectory, name), Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, name)];
        try
        {
            foreach (string path in planted.Where(path => Directory.Exists(Path.GetDirectoryName(path)) && IsWritable(Path.GetDirectoryName(path)!)))
            {
                await File.WriteAllTextAsync(path, "#!/bin/sh\nexit 0\n", TestContext.Current.CancellationToken);
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            Assert.True(File.Exists(planted[0]));
            Assert.Equal(127, (await new CommandRunner().Run(name, [], cancellation: TestContext.Current.CancellationToken)).ExitCode);
        }
        finally
        {
            foreach (string path in planted.Where(File.Exists))
            {
                File.Delete(path);
            }
        }
    }

    private bool IsWritable(string directory)
        => !directory.StartsWith("/usr/", StringComparison.Ordinal);

    /// <summary>Cancelling stops the program.</summary>
    [Fact]
    public async Task CommandRunnerCancels()
    {
        using CancellationTokenSource cancellation = new(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new CommandRunner().Run("sleep", ["30"], cancellation: cancellation.Token));
    }

    /// <summary>Preferences survive a restart, and a damaged file falls back to the defaults.</summary>
    [Fact]
    public async Task PreferencesRoundTrip()
    {
        string directory = Directory.CreateTempSubdirectory("ocp-prefs-").FullName;
        string path = Path.Combine(directory, "nested", "preferences.json");
        await new PreferencesStore(path).Save(new() { ServerUrl = "box:1", ServiceName = "other" }, TestContext.Current.CancellationToken);

        PreferencesStore reloaded = new(path);
        await reloaded.Load(TestContext.Current.CancellationToken);
        Assert.Equal(new Preferences { ServerUrl = "box:1", ServiceName = "other" }, reloaded.Current);

        await File.WriteAllTextAsync(path, """{"ServiceName":null}""", TestContext.Current.CancellationToken);
        await reloaded.Load(TestContext.Current.CancellationToken);
        Assert.Equal(new Preferences(), reloaded.Current);
        Directory.Delete(directory, true);
    }
}
