namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="ModelsViewModel"/>.</summary>
public sealed class ModelsViewModelTests
{
    private readonly Mock<IOllamaClient> client = new();
    private readonly Mock<IDialogService> dialogs = new();
    private readonly Mock<IStatusReporter> status = new();

    private ModelsViewModel Create(params string[] installed)
    {
        client.Setup(api => api.Show(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ModelInformation());
        client.Setup(api => api.ListModels(It.IsAny<CancellationToken>())).ReturnsAsync([.. installed.Select(name => new OllamaModel { Name = name })]);
        client.Setup(api => api.ListRunning(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        return new(client.Object, dialogs.Object, new(client.Object, TimeProvider.System, status.Object), status.Object);
    }

    private void Answer(bool confirmed)
        => dialogs.Setup(dialog => dialog.Confirm(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(confirmed);

    private async IAsyncEnumerable<PullProgress> Stream(params PullProgress[] items)
    {
        foreach (PullProgress item in items)
        {
            await Task.Yield();
            yield return item;
        }
    }

    private async IAsyncEnumerable<PullProgress> Fail(string message)
    {
        await Task.Yield();
        yield return new PullProgress { Status = "pulling" };
        throw new OllamaException(message);
    }

    /// <summary>The list is sorted without regard to case and keeps the selected model.</summary>
    [Fact]
    public async Task RefreshSortsAndKeepsSelection()
    {
        ModelsViewModel models = Create("b", "A", "c");
        models.SelectedModel = new() { Name = "b" };

        await models.Refresh();

        Assert.Equal(["A", "b", "c"], models.Models.Select(model => model.Name));
        Assert.Equal("b", models.SelectedModel?.Name);
    }

    /// <summary>A model that is gone is no longer selected.</summary>
    [Fact]
    public async Task RefreshDropsSelectionOfRemovedModel()
    {
        ModelsViewModel models = Create("a");
        models.SelectedModel = new() { Name = "gone" };

        await models.Refresh();

        Assert.Null(models.SelectedModel);
    }

    /// <summary>If the server cannot be asked, the user is told and the list is kept.</summary>
    [Fact]
    public async Task RefreshFailureIsReported()
    {
        ModelsViewModel models = Create("a");
        await models.Refresh();
        client.Setup(api => api.ListModels(It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("refused"));

        await models.Refresh();

        Assert.Single(models.Models);
        status.Verify(reporter => reporter.ReportError("refused"));
    }

    /// <summary>The selected model's parameters and Modelfile are shown, or why they could not be read.</summary>
    [Fact]
    public async Task SelectionShowsDetails()
    {
        ModelsViewModel models = Create();
        client.Setup(api => api.Show("a", It.IsAny<CancellationToken>())).ReturnsAsync(new ModelInformation { Parameters = "temperature 1" });
        client.Setup(api => api.Show("b", It.IsAny<CancellationToken>())).ThrowsAsync(new OllamaException("model 'b' not found"));

        models.SelectedModel = new() { Name = "a" };
        await models.RefreshDetails();
        Assert.Equal("== Parameters ==\ntemperature 1", models.Details);

        models.SelectedModel = new() { Name = "b" };
        await models.RefreshDetails();
        Assert.Equal("model 'b' not found", models.Details);

        models.SelectedModel = null;
        await models.RefreshDetails();
        Assert.Equal(string.Empty, models.Details);
    }

    /// <summary>An answer for a model that is no longer selected is not shown.</summary>
    [Fact]
    public async Task LateDetailsOfAnotherModelAreIgnored()
    {
        ModelsViewModel models = Create();
        TaskCompletionSource<ModelInformation> slow = new();
        client.Setup(api => api.Show("slow", It.IsAny<CancellationToken>())).Returns(slow.Task);
        client.Setup(api => api.Show("fast", It.IsAny<CancellationToken>())).ReturnsAsync(new ModelInformation { Parameters = "fast one" });

        models.SelectedModel = new() { Name = "slow" };
        models.SelectedModel = new() { Name = "fast" };
        await models.RefreshDetails();
        slow.SetResult(new ModelInformation { Parameters = "slow one" });
        await Task.Delay(100, TestContext.Current.CancellationToken);

        Assert.Contains("fast one", models.Details);
    }

    /// <summary>Loading passes the keep alive and context length and then refreshes what is loaded.</summary>
    [Fact]
    public async Task LoadPassesOptionsAndRefreshesLoadedList()
    {
        ModelsViewModel models = Create();
        models.SelectedModel = new() { Name = "a:1" };
        models.KeepAlive = "10m";
        models.ContextLength = " 2048 ";

        await models.LoadCommand.ExecuteAsync(null);

        client.Verify(api => api.Load(It.Is<OllamaModel>(model => model.Name == "a:1"), "10m", 2048, It.IsAny<CancellationToken>()));
        client.Verify(api => api.ListRunning(It.IsAny<CancellationToken>()));
        status.Verify(reporter => reporter.Report("Loaded a:1."));
    }

    /// <summary>A blank context length leaves the choice to the server.</summary>
    [Fact]
    public async Task LoadWithoutContextLengthLeavesItToTheServer()
    {
        ModelsViewModel models = Create();
        models.SelectedModel = new() { Name = "a:1" };

        await models.LoadCommand.ExecuteAsync(null);

        client.Verify(api => api.Load(It.IsAny<OllamaModel>(), string.Empty, null, It.IsAny<CancellationToken>()));
    }

    /// <summary>A context length that is not a positive number never reaches the server.</summary>
    /// <param name="text">What was typed.</param>
    [Theory]
    [InlineData("lots")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("1.5")]
    public async Task LoadRejectsBadContextLength(string text)
    {
        ModelsViewModel models = Create();
        models.SelectedModel = new() { Name = "a:1" };
        models.ContextLength = text;

        await models.LoadCommand.ExecuteAsync(null);

        client.Verify(api => api.Load(It.IsAny<OllamaModel>(), It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never());
        status.Verify(reporter => reporter.ReportError("The context length must be a positive whole number."));
    }

    /// <summary>A refusal by the server is shown.</summary>
    [Fact]
    public async Task LoadFailureIsReported()
    {
        ModelsViewModel models = Create();
        models.SelectedModel = new() { Name = "a:1" };
        client.Setup(api => api.Load(It.IsAny<OllamaModel>(), It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>())).ThrowsAsync(new OllamaException("model requires more system memory"));

        await models.LoadCommand.ExecuteAsync(null);

        status.Verify(reporter => reporter.ReportError("model requires more system memory"));
    }

    /// <summary>A slow load can be cancelled, and that is reported as a choice rather than an error.</summary>
    [Fact]
    public async Task LoadCanBeCancelled()
    {
        ModelsViewModel models = Create();
        models.SelectedModel = new() { Name = "a:1" };
        TaskCompletionSource started = new();
        client.Setup(api => api.Load(It.IsAny<OllamaModel>(), It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .Returns(async (OllamaModel _, string _, int? _, CancellationToken cancellation) =>
            {
                started.SetResult();
                await Task.Delay(Timeout.Infinite, cancellation);
            });

        Task load = models.LoadCommand.ExecuteAsync(null);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        models.LoadCancelCommand.Execute(null);
        await load;

        status.Verify(reporter => reporter.Report("Cancelled."));
        Assert.False(models.LoadCommand.IsRunning);
    }

    /// <summary>Unloading asks the server and refreshes what is loaded.</summary>
    [Fact]
    public async Task UnloadAsksTheServer()
    {
        ModelsViewModel models = Create();
        models.SelectedModel = new() { Name = "a:1" };

        await models.UnloadCommand.ExecuteAsync(null);

        client.Verify(api => api.Unload("a:1", It.IsAny<CancellationToken>()));
        client.Verify(api => api.ListRunning(It.IsAny<CancellationToken>()));
        status.Verify(reporter => reporter.Report("Unload of a:1 requested."));
    }

    /// <summary>Nothing is deleted unless the user confirms.</summary>
    /// <param name="confirmed">The user's answer.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteRequiresConfirmation(bool confirmed)
    {
        ModelsViewModel models = Create();
        models.SelectedModel = new() { Name = "a:1" };
        Answer(confirmed);

        await models.DeleteCommand.ExecuteAsync(null);

        client.Verify(api => api.Delete("a:1", It.IsAny<CancellationToken>()), confirmed ? Times.Once() : Times.Never());
        status.Verify(reporter => reporter.Report("Deleted a:1."), confirmed ? Times.Once() : Times.Never());
    }

    /// <summary>A failed delete is reported and the list is not changed.</summary>
    [Fact]
    public async Task DeleteFailureIsReported()
    {
        ModelsViewModel models = Create("a:1");
        await models.Refresh();
        models.SelectedModel = models.Models[0];
        Answer(true);
        client.Setup(api => api.Delete("a:1", It.IsAny<CancellationToken>())).ThrowsAsync(new OllamaException("in use"));

        await models.DeleteCommand.ExecuteAsync(null);

        status.Verify(reporter => reporter.ReportError("in use"));
        client.Verify(api => api.ListModels(It.IsAny<CancellationToken>()), Times.Once());
    }

    /// <summary>The model actions need a selected model, and copying also needs a name.</summary>
    [Fact]
    public void ActionsNeedASelection()
    {
        ModelsViewModel models = Create();
        Assert.False(models.LoadCommand.CanExecute(null) || models.UnloadCommand.CanExecute(null) || models.DeleteCommand.CanExecute(null) || models.CopyCommand.CanExecute(null));

        models.SelectedModel = new() { Name = "a" };
        Assert.True(models.LoadCommand.CanExecute(null) && models.UnloadCommand.CanExecute(null) && models.DeleteCommand.CanExecute(null));
        Assert.False(models.CopyCommand.CanExecute(null));

        models.CopyName = "  ";
        Assert.False(models.CopyCommand.CanExecute(null));
        models.CopyName = "b";
        Assert.True(models.CopyCommand.CanExecute(null));
    }

    /// <summary>A copy is made under the new name, which is then cleared.</summary>
    [Fact]
    public async Task CopyMakesACopy()
    {
        ModelsViewModel models = Create("a:1");
        models.SelectedModel = new() { Name = "a:1" };
        models.CopyName = " b ";

        await models.CopyCommand.ExecuteAsync(null);

        client.Verify(api => api.Copy("a:1", "b", It.IsAny<CancellationToken>()));
        Assert.Equal(string.Empty, models.CopyName);
        status.Verify(reporter => reporter.Report("Copied a:1 to b."));
        dialogs.VerifyNoOtherCalls();
    }

    /// <summary>Copying over an existing model, with or without the default tag, asks first.</summary>
    /// <param name="existing">The model already installed.</param>
    /// <param name="typed">The name typed for the copy.</param>
    /// <param name="confirmed">The user's answer.</param>
    [Theory]
    [InlineData("b", "b", true)]
    [InlineData("b:latest", "b", true)]
    [InlineData("b:latest", "b", false)]
    public async Task CopyOverExistingModelAsksFirst(string existing, string typed, bool confirmed)
    {
        ModelsViewModel models = Create("a:1", existing);
        await models.Refresh();
        models.SelectedModel = models.Models.First(model => model.Name == "a:1");
        models.CopyName = typed;
        Answer(confirmed);

        await models.CopyCommand.ExecuteAsync(null);

        dialogs.Verify(dialog => dialog.Confirm("Replace model", It.IsAny<string>(), It.IsAny<CancellationToken>()));
        client.Verify(api => api.Copy("a:1", typed, It.IsAny<CancellationToken>()), confirmed ? Times.Once() : Times.Never());
    }

    /// <summary>A download shows progress, then refreshes the list.</summary>
    [Fact]
    public async Task PullShowsProgressAndRefreshes()
    {
        ModelsViewModel models = Create("x");
        models.PullName = " x ";
        client.Setup(api => api.Pull("x", It.IsAny<CancellationToken>())).Returns(Stream(
            new PullProgress { Status = "pulling abc", Total = 200, Completed = 100 },
            new PullProgress { Status = "success" }));

        await models.PullCommand.ExecuteAsync(null);

        Assert.Equal("Downloaded x.", models.PullStatus);
        Assert.Equal(50, models.PullPercent);
        status.Verify(reporter => reporter.Report("Downloaded x."));
        Assert.Single(models.Models);
    }

    /// <summary>A failed download says so and does not claim success.</summary>
    [Fact]
    public async Task PullFailureIsReported()
    {
        ModelsViewModel models = Create();
        models.PullName = "x";
        client.Setup(api => api.Pull("x", It.IsAny<CancellationToken>())).Returns(Fail("pull model manifest: file does not exist"));

        await models.PullCommand.ExecuteAsync(null);

        Assert.Equal("Download of x did not finish.", models.PullStatus);
        status.Verify(reporter => reporter.ReportError("pull model manifest: file does not exist"));
        status.Verify(reporter => reporter.Report("Downloaded x."), Times.Never());
    }

    /// <summary>Downloading needs a name.</summary>
    [Fact]
    public void PullNeedsAName()
    {
        ModelsViewModel models = Create();
        Assert.False(models.PullCommand.CanExecute(null));

        models.PullName = "x";

        Assert.True(models.PullCommand.CanExecute(null));
    }
}
