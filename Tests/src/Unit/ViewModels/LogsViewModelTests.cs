namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="LogsViewModel"/>.</summary>
public sealed class LogsViewModelTests
{
    private readonly Mock<IServiceController> services = new();
    private readonly Mock<IStatusReporter> status = new();

    /// <summary>The journal is read with the chosen number of lines.</summary>
    [Fact]
    public async Task RefreshShowsTheJournal()
    {
        services.Setup(controller => controller.ReadLogs(200, It.IsAny<CancellationToken>())).ReturnsAsync("line 1\nline 2");
        LogsViewModel logs = new(services.Object, status.Object);

        await logs.Refresh();

        Assert.Equal("line 1\nline 2", logs.Text);
        Assert.Equal(200, logs.Lines);
        Assert.True(logs.AutoRefresh);
        Assert.Contains(2000, logs.LineChoices);
    }

    /// <summary>A journal that cannot be read is explained where the text would be, without interrupting with an error.</summary>
    [Fact]
    public async Task RefreshExplainsFailureInPlace()
    {
        services.Setup(controller => controller.ReadLogs(It.IsAny<int>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("Could not read the journal: denied"));
        LogsViewModel logs = new(services.Object, status.Object);

        await logs.Refresh();

        Assert.Equal("Could not read the journal: denied", logs.Text);
        status.VerifyNoOtherCalls();
    }

    /// <summary>Choosing another number of lines reads the journal again with it.</summary>
    [Fact]
    public async Task ChangingLinesRefreshes()
    {
        TaskCompletionSource read = new();
        services.Setup(controller => controller.ReadLogs(500, It.IsAny<CancellationToken>())).Returns(async () =>
        {
            read.SetResult();
            return "more";
        });
        LogsViewModel logs = new(services.Object, status.Object) { Lines = 500 };

        await read.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        services.Verify(controller => controller.ReadLogs(500, It.IsAny<CancellationToken>()));
    }
}
