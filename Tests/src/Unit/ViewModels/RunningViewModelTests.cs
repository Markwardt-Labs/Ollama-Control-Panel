namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="RunningViewModel"/> and <see cref="RunningModelViewModel"/>.</summary>
public sealed class RunningViewModelTests
{
    private readonly Mock<IOllamaClient> client = new();
    private readonly Mock<IStatusReporter> status = new();
    private readonly DateTimeOffset now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private RunningViewModel Create()
        => new(client.Object, new FixedTimeProvider(now), status.Object);

    private void Loaded(IReadOnlyList<RunningModel> models)
        => client.Setup(api => api.ListRunning(It.IsAny<CancellationToken>())).ReturnsAsync(models);

    /// <summary>Rows show memory, processor split, context and when the model unloads.</summary>
    [Fact]
    public async Task RowsDescribeTheModel()
    {
        RunningViewModel running = Create();
        Loaded([new() { Name = "a:1", Size = 3_100_000_000, SizeVram = 2_000_000_000, ContextLength = 16384, ExpiresAt = now.AddMinutes(10) }]);

        await running.Refresh(TestContext.Current.CancellationToken);

        RunningModelViewModel row = Assert.Single(running.Models);
        Assert.Equal("3.1 GB  |  35% CPU / 65% GPU  |  context 16384", row.Summary);
        Assert.Equal("Unloads: in 10m 0s", row.ExpiryText);
        Assert.False(running.IsEmpty);
    }

    /// <summary>Rows are updated in place so the list does not flicker, and removed once unloaded.</summary>
    [Fact]
    public async Task RowsAreReusedAndRemoved()
    {
        RunningViewModel running = Create();
        Loaded([new() { Name = "a", Size = 10 }, new() { Name = "b", Size = 10 }]);
        await running.Refresh(TestContext.Current.CancellationToken);
        RunningModelViewModel first = running.Models[0];

        Loaded([new() { Name = "a", Size = 20 }]);
        await running.Refresh(TestContext.Current.CancellationToken);

        Assert.Same(first, Assert.Single(running.Models));
        Assert.Contains("20 B", first.Summary);
    }

    /// <summary>If the server cannot be asked the list empties quietly, since polling would otherwise nag.</summary>
    [Fact]
    public async Task EmptiesQuietlyWhenServerFails()
    {
        RunningViewModel running = Create();
        Loaded([new() { Name = "a" }]);
        await running.Refresh(TestContext.Current.CancellationToken);
        client.Setup(api => api.ListRunning(It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("down"));

        await running.Refresh(TestContext.Current.CancellationToken);

        Assert.True(running.IsEmpty);
        status.VerifyNoOtherCalls();
    }

    /// <summary>The list can be emptied on demand.</summary>
    [Fact]
    public async Task ClearEmptiesTheList()
    {
        RunningViewModel running = Create();
        Loaded([new() { Name = "a" }]);
        await running.Refresh(TestContext.Current.CancellationToken);

        running.Clear();

        Assert.Empty(running.Models);
        Assert.True(running.IsEmpty);
    }

    /// <summary>Unloading a row asks the server and then reads the list again.</summary>
    [Fact]
    public async Task UnloadAsksTheServerAndRefreshes()
    {
        RunningViewModel running = Create();
        Loaded([new() { Name = "a" }]);
        await running.Refresh(TestContext.Current.CancellationToken);
        RunningModelViewModel row = running.Models[0];
        Loaded([]);

        await running.UnloadCommand.ExecuteAsync(row);

        client.Verify(api => api.Unload("a", It.IsAny<CancellationToken>()));
        Assert.True(running.IsEmpty);
        status.Verify(reporter => reporter.Report("Unload of a requested."));
    }

    /// <summary>Unloading everything asks for each model.</summary>
    [Fact]
    public async Task UnloadAllAsksForEveryModel()
    {
        RunningViewModel running = Create();
        Loaded([new() { Name = "a" }, new() { Name = "b" }]);
        await running.Refresh(TestContext.Current.CancellationToken);

        await running.UnloadAllCommand.ExecuteAsync(null);

        client.Verify(api => api.Unload("a", It.IsAny<CancellationToken>()));
        client.Verify(api => api.Unload("b", It.IsAny<CancellationToken>()));
        status.Verify(reporter => reporter.Report("Unload of all models requested."));
    }

    /// <summary>A server error while unloading is shown to the user.</summary>
    [Fact]
    public async Task UnloadFailureIsReported()
    {
        RunningViewModel running = Create();
        Loaded([new() { Name = "a" }]);
        await running.Refresh(TestContext.Current.CancellationToken);
        client.Setup(api => api.Unload("a", It.IsAny<CancellationToken>())).ThrowsAsync(new OllamaException("busy"));

        await running.UnloadCommand.ExecuteAsync(running.Models[0]);

        status.Verify(reporter => reporter.ReportError("busy"));
    }
}
