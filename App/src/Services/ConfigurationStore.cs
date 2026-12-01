namespace Markwardt.OllamaControlPanel.Services;

/// <summary>Reads the environment of the Ollama service and rewrites the drop-in this application owns.</summary>
internal interface IConfigurationStore
{
    /// <summary>Reads every unit file of the service.</summary>
    /// <param name="cancellation">Cancels the read.</param>
    /// <returns>The configuration.</returns>
    Task<ServiceConfiguration> Read(CancellationToken cancellation = default);

    /// <summary>Builds the text of the managed drop-in.</summary>
    /// <param name="overrides">The variables to set.</param>
    /// <returns>The text, which is empty when there is nothing to set.</returns>
    /// <exception cref="InvalidOperationException">A variable is invalid or listed twice.</exception>
    string Render(IReadOnlyList<EnvironmentVariable> overrides);

    /// <summary>Replaces the managed drop-in as root and makes systemd reload it.</summary>
    /// <param name="overrides">The variables to set; none removes the drop-in.</param>
    /// <param name="restart">Whether to restart the service if it is running.</param>
    /// <param name="cancellation">Cancels the change.</param>
    /// <returns>The outcome of the command.</returns>
    /// <exception cref="InvalidOperationException">
    /// A variable is invalid, the settings would not work, or the drop-in has content that would be lost.
    /// </exception>
    Task<CommandResult> Apply(IReadOnlyList<EnvironmentVariable> overrides, bool restart, CancellationToken cancellation = default);
}

