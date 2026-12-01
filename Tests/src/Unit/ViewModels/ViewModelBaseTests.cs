namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="ViewModelBase"/>.</summary>
public sealed class ViewModelBaseTests
{
    private readonly Mock<IStatusReporter> status = new();

    private Probe Create()
        => new(status.Object);

    /// <summary>Work that completes reports nothing and says so.</summary>
    [Fact]
    public async Task GuardReturnsTrueWhenWorkCompletes()
    {
        bool completed = await Create().Run(() => Task.CompletedTask);

        Assert.True(completed);
        status.VerifyNoOtherCalls();
    }

    /// <summary>The failures the application expects are shown to the user instead of thrown.</summary>
    [Fact]
    public async Task GuardReportsExpectedFailures()
    {
        Exception[] expected =
        [
            new OllamaException("server said no"),
            new HttpRequestException("connection refused"),
            new InvalidOperationException("bad state"),
            new IOException("disk"),
            new UnauthorizedAccessException("denied"),
            new JsonException("not json"),
        ];

        foreach (Exception exception in expected)
        {
            Assert.False(await Create().Run(() => throw exception));
            status.Verify(reporter => reporter.ReportError(exception.Message));
        }
    }

    /// <summary>Cancelling is not an error.</summary>
    [Fact]
    public async Task GuardReportsCancellationAsAMessage()
    {
        bool completed = await Create().Run(() => throw new OperationCanceledException());

        Assert.False(completed);
        status.Verify(reporter => reporter.Report("Cancelled."));
        status.Verify(reporter => reporter.ReportError(It.IsAny<string>()), Times.Never());
    }

    /// <summary>A failure nobody expects is a bug and is not hidden.</summary>
    [Fact]
    public async Task GuardLetsUnexpectedFailuresThrough()
        => await Assert.ThrowsAsync<ArgumentException>(() => Create().Run(() => throw new ArgumentException("bug")));

    /// <summary>Exposes the protected failure handling of <see cref="ViewModelBase"/>.</summary>
    /// <param name="reporter">Receives the messages.</param>
    private sealed class Probe(IStatusReporter reporter) : ViewModelBase(reporter)
    {
        /// <summary>Runs work as a user requested operation.</summary>
        /// <param name="work">The operation.</param>
        /// <returns>Whether it completed.</returns>
        public Task<bool> Run(Func<Task> work)
            => Guard(work);
    }
}
