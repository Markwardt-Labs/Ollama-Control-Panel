namespace Markwardt.OllamaControlPanel.Services;

/// <summary>
/// Finds service settings that would not work: values that stop Ollama or model loads, values Ollama silently
/// misreads, and combinations that fail together.
/// </summary>
internal interface ISettingsValidator
{
    /// <summary>Checks the environment the service would have after an apply.</summary>
    /// <param name="applied">The variables the managed drop-in would set.</param>
    /// <param name="configuration">The values set by the other unit files.</param>
    /// <returns>The problems, blocking ones first.</returns>
    IReadOnlyList<SettingsProblem> Validate(IReadOnlyList<EnvironmentVariable> applied, ServiceConfiguration configuration);
}

/// <inheritdoc cref="ISettingsValidator"/>
/// <remarks>The rules follow how Ollama 0.40.13 and the llama.cpp build it ships (b11963) read each variable.</remarks>
/// <param name="catalog">Supplies the titles used in messages.</param>
internal sealed partial class SettingsValidator(ISettingCatalog catalog) : ISettingsValidator
{
    [GeneratedRegex(@"\A[+-]?(0|(([0-9]+(\.[0-9]*)?|\.[0-9]+)(ns|us|µs|μs|ms|s|m|h))+)\z")]
    private static partial Regex GoDuration();

    [GeneratedRegex(@"\A/(.+)/[gimuy]?\z")]
    private static partial Regex RegexOrigin();

    private readonly HashSet<string> numbers = ["OLLAMA_CONTEXT_LENGTH", "OLLAMA_MAX_LOADED_MODELS", "OLLAMA_NUM_PARALLEL", "OLLAMA_MAX_QUEUE", "OLLAMA_GPU_OVERHEAD", "OLLAMA_MAX_TRANSFER_STREAMS"];

    private readonly HashSet<string> switches = ["OLLAMA_FLASH_ATTENTION", "OLLAMA_SCHED_SPREAD", "OLLAMA_NOPRUNE", "OLLAMA_NO_CLOUD", "OLLAMA_IGPU_ENABLE"];

    private readonly HashSet<string> durations = ["OLLAMA_KEEP_ALIVE", "OLLAMA_LOAD_TIMEOUT"];

    // The spellings Go's strconv.ParseBool accepts. Ollama reads anything else in a switch as true.
    private readonly HashSet<string> trueWords = ["1", "t", "T", "TRUE", "true", "True"];

    private readonly HashSet<string> falseWords = ["0", "f", "F", "FALSE", "false", "False"];

    private readonly string[] fullCacheTypes = ["f32", "f16", "bf16"];

    private readonly string[] quantizedCacheTypes = ["q8_0", "q4_0", "q4_1", "iq4_nl", "q5_0", "q5_1"];

    private readonly string[] originSchemes = ["http://", "https://", "chrome-extension://", "safari-extension://", "moz-extension://", "ms-browser-extension://"];

    /// <inheritdoc />
    public IReadOnlyList<SettingsProblem> Validate(IReadOnlyList<EnvironmentVariable> applied, ServiceConfiguration configuration)
    {
        Dictionary<string, string> own = [];
        foreach (EnvironmentVariable variable in applied)
        {
            own[variable.Name] = variable.Value;
        }

        List<SettingsProblem> problems = [];

        // A bad value being written is refused even when a later file currently hides it.
        foreach ((string name, string value) in own)
        {
            if (CheckValue(new() { Name = name, Value = value }, own, configuration) is string message)
            {
                problems.Add(new() { Message = message, IsBlocking = true });
            }
        }

        foreach (string name in configuration.Inherited.Keys.Union(configuration.Shadowing.Keys))
        {
            if (Resolve(name, own, configuration) is { IsApplied: false } other && CheckValue(other, own, configuration) is string message)
            {
                problems.Add(new() { Message = message, IsBlocking = false });
            }
        }

        if (CheckQuantizedCache(own, configuration) is SettingsProblem combination)
        {
            problems.Add(combination);
        }

        return [.. problems.OrderByDescending(problem => problem.IsBlocking)];
    }

    private EffectiveValue? Resolve(string name, Dictionary<string, string> own, ServiceConfiguration configuration)
        => configuration.Shadowing.TryGetValue(name, out SourcedValue? later) ? new() { Name = name, Value = later.Value, SourceName = later.SourceName }
            : own.TryGetValue(name, out string? value) ? new() { Name = name, Value = value }
            : configuration.Inherited.TryGetValue(name, out SourcedValue? earlier) ? new() { Name = name, Value = earlier.Value, SourceName = earlier.SourceName }
            : null;

