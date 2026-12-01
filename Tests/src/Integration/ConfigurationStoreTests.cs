namespace Markwardt.OllamaControlPanel.Tests.Integration;

/// <summary>
/// Tests of <see cref="ConfigurationStore"/> with real files and the real apply script, in a temporary directory and
/// with a stand-in <c>systemctl</c>. Nothing here is privileged or touches the machine's services.
/// </summary>
public sealed class ConfigurationStoreTests : IDisposable
{
    /// <summary>Initializes a new instance of the <see cref="ConfigurationStoreTests"/> class.</summary>
    public ConfigurationStoreTests()
    {
        preferences.SetupGet(store => store.Current).Returns(new Preferences());
        string systemctl = Path.Combine(root, "systemctl");
        File.WriteAllText(systemctl, $"#!/bin/sh\necho \"$@\" >> '{CallLog}'\n");
        File.SetUnixFileMode(systemctl, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private readonly string root = Directory.CreateTempSubdirectory("ocp-test-").FullName;
    private readonly Mock<IServiceController> services = new();
    private readonly Mock<IPreferencesStore> preferences = new();

    private string CallLog => Path.Combine(root, "calls.log");

    private string DropIns => Path.Combine(root, "ollama.service.d");

    private string Managed => Path.Combine(DropIns, "zz-ollama-control-panel.conf");

    /// <inheritdoc />
    public void Dispose()
        => Directory.Delete(root, true);

    private string WriteUnit(string relative, string content)
    {
        string path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private ConfigurationStore Create(params string[] dropIns)
    {
        string fragment = WriteUnit("ollama.service", "[Service]\nExecStart=/bin/true\nEnvironment=\"PATH=/usr/bin\"\n");
        services.Setup(controller => controller.GetStatus(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ServiceStatus { LoadState = "loaded", ActiveState = "active", FragmentPath = fragment, DropInPaths = dropIns });

        // Runs the command for real, as the current user, with the stand-in systemctl first on the path.
        CommandRunner commands = new();
        Mock<IPrivilegedRunner> privileged = new();
        privileged.Setup(runner => runner.Run(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns((string file, IReadOnlyList<string> arguments, string? input, CancellationToken cancellation)
                => commands.Run("/usr/bin/env", [$"PATH={root}:/usr/bin:/bin", file, .. arguments], input, cancellation));
        return new(services.Object, privileged.Object, preferences.Object, root);
    }

    /// <summary>Values are attributed to the files before and after the managed drop-in.</summary>
    [Fact]
    public async Task ReadSplitsByApplicationOrder()
    {
        string limits = WriteUnit("ollama.service.d/limits.conf", "[Service]\nMemoryMax=1G\nEnvironment=\"OLLAMA_KEEP_ALIVE=2m\"\n");
        string late = WriteUnit("ollama.service.d/zzz-late.conf", "[Service]\nEnvironment=OLLAMA_DEBUG=1\nEnvironmentFile=/etc/x\n");
        WriteUnit("ollama.service.d/zz-ollama-control-panel.conf", "[Service]\nEnvironment=\"OLLAMA_KEEP_ALIVE=1h\"\n");

        ServiceConfiguration configuration = await Create(limits, Managed, late).Read(TestContext.Current.CancellationToken);

        Assert.Equal("2m", configuration.Inherited["OLLAMA_KEEP_ALIVE"].Value);
        Assert.Equal("limits.conf", configuration.Inherited["OLLAMA_KEEP_ALIVE"].SourceName);
        Assert.Equal("/usr/bin", configuration.Inherited["PATH"].Value);
        Assert.Equal("1h", configuration.Effective("OLLAMA_KEEP_ALIVE"));
        Assert.Equal("1", configuration.Shadowing["OLLAMA_DEBUG"].Value);
        Assert.Contains("loads /etc/x", Assert.Single(configuration.Warnings));
        Assert.True(configuration.CanApply);
    }

    /// <summary>The script writes the drop-in, keeps a backup, reloads systemd and restarts only when asked.</summary>
    [Fact]
    public async Task ApplyWritesBacksUpAndReloads()
    {
        string limits = WriteUnit("ollama.service.d/limits.conf", "[Service]\nMemoryMax=1G\n");
        ConfigurationStore store = Create(limits);
        EnvironmentVariable first = new() { Name = "A", Value = "$(touch pwned) `x` \"q\" 100%" };

        CommandResult result = await store.Apply([first], true, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.FailureText);
        Assert.Equal(store.Render([first]), await File.ReadAllTextAsync(Managed, TestContext.Current.CancellationToken));
        Assert.Equal(first.Value, (await store.Read(TestContext.Current.CancellationToken)).Overrides["A"]);
        Assert.Equal(["daemon-reload", "try-restart ollama.service"], await File.ReadAllLinesAsync(CallLog, TestContext.Current.CancellationToken));
        Assert.Equal("[Service]\nMemoryMax=1G\n", await File.ReadAllTextAsync(limits, TestContext.Current.CancellationToken));
        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead,
            File.GetUnixFileMode(Managed));

        File.Delete(CallLog);
        await store.Apply([new() { Name = "A", Value = "2" }], false, TestContext.Current.CancellationToken);

        Assert.Contains("pwned", await File.ReadAllTextAsync($"{Managed}.bak", TestContext.Current.CancellationToken));
        Assert.Equal(["daemon-reload"], await File.ReadAllLinesAsync(CallLog, TestContext.Current.CancellationToken));
        Assert.False(File.Exists($"{Managed}.tmp"));
    }

    /// <summary>With nothing to override the drop-in is removed.</summary>
    [Fact]
    public async Task ApplyNothingRemovesDropIn()
    {
        WriteUnit("ollama.service.d/zz-ollama-control-panel.conf", "[Service]\nEnvironment=A=1\n");

        CommandResult result = await Create().Apply([], false, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.FailureText);
        Assert.False(File.Exists(Managed));
    }

    /// <summary>Hand added directives in the managed file block Apply instead of being lost.</summary>
    [Fact]
    public async Task ApplyRefusesToDiscardForeignContent()
    {
        string content = "[Service]\nEnvironment=A=1\nMemoryMax=2G\n";
        WriteUnit("ollama.service.d/zz-ollama-control-panel.conf", content);
        ConfigurationStore store = Create(Managed);

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.Apply([], false, TestContext.Current.CancellationToken));

        Assert.Equal(content, await File.ReadAllTextAsync(Managed, TestContext.Current.CancellationToken));
    }

    /// <summary>Duplicate names are refused because only one could take effect.</summary>
    [Fact]
    public void RenderRejectsDuplicates()
        => Assert.Throws<InvalidOperationException>(() => Create().Render([new() { Name = "A", Value = "1" }, new() { Name = "A", Value = "2" }]));
}
