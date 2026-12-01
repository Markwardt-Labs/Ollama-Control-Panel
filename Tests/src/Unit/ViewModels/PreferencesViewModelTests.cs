namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="PreferencesViewModel"/>.</summary>
public sealed class PreferencesViewModelTests
{
    private readonly Mock<IPreferencesStore> store = new();
    private readonly Mock<IStatusReporter> status = new();

    private PreferencesViewModel Create()
    {
        store.SetupGet(preferences => preferences.Current).Returns(new Preferences { ServerUrl = "box:1234", ServiceName = "other" });
        return new(store.Object, status.Object);
    }

    /// <summary>The editors start with the saved values.</summary>
    [Fact]
    public void ShowFillsTheEditors()
    {
        PreferencesViewModel preferences = Create();

        preferences.Show();

        Assert.Equal(("box:1234", "other"), (preferences.ServerUrl, preferences.ServiceName));
    }

    /// <summary>Valid values are trimmed, saved and announced.</summary>
    [Fact]
    public async Task SaveStoresTrimmedValues()
    {
        PreferencesViewModel preferences = Create();
        int saved = 0;
        preferences.Saved += (_, _) => saved++;
        preferences.ServerUrl = "  http://box:1234  ";
        preferences.ServiceName = " ollama ";

        await preferences.SaveCommand.ExecuteAsync(null);

        store.Verify(settings => settings.Save(new Preferences { ServerUrl = "http://box:1234", ServiceName = "ollama" }, It.IsAny<CancellationToken>()));
        Assert.Equal(1, saved);
        status.Verify(reporter => reporter.Report("Preferences saved."));
    }

    /// <summary>An empty address is allowed and means: ask the service.</summary>
    [Fact]
    public async Task EmptyAddressIsAllowed()
    {
        PreferencesViewModel preferences = Create();
        preferences.ServerUrl = "";
        preferences.ServiceName = "ollama";

        await preferences.SaveCommand.ExecuteAsync(null);

        store.Verify(settings => settings.Save(It.Is<Preferences>(saved => saved.ServerUrl.Length == 0), It.IsAny<CancellationToken>()));
    }

    /// <summary>Values that could not work are refused, nothing is saved and nobody is told it was.</summary>
    /// <param name="url">The address typed.</param>
    /// <param name="service">The service name typed.</param>
    [Theory]
    [InlineData("ftp://box", "ollama")]
    [InlineData("box:notaport", "ollama")]
    [InlineData("", "--now")]
    [InlineData("", "")]
    public async Task InvalidValuesAreRefused(string url, string service)
    {
        PreferencesViewModel preferences = Create();
        int saved = 0;
        preferences.Saved += (_, _) => saved++;
        preferences.ServerUrl = url;
        preferences.ServiceName = service;

        await preferences.SaveCommand.ExecuteAsync(null);

        store.Verify(settings => settings.Save(It.IsAny<Preferences>(), It.IsAny<CancellationToken>()), Times.Never());
        Assert.Equal(0, saved);
        status.Verify(reporter => reporter.ReportError(It.IsAny<string>()));
    }

    /// <summary>A file that cannot be written is reported rather than lost silently.</summary>
    [Fact]
    public async Task WriteFailureIsReported()
    {
        PreferencesViewModel preferences = Create();
        preferences.ServiceName = "ollama";
        store.Setup(settings => settings.Save(It.IsAny<Preferences>(), It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("read-only file system"));

        await preferences.SaveCommand.ExecuteAsync(null);

        status.Verify(reporter => reporter.ReportError("read-only file system"));
    }
}