/// <inheritdoc cref="IConfigurationStore"/>
/// <param name="services">Supplies the unit files systemd applies.</param>
/// <param name="privileged">Writes the drop-in.</param>
/// <param name="preferences">Supplies the service name.</param>
/// <param name="validator">Refuses settings that would not work.</param>
/// <param name="systemdDirectory">The directory holding local unit configuration.</param>
/// <param name="unprivilegedPortPath">The kernel file naming the lowest port open to ordinary users.</param>
internal sealed class ConfigurationStore(
    IServiceController services,
    IPrivilegedRunner privileged,
    IPreferencesStore preferences,
    ISettingsValidator validator,
    string systemdDirectory,
    string unprivilegedPortPath = "/proc/sys/net/ipv4/ip_unprivileged_port_start") : IConfigurationStore
{
    // Drop-ins apply in file name order, so this prefix makes the managed one win over the usual override.conf.
    private readonly string managedFileName = "zz-ollama-control-panel.conf";

    // This runs as root. It is a fixed text: everything variable arrives as an argument or on standard input.
    private readonly string applyScript = """
        set -eu
        umask 022
        target=$1
        unit=$2
        restart=$3
        mkdir -p -- "$(dirname -- "$target")"
        cat > "$target.tmp"
        if [ -f "$target" ]; then cp -p -- "$target" "$target.bak"; fi
        if [ -s "$target.tmp" ]; then mv -f -- "$target.tmp" "$target"; else rm -f -- "$target.tmp" "$target"; fi
        systemctl daemon-reload
        if [ "$restart" = yes ]; then systemctl try-restart "$unit"; fi
        """;

    private string Unit => UnitName.Normalize(preferences.Current.ServiceName);

    private string ManagedPath => Path.Combine(systemdDirectory, $"{Unit}.d", managedFileName);

    /// <inheritdoc />
    public async Task<ServiceConfiguration> Read(CancellationToken cancellation = default)
    {
        ServiceStatus status = await services.GetStatus(cancellation);
        string managedPath = ManagedPath;
        List<string> warnings = [];
        Dictionary<string, SourcedValue> inherited = [];
        Dictionary<string, SourcedValue> shadowing = [];

        string[] others = [.. status.DropInPaths.Where(path => path != managedPath)];

        // The managed file may be absent from DropInPaths (not written or not yet reloaded), so its place comes from its name.
        string[] before = [.. others.Where(path => string.CompareOrdinal(Path.GetFileName(path), managedFileName) < 0)];
        string[] after = [.. others.Except(before)];

        foreach (string path in before.Prepend(status.FragmentPath).Where(path => path.Length > 0))
        {
            Merge(inherited, await ReadUnitFile(path, warnings, cancellation), path, warnings);
        }

        foreach (string path in after)
        {
            Merge(shadowing, await ReadUnitFile(path, warnings, cancellation), path, warnings);
        }

        Dictionary<string, SourcedValue> own = [];
        bool canApply = status.IsInstalled;
        if (!status.IsInstalled)
        {
            warnings.Add($"The service {Unit} is not installed, so its settings cannot be changed.");
        }

        if (File.Exists(managedPath))
        {
            string? content = await ReadUnitFile(managedPath, warnings, cancellation);
            if (content is null || SystemdUnit.Parse(content).Any(IsForeign))
            {
                canApply = false;
                warnings.Add($"{managedPath} is unreadable or has directives this application did not write. Move them to another drop-in to enable Apply.");
            }

            Merge(own, content, managedPath, warnings);
        }

        return new()
        {
            ManagedPath = managedPath,
            Overrides = own.ToDictionary(pair => pair.Key, pair => pair.Value.Value),
            Inherited = inherited,
            Shadowing = shadowing,
            Warnings = warnings,
            CanApply = canApply,
            FirstUnprivilegedPort = await FindFirstUnprivilegedPort(status, cancellation),
        };
    }

    /// <inheritdoc />
    public string Render(IReadOnlyList<EnvironmentVariable> overrides)
    {
        if (overrides.GroupBy(variable => variable.Name).FirstOrDefault(group => group.Count() > 1) is { } duplicate)
        {
            throw new InvalidOperationException($"{duplicate.Key} is set more than once.");
        }

        if (overrides.Count == 0)
        {
            return string.Empty;
        }

        StringBuilder text = new("# Managed by Ollama Control Panel. Changes made here are replaced on the next Apply.\n[Service]\n");
        foreach (EnvironmentVariable variable in overrides)
        {
            text.Append(SystemdUnit.FormatEnvironment(variable)).Append('\n');
        }

        return text.ToString();
    }

    /// <inheritdoc />
    public async Task<CommandResult> Apply(IReadOnlyList<EnvironmentVariable> overrides, bool restart, CancellationToken cancellation = default)
    {
        string content = Render(overrides);
        ServiceConfiguration current = await Read(cancellation);
        if (!current.CanApply)
        {
            throw new InvalidOperationException(string.Join(' ', current.Warnings));
        }

        // Checked against a fresh read, in case another unit file changed since the settings were shown.
        string[] blocking = [.. validator.Validate(overrides, current).Where(problem => problem.IsBlocking).Select(problem => problem.Message)];
        if (blocking.Length > 0)
        {
            throw new InvalidOperationException(string.Join('\n', blocking));
        }

        return await privileged.Run(
            "/bin/sh",
            ["-c", applyScript, "ollama-control-panel", current.ManagedPath, Unit, restart ? "yes" : "no"],
            content,
            cancellation);
    }

    private async Task<int> FindFirstUnprivilegedPort(ServiceStatus status, CancellationToken cancellation = default)
    {
        if (status.User is "" or "root" or "0" || status.AmbientCapabilities.Contains("cap_net_bind_service", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        try
        {
            string text = await File.ReadAllTextAsync(unprivilegedPortPath, cancellation);
            return int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int port) ? port : 1024;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return 1024;
        }
    }

    private bool IsForeign(UnitDirective directive)
        => directive.Section != "Service" || directive.Key != "Environment" || directive.Value.Length == 0;

    private async Task<string?> ReadUnitFile(string path, List<string> warnings, CancellationToken cancellation = default)
    {
        try
        {
            return await File.ReadAllTextAsync(path, cancellation);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            warnings.Add($"Could not read {path}: {exception.Message}");
            return null;
        }
    }

    private void Merge(Dictionary<string, SourcedValue> values, string? content, string path, List<string> warnings)
    {
        foreach (UnitDirective directive in SystemdUnit.Parse(content ?? string.Empty).Where(directive => directive.Section == "Service"))
        {
            if (directive.Key == "EnvironmentFile" && directive.Value.Length > 0)
            {
                warnings.Add($"{path} loads {directive.Value}; variables in that file win over the settings here and are not shown.");
            }
            else if (directive.Key == "UnsetEnvironment" && directive.Value.Length > 0)
            {
                warnings.Add($"{path} removes variables with UnsetEnvironment={directive.Value}.");
            }
            else if (directive.Key == "Environment")
            {
                if (directive.Value.Length == 0)
                {
                    values.Clear();
                }

                foreach (string[] parts in SystemdUnit.SplitWords(directive.Value).Select(word => word.Split('=', 2)).Where(parts => parts.Length == 2))
                {
                    values[parts[0]] = new() { Value = parts[1], Source = path };
                }
            }
        }
    }
}
