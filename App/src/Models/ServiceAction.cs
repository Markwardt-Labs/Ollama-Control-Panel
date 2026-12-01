namespace Markwardt.OllamaControlPanel.Models;

/// <summary>A state change that can be requested from the service manager.</summary>
internal enum ServiceAction
{
    /// <summary>Starts the service.</summary>
    Start,

    /// <summary>Stops the service.</summary>
    Stop,

    /// <summary>Restarts the service.</summary>
    Restart,

    /// <summary>Starts the service automatically at boot.</summary>
    Enable,

    /// <summary>No longer starts the service at boot.</summary>
    Disable,
}
