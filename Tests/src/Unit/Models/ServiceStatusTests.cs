namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="ServiceStatus"/>.</summary>
public sealed class ServiceStatusTests
{
    /// <summary>A unit counts as installed unless systemd could not find it.</summary>
    /// <param name="loadState">The load state.</param>
    /// <param name="expected">Whether the unit exists.</param>
    [Theory]
    [InlineData("loaded", true)]
    [InlineData("masked", true)]
    [InlineData("not-found", false)]
    [InlineData("", false)]
    public void InstalledUnlessNotFound(string loadState, bool expected)
        => Assert.Equal(expected, new ServiceStatus { LoadState = loadState, ActiveState = "inactive" }.IsInstalled);

    /// <summary>A service on its way up counts as running, so it can be stopped.</summary>
    /// <param name="activeState">The active state.</param>
    /// <param name="expected">Whether it counts as running.</param>
    [Theory]
    [InlineData("active", true)]
    [InlineData("activating", true)]
    [InlineData("reloading", true)]
    [InlineData("inactive", false)]
    [InlineData("failed", false)]
    [InlineData("deactivating", false)]
    public void RunningWhileUpOrComingUp(string activeState, bool expected)
        => Assert.Equal(expected, new ServiceStatus { LoadState = "loaded", ActiveState = activeState }.IsRunning);

    /// <summary>Enablement counts every enabled variant and nothing else.</summary>
    /// <param name="state">The unit file state.</param>
    /// <param name="expected">Whether the service starts at boot.</param>
    [Theory]
    [InlineData("enabled", true)]
    [InlineData("enabled-runtime", true)]
    [InlineData("disabled", false)]
    [InlineData("static", false)]
    public void EnabledMeansStartsAtBoot(string state, bool expected)
        => Assert.Equal(expected, new ServiceStatus { LoadState = "loaded", ActiveState = "active", UnitFileState = state }.IsEnabled);
}
