namespace Markwardt.OllamaControlPanel.Models;

/// <summary>A setting or combination of settings that would not work.</summary>
internal sealed record SettingsProblem
{
    /// <summary>What is wrong, why, and what to change.</summary>
    public required string Message { get; init; }

    /// <summary>Whether a value being applied causes the problem, rather than only other unit files.</summary>
    public required bool IsBlocking { get; init; }
}