    // Ollama trims surrounding white space and quotes from every variable it reads.
    private string Clean(string? value)
        => value?.Trim().Trim('"', '\'') ?? string.Empty;

    private string Label(string name)
        => catalog.Definitions.FirstOrDefault(definition => definition.Name == name) is { } definition ? $"{definition.Title} ({name})" : name;

    private string Describe(EffectiveValue setting)
        => setting.SourceName is null ? $"{Label(setting.Name)} '{setting.Value}'" : $"{Label(setting.Name)} '{setting.Value}', set by {setting.SourceName},";

    private string? CheckValue(EffectiveValue setting, Dictionary<string, string> own, ServiceConfiguration configuration)
    {
        string value = Clean(setting.Value);

        // Ollama treats an empty variable as unset.
        if (value.Length == 0)
        {
            return null;
        }

        string? reason = setting.Name switch
        {
            string name when numbers.Contains(name) => CheckNumber(name, value),
            string name when switches.Contains(name) && !trueWords.Contains(value) && !falseWords.Contains(value)
                => "is not valid: use 1 or 0. Ollama reads any word it does not recognize, including 'off' and 'no', as on.",
            string name when durations.Contains(name) && !IsDuration(value)
                => "is not a duration Ollama understands, so it would be ignored and the default used. Use a number of seconds, or numbers with s, m or h such as 90s or 1h30m. There is no unit for days.",
            "OLLAMA_DEBUG" when !trueWords.Contains(value) && !falseWords.Contains(value) && !long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)
                => "is not valid, so Ollama would silently leave debug logging off. Use 1, 0, or 2 for trace logging.",
            "OLLAMA_HOST" => CheckHost(value, configuration.FirstUnprivilegedPort),
            "OLLAMA_ORIGINS" => CheckOrigins(value),
            "OLLAMA_MODELS" when !value.StartsWith('/')
                => "must be a full path starting with /. A service does not expand ~ or $HOME, and any other relative path is looked up from /, so Ollama would fail to start.",
            "OLLAMA_KV_CACHE_TYPE" when !IsCacheType(value.ToLowerInvariant())
                => $"is not a cache type the engine accepts, so every model load would fail. Use f16, q8_0 or q4_0 (the engine also accepts {string.Join(", ", fullCacheTypes.Concat(quantizedCacheTypes).Except(["f16", "q8_0", "q4_0"]))}).",

            // The engine reads these itself, with exact spelling, but only when Ollama does not pass a cache type.
            "LLAMA_ARG_CACHE_TYPE_K" or "LLAMA_ARG_CACHE_TYPE_V" when Clean(Resolve("OLLAMA_KV_CACHE_TYPE", own, configuration)?.Value).Length == 0 && !IsCacheType(setting.Value)
                => $"is not a cache type the engine accepts, so every model load would fail. Use one of {string.Join(", ", fullCacheTypes.Concat(quantizedCacheTypes))}.",
            _ => null,
        };

