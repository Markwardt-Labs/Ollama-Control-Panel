namespace Markwardt.OllamaControlPanel.Services;

/// <summary>Validates and normalizes systemd service names.</summary>
internal static partial class UnitName
{
    /// <summary>Turns a service name into a full unit name.</summary>
    /// <param name="name">The name, with or without the <c>.service</c> suffix.</param>
    /// <returns>The unit name ending in <c>.service</c>.</returns>
    /// <exception cref="InvalidOperationException">The name could be read as an option or a path.</exception>
    public static string Normalize(string name)
    {
        string trimmed = name.Trim();
        if (!Pattern().IsMatch(trimmed))
        {
            throw new InvalidOperationException($"'{name}' is not a valid service name.");
        }

        return trimmed.EndsWith(".service", StringComparison.Ordinal) ? trimmed : $"{trimmed}.service";
    }

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9_.@-]*\z")]
    private static partial Regex Pattern();
}
