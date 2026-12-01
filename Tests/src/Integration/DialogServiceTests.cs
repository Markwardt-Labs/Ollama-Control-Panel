namespace Markwardt.OllamaControlPanel.Tests.Integration;

/// <summary>Tests of <see cref="DialogService"/> and <see cref="ConfirmDialog"/>, shown headlessly over a window.</summary>
public sealed class DialogServiceTests
{
    private Window Show()
    {
        Window owner = new();
        owner.Show();
        return owner;
    }

    /// <summary>The answer is whichever button the user pressed.</summary>
    /// <param name="button">The button pressed.</param>
    /// <param name="expected">The answer.</param>
    [AvaloniaTheory]
    [InlineData("ConfirmButton", true)]
    [InlineData("CancelButton", false)]
    public async Task ReturnsTheAnswer(string button, bool expected)
    {
        Window owner = Show();
        DialogService service = new(() => owner);

        Task<bool> answer = service.Confirm("Delete model", "Delete a:1?", TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
        ConfirmDialog dialog = Assert.IsType<ConfirmDialog>(Assert.Single(owner.OwnedWindows));
        Assert.Equal("Delete model", dialog.Title);
        Assert.Equal("Delete a:1?", dialog.Message);
        dialog.GetVisualDescendants().OfType<Button>().Single(candidate => candidate.Name == button).RaiseEvent(new(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(expected, await answer);
        owner.Close();
    }

    /// <summary>Cancelling the request closes the question and counts as declining.</summary>
    [AvaloniaFact]
    public async Task CancellationClosesTheQuestion()
    {
        Window owner = Show();
        DialogService service = new(() => owner);
        using CancellationTokenSource cancellation = new();

        Task<bool> answer = service.Confirm("Apply settings", "Write the file?", cancellation.Token);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(owner.OwnedWindows);
        await cancellation.CancelAsync();
        Dispatcher.UIThread.RunJobs();

        Assert.False(await answer);
        Assert.Empty(owner.OwnedWindows);
        owner.Close();
    }
}