        return reason is null ? null : $"{Describe(setting)} {reason}";
    }

    private bool IsCacheType(string value)
        => fullCacheTypes.Contains(value) || quantizedCacheTypes.Contains(value);

    private string? CheckNumber(string name, string value)
    {
        if (!ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ulong number))
        {
            return "must be a whole number of 0 or more. Ollama would ignore it and use the default.";
        }

        // Without a queue the scheduler's channels are unbuffered, and one of them is read only by the goroutine writing it.
        return name == "OLLAMA_MAX_QUEUE" && number == 0
            ? "must be at least 1. With 0, Ollama's scheduler rejects requests as busy and deadlocks when a model with a keep alive of 0 finishes a request."
            : null;
    }

    private bool IsDuration(string value)
        => long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _) || GoDuration().IsMatch(value);

    private string? CheckHost(string value, int firstUnprivilegedPort)
    {
        int separator = value.IndexOf("://", StringComparison.Ordinal);
        string scheme = separator < 0 ? string.Empty : value[..separator];
        string rest = separator < 0 ? value : value[(separator + 3)..];
        string authority = rest.Split('/')[0];
        int defaultPort = scheme switch { "http" => 80, "https" => 443, _ => 11434 };

        if (authority.Any(char.IsWhiteSpace) || authority.Contains(','))
        {
            return "is not a single address, so Ollama could not listen on it and would fail to start.";
        }

        (string host, string? portText) = SplitHost(authority);
        if (host.Any(character => character is '[' or ']') || (host.Contains(':') && !System.Net.IPAddress.TryParse(host, out _)))
        {
            return "is not a valid host and port, so Ollama would fail to start. Write IPv6 addresses with a port as [address]:port.";
        }

        int port = defaultPort;
        if (portText is not null && (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out port) || port > 65535))
        {
            return $"has an invalid port, so Ollama would ignore it and use port {defaultPort}. Use a port up to 65535.";
        }

        if (port == 0)
        {
            return "uses port 0, which makes Ollama listen on a random port that clients cannot find.";
        }

        if (port < firstUnprivilegedPort)
        {
            string origin = portText is null ? $" (the default for {scheme}://)" : string.Empty;
            return $"uses port {port}{origin}. The service does not run as root and has no CAP_NET_BIND_SERVICE capability, so it cannot listen below port {firstUnprivilegedPort} and would fail to start.";
        }

        return null;
    }

    // Splits like Go's net.SplitHostPort; a bare IPv6 address has colons but no port.
    private (string Host, string? Port) SplitHost(string authority)
    {
        if (authority.StartsWith('['))
        {
            int end = authority.IndexOf(']');
            if (end > 0)
            {
                string after = authority[(end + 1)..];
                return after.Length == 0 ? (authority[1..end], null)
                    : after.StartsWith(':') ? (authority[1..end], after[1..])
                    : (authority, null);
            }

            return (authority, null);
        }

        int colon = authority.IndexOf(':');
        return colon >= 0 && colon == authority.LastIndexOf(':') ? (authority[..colon], authority[(colon + 1)..]) : (authority, null);
    }

    // Ollama splits on commas without trimming, and its web library panics at startup on an entry it rejects.
    private string? CheckOrigins(string value)
    {
        foreach (string origin in value.Split(','))
        {
            if (origin.Length == 0)
            {
                return "has an empty entry (check for a doubled or trailing comma), so Ollama would crash at startup.";
            }

            bool wildcard = origin.Contains('*');
            if (char.IsWhiteSpace(origin[0]) || (wildcard && char.IsWhiteSpace(origin[^1])))
            {
                return $"has a space around '{origin.Trim()}'. Ollama does not remove it, so it would crash at startup or the entry would never match. Separate entries with commas only.";
            }

            if (origin.Count(character => character == '*') > 1)
            {
                return $"has more than one * in '{origin}', so Ollama would crash at startup.";
            }

            string checkedText = RegexOrigin().Match(origin) is { Success: true } match ? WithoutFirstQuestionMark(match.Groups[1].Value).TrimStart('^') : origin;
            if (!wildcard && !originSchemes.Any(scheme => checkedText.StartsWith(scheme, StringComparison.Ordinal)))
            {
                return $"has the entry '{origin}' without a scheme, so Ollama would crash at startup. Each entry needs a * or must start with {string.Join(", ", originSchemes)} (lower case).";
            }
        }

        return null;
    }

    private string WithoutFirstQuestionMark(string text)
        => text.IndexOf('?') is int index and >= 0 ? text.Remove(index, 1) : text;

    private SettingsProblem? CheckQuantizedCache(Dictionary<string, string> own, ServiceConfiguration configuration)
    {
        EffectiveValue? flash = Resolve("OLLAMA_FLASH_ATTENTION", own, configuration);
        if (flash is null || !falseWords.Contains(Clean(flash.Value)))
        {
            return null;
        }

        EffectiveValue? cache = Resolve("OLLAMA_KV_CACHE_TYPE", own, configuration);
        string type = Clean(cache?.Value).ToLowerInvariant();
        if (type.Length == 0)
        {
            cache = Resolve("LLAMA_ARG_CACHE_TYPE_V", own, configuration);
            type = cache?.Value ?? string.Empty;
        }

        if (cache is null || !quantizedCacheTypes.Contains(type))
        {
            return null;
        }

        string fix = flash.SourceName is null
            ? "Set Flash attention to 1 (or clear it, if no other file turns it off), or use the f16 cache type."
            : configuration.Shadowing.ContainsKey(flash.Name)
                ? $"Change flash attention in {flash.SourceName}, which is applied after this app's file, or use the f16 cache type."
                : "Set Flash attention to 1 here to override that file, or use the f16 cache type.";

        return new()
        {
            Message = $"{Describe(cache)} cannot be combined with {Describe(flash).TrimEnd(',')}, which turns flash attention off. The engine needs flash attention for a quantized K/V cache, so every model load would fail. {fix}",
            IsBlocking = cache.IsApplied || flash.IsApplied,
        };
    }

    /// <summary>The value a variable ends up with.</summary>
    private sealed record EffectiveValue
    {
        /// <summary>The variable name.</summary>
        public required string Name { get; init; }

        /// <summary>The value as written.</summary>
        public required string Value { get; init; }

        /// <summary>The other unit file that sets it, or <see langword="null"/> if it is being applied.</summary>
        public string? SourceName { get; init; }

        /// <summary>Whether the value comes from the variables being applied.</summary>
        public bool IsApplied => SourceName is null;
    }
}
