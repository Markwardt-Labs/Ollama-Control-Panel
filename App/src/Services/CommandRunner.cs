namespace Markwardt.OllamaControlPanel.Services;

/// <summary>Runs external commands.</summary>
internal interface ICommandRunner
{
    /// <summary>Runs a command to completion without involving a shell.</summary>
    /// <param name="fileName">A full path, or a program name to look up in <c>PATH</c> only.</param>
    /// <param name="arguments">The arguments, passed to the program verbatim.</param>
    /// <param name="input">Text to write to standard input.</param>
    /// <param name="cancellation">Cancels the command.</param>
    /// <returns>The outcome. A program that cannot be started yields exit code 127.</returns>
    Task<CommandResult> Run(string fileName, IReadOnlyList<string> arguments, string? input = null, CancellationToken cancellation = default);
}

/// <inheritdoc cref="ICommandRunner"/>
internal sealed class CommandRunner : ICommandRunner
{
    /// <inheritdoc />
    public async Task<CommandResult> Run(string fileName, IReadOnlyList<string> arguments, string? input = null, CancellationToken cancellation = default)
    {
        if (Locate(fileName) is not string program)
        {
            return new() { ExitCode = 127, Error = $"Could not run {fileName}: it was not found in PATH." };
        }

        ProcessStartInfo info = new(program)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
        };

        foreach (string argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        Process process;
        try
        {
            process = Process.Start(info) ?? throw new InvalidOperationException($"Could not start {fileName}.");
        }
        catch (Win32Exception exception)
        {
            return new() { ExitCode = 127, Error = $"Could not run {fileName}: {exception.Message}" };
        }

        using (process)
        {
            Task<string> output = process.StandardOutput.ReadToEndAsync(cancellation);
            Task<string> error = process.StandardError.ReadToEndAsync(cancellation);
            try
            {
                await Write(process, input, cancellation);
                await process.WaitForExitAsync(cancellation);
                return new() { ExitCode = process.ExitCode, Output = await output, Error = await error };
            }
            catch (OperationCanceledException)
            {
                Kill(process);
                throw;
            }
        }
    }

    // .NET itself would look beside the executable first, letting a stray download stand in for systemctl or pkexec.
    private string? Locate(string fileName)
        => Path.IsPathFullyQualified(fileName)
            ? fileName
            : (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                .Split(Path.PathSeparator)
                .Where(Path.IsPathFullyQualified)
                .Select(directory => Path.Combine(directory, fileName))
                .FirstOrDefault(IsExecutable);

    private bool IsExecutable(string path)
        => File.Exists(path)
            && (File.GetUnixFileMode(path) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0;

    private async Task Write(Process process, string? input, CancellationToken cancellation = default)
    {
        try
        {
            if (input is not null)
            {
                await process.StandardInput.WriteAsync(input.AsMemory(), cancellation);
            }

            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The program exited without reading its input; its exit code says why.
        }
    }

    private void Kill(Process process)
    {
        try
        {
            process.Kill(true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            // Already gone, or elevated through pkexec and so not ours to kill.
        }
    }
}
