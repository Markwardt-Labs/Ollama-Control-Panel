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
        => CreateFor("ollama", string.Empty, dropIns);

    private ConfigurationStore CreateFor(string user, string capabilities, params string[] dropIns)
    {
        string fragment = WriteUnit("ollama.service", "[Service]\nExecStart=/bin/true\nEnvironment=\"PATH=/usr/bin\"\n");
        services.Setup(controller => controller.GetStatus(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ServiceStatus { LoadState = "loaded", ActiveState = "active", FragmentPath = fragment, DropInPaths = dropIns, User = user, AmbientCapabilities = capabilities });

        // Runs the command for real, as the current user, with the stand-in systemctl first on the path.
        CommandRunner commands = new();
        Mock<IPrivilegedRunner> privileged = new();
        privileged.Setup(runner => runner.Run(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns((string file, IReadOnlyList<string> arguments, string? input, CancellationToken cancellation)
                => commands.Run("/usr/bin/env", [$"PATH={root}:/usr/bin:/bin", file, .. arguments], input, cancellation));
        return new(services.Object, privileged.Object, preferences.Object, new SettingsValidator(new SettingCatalog()), root, Path.Combine(root, "port-start"));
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

    /// <summary>Files that load other files, or remove variables, cannot be evaluated and are flagged.</summary>
    [Fact]
    public async Task ReadWarnsAboutWhatItCannotEvaluate()
    {
        string first = WriteUnit("ollama.service.d/a.conf", "[Service]\nUnsetEnvironment=OLLAMA_DEBUG\n");
        string second = WriteUnit("ollama.service.d/b.conf", "[Service]\nEnvironmentFile=/etc/ollama.env\n");

        ServiceConfiguration configuration = await Create(first, second).Read(TestContext.Current.CancellationToken);

        Assert.Equal(2, configuration.Warnings.Count);
        Assert.Contains(configuration.Warnings, warning => warning.Contains("UnsetEnvironment=OLLAMA_DEBUG"));
        Assert.Contains(configuration.Warnings, warning => warning.Contains("/etc/ollama.env"));
    }

    /// <summary>An empty assignment clears what earlier files set, as systemd does.</summary>
    [Fact]
    public async Task ReadHonorsAnEmptyEnvironmentAssignment()
    {
        string first = WriteUnit("ollama.service.d/a.conf", "[Service]\nEnvironment=\"A=1\" \"B=2\"\n");
        string second = WriteUnit("ollama.service.d/b.conf", "[Service]\nEnvironment=\nEnvironment=\"B=3\"\n");

        ServiceConfiguration configuration = await Create(first, second).Read(TestContext.Current.CancellationToken);

        Assert.False(configuration.Inherited.ContainsKey("A"));
        Assert.Equal("3", configuration.Inherited["B"].Value);
    }

    /// <summary>A service that is not installed cannot be configured, and the reason is given.</summary>
    [Fact]
    public async Task ReadRefusesAServiceThatIsNotInstalled()
    {
        ConfigurationStore store = Create();
        services.Setup(controller => controller.GetStatus(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ServiceStatus { LoadState = "not-found", ActiveState = "inactive" });

        ServiceConfiguration configuration = await store.Read(TestContext.Current.CancellationToken);

        Assert.False(configuration.CanApply);
        Assert.Contains("is not installed", Assert.Single(configuration.Warnings));
    }

    /// <summary>A unit file that cannot be read is flagged instead of silently treated as empty.</summary>
    [Fact]
    public async Task ReadFlagsAnUnreadableFile()
    {
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "Root can read any file.");
        string locked = WriteUnit("ollama.service.d/a.conf", "[Service]\nEnvironment=A=1\n");
        File.SetUnixFileMode(locked, UnixFileMode.None);

        ServiceConfiguration configuration = await Create(locked).Read(TestContext.Current.CancellationToken);

        Assert.Contains("Could not read", Assert.Single(configuration.Warnings));
        Assert.False(configuration.Inherited.ContainsKey("A"));
    }

    /// <summary>A kernel setting that cannot be read or understood falls back to the usual first unprivileged port.</summary>
    [Fact]
    public async Task ReadFallsBackWhenPortSettingIsUnreadable()
    {
        WriteUnit("port-start", "not a number");

        ServiceConfiguration configuration = await Create().Read(TestContext.Current.CancellationToken);

        Assert.Equal(1024, configuration.FirstUnprivilegedPort);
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

    /// <summary>Even a caller that skips the editors cannot write settings that would not work.</summary>
    [Fact]
    public async Task ApplyRefusesSettingsThatWouldNotWork()
    {
        string limits = WriteUnit("ollama.service.d/limits.conf", "[Service]\nEnvironment=OLLAMA_FLASH_ATTENTION=0\n");
        ConfigurationStore store = Create(limits);

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.Apply([new() { Name = "OLLAMA_KV_CACHE_TYPE", Value = "q8_0" }], true, TestContext.Current.CancellationToken));

        Assert.Contains("set by limits.conf", exception.Message);
        Assert.False(File.Exists(Managed));
        Assert.False(File.Exists(CallLog));
    }

    /// <summary>Which ports the service can use depends on its account, its capabilities and the kernel.</summary>
    /// <param name="user">The service account.</param>
    /// <param name="capabilities">The ambient capabilities.</param>
    /// <param name="kernelStart">The kernel setting, or <see langword="null"/> if unreadable.</param>
    /// <param name="expected">The first port the service can use.</param>
    [Theory]
    [InlineData("ollama", "", "1024\n", 1024)]
    [InlineData("ollama", "", "80\n", 80)]
    [InlineData("ollama", "", null, 1024)]
    [InlineData("ollama", "cap_chown cap_net_bind_service", "1024", 0)]
    [InlineData("", "", "1024", 0)]
    [InlineData("root", "", "1024", 0)]
    public async Task ReadFindsUsablePorts(string user, string capabilities, string? kernelStart, int expected)
    {
        if (kernelStart is not null)
        {
            WriteUnit("port-start", kernelStart);
        }

        ServiceConfiguration configuration = await CreateFor(user, capabilities).Read(TestContext.Current.CancellationToken);

        Assert.Equal(expected, configuration.FirstUnprivilegedPort);
    }

    /// <summary>Duplicate names are refused because only one could take effect.</summary>
    [Fact]
    public void RenderRejectsDuplicates()
        => Assert.Throws<InvalidOperationException>(() => Create().Render([new() { Name = "A", Value = "1" }, new() { Name = "A", Value = "2" }]));
}
