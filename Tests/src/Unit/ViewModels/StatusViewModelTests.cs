namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="StatusViewModel"/>.</summary>
public sealed class StatusViewModelTests
{
    /// <summary>The bar starts ready, shows progress calmly and marks failures until the next message.</summary>
    [Fact]
    public void MessagesSetTheirKind()
    {
        StatusViewModel status = new();
        Assert.Equal(("Ready.", false), (status.Message, status.IsError));

        status.ReportError("Apply failed.");
        Assert.Equal(("Apply failed.", true), (status.Message, status.IsError));

        status.Report("Loaded a:1.");
        Assert.Equal(("Loaded a:1.", false), (status.Message, status.IsError));
    }

    /// <summary>The view is told when the message changes.</summary>
    [Fact]
    public void RaisesChangeNotifications()
    {
        StatusViewModel status = new();
        List<string?> changed = [];
        status.PropertyChanged += (_, change) => changed.Add(change.PropertyName);

        status.ReportError("x");

        Assert.Contains(nameof(StatusViewModel.Message), changed);
        Assert.Contains(nameof(StatusViewModel.IsError), changed);
    }
}
