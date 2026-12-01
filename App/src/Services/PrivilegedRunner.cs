namespace Markwardt.OllamaControlPanel.Services;

/// <summary>Runs commands as root.</summary>
internal interface IPrivilegedRunner
{
    /// <summary>Runs a command as root, asking the user to authorize it through polkit when needed.</summary>
    /// <param name="fileName">The program to run.</param>
    /// <param name="arguments">The arguments, passed to the program verbatim.</param>
    /// <param name="input">Text to write to standard input.</param>
    /// <param name="cancellation">Cancels the command.</param>
    /// <returns>The outcome, with an explanation as the error if authorization failed.</returns>
    Task<CommandResult> Run(string fileName, IReadOnlyList<string> arguments, string? input = null, CancellationToken cancellation = default);
}

/// <inheritdoc cref="IPrivilegedRunner"/>
/// <param name="commands">Runs the underlying commands.</param>
/// <param name="isRoot">Whether this process already has root rights.</param>
internal sealed class PrivilegedRunner(ICommandRunner commands, bool isRoot) : IPrivilegedRunner
{
    /// <inheritdoc />
    public async Task<CommandResult> Run(string fileName, IReadOnlyList<string> arguments, string? input = null, CancellationToken cancellation = default)
    {
        if (isRoot)
        {
            return await commands.Run(fileName, arguments, input, cancellation);
        }

        CommandResult result = await commands.Run("pkexec", [fileName, .. arguments], input, cancellation);
        return result.ExitCode switch
        {
            126 => result with { Error = "Authorization was dismissed or denied." },
            127 => result with { Error = $"pkexec could not run the command. A polkit authentication agent is required. {result.FailureText}" },
            _ => result,
        };
    }
}
