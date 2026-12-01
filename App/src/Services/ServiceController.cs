namespace Markwardt.OllamaControlPanel.Services;

/// <summary>Queries and controls the systemd service that runs Ollama.</summary>
internal interface IServiceController
{
    /// <summary>Reads the current state of the service.</summary>
    /// <param name="cancellation">Cancels the query.</param>
    /// <returns>The state.</returns>
    /// <exception cref="InvalidOperationException">systemd could not be queried.</exception>
    Task<ServiceStatus> GetStatus(CancellationToken cancellation = default);

    /// <summary>Changes the state of the service as root.</summary>
    /// <param name="action">The change to make.</param>
    /// <param name="cancellation">Cancels the change.</param>
    /// <returns>The outcome of the command.</returns>
    Task<CommandResult> Execute(ServiceAction action, CancellationToken cancellation = default);

    /// <summary>Reads the most recent journal entries of the service.</summary>
    /// <param name="lines">The number of entries.</param>
    /// <param name="cancellation">Cancels the read.</param>
    /// <returns>The log text.</returns>
    /// <exception cref="InvalidOperationException">The journal could not be read.</exception>
    Task<string> ReadLogs(int lines, CancellationToken cancellation = default);
}

/// <inheritdoc cref="IServiceController"/>
/// <param name="commands">Runs read-only queries.</param>
/// <param name="privileged">Runs state changes.</param>
/// <param name="preferences">Supplies the service name.</param>
internal sealed class ServiceController(ICommandRunner commands, IPrivilegedRunner privileged, IPreferencesStore preferences) : IServiceController
{
    private string Unit => UnitName.Normalize(preferences.Current.ServiceName);

    /// <inheritdoc />
    public async Task<ServiceStatus> GetStatus(CancellationToken cancellation = default)
    {
        CommandResult result = await commands.Run(
            "systemctl",
            ["show", Unit, "--property=LoadState,ActiveState,SubState,UnitFileState,FragmentPath,DropInPaths,User,AmbientCapabilities"],
            cancellation: cancellation);
        if (!result.IsSuccess)
        {
            throw new InvalidOperationException($"Could not query systemd: {result.FailureText}");
        }

        Dictionary<string, string> values = result.Output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('=', 2))
            .Where(parts => parts.Length == 2)
            .ToDictionary(parts => parts[0], parts => parts[1].Trim());

        return new()
        {
            LoadState = values.GetValueOrDefault("LoadState", string.Empty),
            ActiveState = values.GetValueOrDefault("ActiveState", string.Empty),
            SubState = values.GetValueOrDefault("SubState", string.Empty),
            UnitFileState = values.GetValueOrDefault("UnitFileState", string.Empty),
            FragmentPath = values.GetValueOrDefault("FragmentPath", string.Empty),
            User = values.GetValueOrDefault("User", string.Empty),
            AmbientCapabilities = values.GetValueOrDefault("AmbientCapabilities", string.Empty),
            DropInPaths = values.GetValueOrDefault("DropInPaths", string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries),
        };
    }

    /// <inheritdoc />
    public async Task<CommandResult> Execute(ServiceAction action, CancellationToken cancellation = default)
    {
        string verb = action switch
        {
            ServiceAction.Start => "start",
            ServiceAction.Stop => "stop",
            ServiceAction.Restart => "restart",
            ServiceAction.Enable => "enable",
            ServiceAction.Disable => "disable",
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
        // An absolute path, because pkexec would otherwise pick the program from this user's PATH to run it as root.
        return await privileged.Run("/bin/systemctl", [verb, Unit], cancellation: cancellation);
    }

    /// <inheritdoc />
    public async Task<string> ReadLogs(int lines, CancellationToken cancellation = default)
    {
        CommandResult result = await commands.Run(
            "journalctl",
            ["--unit", Unit, "--lines", lines.ToString(CultureInfo.InvariantCulture), "--no-pager", "--output", "short-iso"],
            cancellation: cancellation);
        if (!result.IsSuccess)
        {
            throw new InvalidOperationException($"Could not read the journal: {result.FailureText}");
        }

        // journalctl exits successfully but only explains on stderr when the user may not see system entries.
        return string.IsNullOrWhiteSpace(result.Error) ? result.Output : $"{result.Error.TrimEnd()}\n\n{result.Output}";
    }
}
