namespace Markwardt.OllamaControlPanel.Models;

/// <summary>The outcome of running an external command.</summary>
internal sealed record CommandResult
{
    /// <summary>The process exit code.</summary>
    public required int ExitCode { get; init; }

    /// <summary>Everything the command wrote to standard output.</summary>
    public string Output { get; init; } = string.Empty;

    /// <summary>Everything the command wrote to standard error.</summary>
    public string Error { get; init; } = string.Empty;

    /// <summary>Whether the command exited with code zero.</summary>
    public bool IsSuccess => ExitCode == 0;

    /// <summary>The most useful text for explaining a failure.</summary>
    public string FailureText
        => !string.IsNullOrWhiteSpace(Error) ? Error.Trim()
            : !string.IsNullOrWhiteSpace(Output) ? Output.Trim()
            : $"Exit code {ExitCode}.";
}
