namespace Markwardt.OllamaControlPanel.Services;

/// <summary>Reads and writes the parts of systemd unit syntax that carry environment variables.</summary>
internal static partial class SystemdUnit
{
    /// <summary>Splits unit file text into its directives.</summary>
    /// <param name="content">The file text.</param>
    /// <returns>The directives in file order.</returns>
    public static IReadOnlyList<UnitDirective> Parse(string content)
    {
        List<UnitDirective> directives = [];
        string section = string.Empty;
        StringBuilder pending = new();
        foreach (string raw in content.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith('#') || line.StartsWith(';'))
            {
                continue;
            }

            if (line.EndsWith('\\'))
            {
                pending.Append(line.AsSpan(0, line.Length - 1)).Append(' ');
                continue;
            }

            string complete = pending.Append(line).ToString().Trim();
            pending.Clear();
            if (complete.StartsWith('[') && complete.EndsWith(']'))
            {
                section = complete[1..^1];
            }
            else if (complete.IndexOf('=') is int equals and > 0)
            {
                directives.Add(new() { Section = section, Key = complete[..equals].TrimEnd(), Value = complete[(equals + 1)..].TrimStart() });
            }
        }

        return directives;
    }

    /// <summary>Splits the value of an <c>Environment=</c> directive into words, applying quoting, escapes and <c>%%</c>.</summary>
    /// <param name="value">The directive value.</param>
    /// <returns>The unquoted words.</returns>
    public static IReadOnlyList<string> SplitWords(string value)
    {
        List<string> words = [];
        StringBuilder word = new();
        bool inWord = false;
        char quote = '\0';
        for (int index = 0; index < value.Length; index++)
        {
            char current = value[index];
            if (current == '\\' && index + 1 < value.Length)
            {
                char escaped = value[++index];
                word.Append(escaped switch { 'n' => '\n', 't' => '\t', 'r' => '\r', 's' => ' ', _ => escaped });
                inWord = true;
            }
            else if (current == '%' && index + 1 < value.Length && value[index + 1] == '%')
            {
                word.Append('%');
                index++;
                inWord = true;
            }
            else if (quote != '\0' && current == quote)
            {
                quote = '\0';
            }
            else if (quote == '\0' && current is '"' or '\'')
            {
                quote = current;
                inWord = true;
            }
            else if (quote == '\0' && char.IsWhiteSpace(current))
            {
                if (inWord)
                {
                    words.Add(word.ToString());
                    word.Clear();
                    inWord = false;
                }
            }
            else
            {
                word.Append(current);
                inWord = true;
            }
        }

        if (inWord)
        {
            words.Add(word.ToString());
        }

        return words;
    }

    /// <summary>Formats a variable as an <c>Environment=</c> line that systemd reads back unchanged.</summary>
    /// <param name="variable">The variable.</param>
    /// <returns>The line, without a line break.</returns>
    /// <exception cref="InvalidOperationException">The name or value cannot be written to a unit file.</exception>
    public static string FormatEnvironment(EnvironmentVariable variable)
    {
        if (!VariableName().IsMatch(variable.Name))
        {
            throw new InvalidOperationException($"'{variable.Name}' is not a valid environment variable name.");
        }

        if (variable.Value.Any(character => char.IsControl(character) && character != '\t'))
        {
            throw new InvalidOperationException($"The value of {variable.Name} must be a single line without control characters.");
        }

        string escaped = variable.Value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\t", "\\t", StringComparison.Ordinal)
            .Replace("%", "%%", StringComparison.Ordinal);
        return $"Environment=\"{variable.Name}={escaped}\"";
    }

    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]*\z")]
    private static partial Regex VariableName();
}
