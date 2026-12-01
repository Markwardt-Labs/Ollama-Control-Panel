namespace Markwardt.OllamaControlPanel.Services;

/// <summary>Holds the address of the Ollama API.</summary>
internal interface IServerAddress
{
    /// <summary>The base address of the API.</summary>
    Uri Current { get; }

    /// <summary>Recomputes <see cref="Current"/>.</summary>
    /// <param name="preferred">The address the user entered, which wins when not empty.</param>
    /// <param name="serviceHost">The <c>OLLAMA_HOST</c> value of the service.</param>
    /// <exception cref="InvalidOperationException">The chosen value is not an address.</exception>
    void Resolve(string preferred, string? serviceHost);
}

/// <inheritdoc cref="IServerAddress"/>
/// <param name="environmentHost">The <c>OLLAMA_HOST</c> value of this process.</param>
internal sealed class ServerAddress(string? environmentHost) : IServerAddress
{
    private readonly int defaultPort = 11434;

    /// <inheritdoc />
    public Uri Current { get; private set; } = new("http://127.0.0.1:11434/");

    /// <inheritdoc />
    public void Resolve(string preferred, string? serviceHost)
    {
        string? chosen = new[] { preferred, serviceHost, environmentHost }.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        Current = Parse(chosen?.Trim() ?? "127.0.0.1");
    }

    private Uri Parse(string value)
    {
        // Follows how Ollama itself reads OLLAMA_HOST: scheme and port are optional, and the default port depends on the scheme.
        int separator = value.IndexOf("://", StringComparison.Ordinal);
        string scheme = separator < 0 ? "http" : value[..separator];
        string rest = separator < 0 ? value : value[(separator + 3)..];
        int slash = rest.IndexOf('/');
        string authority = slash < 0 ? rest : rest[..slash];
        string path = slash < 0 ? "/" : $"{rest[slash..].TrimEnd('/')}/";

        if (authority.Count(character => character == ':') > 1 && !authority.StartsWith('['))
        {
            authority = $"[{authority}]";
        }

        int colon = authority.LastIndexOf(':');
        bool hasPort = colon >= 0 && colon > authority.LastIndexOf(']');
        string host = hasPort ? authority[..colon] : authority;
        int port = separator < 0 ? defaultPort : scheme == "https" ? 443 : 80;
        if (hasPort && !int.TryParse(authority[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out port))
        {
            throw new InvalidOperationException($"'{value}' does not have a valid port.");
        }

        // A listen-on-everything address is not something a client can connect to.
        if (host is "" or "0.0.0.0" or "[::]")
        {
            host = "127.0.0.1";
        }

        return scheme is "http" or "https" && Uri.TryCreate($"{scheme}://{host}:{port}{path}", UriKind.Absolute, out Uri? address)
            ? address
            : throw new InvalidOperationException($"'{value}' is not a valid server address.");
    }
}
