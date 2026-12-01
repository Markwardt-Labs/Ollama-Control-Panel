namespace Markwardt.OllamaControlPanel.Services;

/// <summary>Talks to the Ollama HTTP API. Every method throws on failure.</summary>
internal interface IOllamaClient
{
    /// <summary>Gets the server version.</summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The version.</returns>
    Task<string> GetVersion(CancellationToken cancellation = default);

    /// <summary>Lists the installed models.</summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The models.</returns>
    Task<IReadOnlyList<OllamaModel>> ListModels(CancellationToken cancellation = default);

    /// <summary>Lists the models loaded into memory.</summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The loaded models.</returns>
    Task<IReadOnlyList<RunningModel>> ListRunning(CancellationToken cancellation = default);

    /// <summary>Gets detailed information about a model.</summary>
    /// <param name="model">The model name.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The information.</returns>
    Task<ModelInformation> Show(string model, CancellationToken cancellation = default);

    /// <summary>Loads a model into memory without generating anything.</summary>
    /// <param name="model">The model to load.</param>
    /// <param name="keepAlive">How long to keep it loaded, such as <c>10m</c>, seconds, or <c>-1</c> for always; empty uses the server default.</param>
    /// <param name="contextLength">The context length to load with, or <see langword="null"/> for the server default.</param>
    /// <param name="cancellation">Cancels the load.</param>
    /// <returns>A task that completes when the model is loaded.</returns>
    Task Load(OllamaModel model, string keepAlive, int? contextLength, CancellationToken cancellation = default);

    /// <summary>Removes a model from memory.</summary>
    /// <param name="model">The model name.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes when the server accepted the request.</returns>
    Task Unload(string model, CancellationToken cancellation = default);

    /// <summary>Downloads a model.</summary>
    /// <param name="model">The model name.</param>
    /// <param name="cancellation">Cancels the download.</param>
    /// <returns>Progress updates, ending once the model is installed.</returns>
    IAsyncEnumerable<PullProgress> Pull(string model, CancellationToken cancellation = default);

    /// <summary>Copies a model under a new name.</summary>
    /// <param name="source">The existing model.</param>
    /// <param name="destination">The new name.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes when the copy exists.</returns>
    Task Copy(string source, string destination, CancellationToken cancellation = default);

    /// <summary>Deletes an installed model.</summary>
    /// <param name="model">The model name.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes when the model is deleted.</returns>
    Task Delete(string model, CancellationToken cancellation = default);
}

/// <inheritdoc cref="IOllamaClient"/>
/// <param name="http">The HTTP client, which must not impose its own timeout because loads and downloads are long.</param>
/// <param name="address">Supplies the server address.</param>
/// <param name="quickTimeout">How long the requests that should be quick may take; fifteen seconds if omitted.</param>
internal sealed class OllamaClient(HttpClient http, IServerAddress address, TimeSpan? quickTimeout = null) : IOllamaClient
{
    private readonly TimeSpan quickLimit = quickTimeout ?? TimeSpan.FromSeconds(15);

    private readonly JsonSerializerOptions options = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <inheritdoc />
    public async Task<string> GetVersion(CancellationToken cancellation = default)
        => (await Query<JsonElement>(HttpMethod.Get, "api/version", cancellation: cancellation)).GetProperty("version").GetString() ?? string.Empty;

    /// <inheritdoc />
    public async Task<IReadOnlyList<OllamaModel>> ListModels(CancellationToken cancellation = default)
        => (await Query<ModelList<OllamaModel>>(HttpMethod.Get, "api/tags", cancellation: cancellation)).Models ?? [];

    /// <inheritdoc />
    public async Task<IReadOnlyList<RunningModel>> ListRunning(CancellationToken cancellation = default)
        => (await Query<ModelList<RunningModel>>(HttpMethod.Get, "api/ps", cancellation: cancellation)).Models ?? [];

    /// <inheritdoc />
    public async Task<ModelInformation> Show(string model, CancellationToken cancellation = default)
        => await Query<ModelInformation>(HttpMethod.Post, "api/show", new { model }, cancellation);

    /// <inheritdoc />
    public async Task Load(OllamaModel model, string keepAlive, int? contextLength, CancellationToken cancellation = default)
    {
        Dictionary<string, object> body = new() { ["model"] = model.Name, ["stream"] = false };
        string duration = keepAlive.Trim();
        if (duration.Length > 0)
        {
            // Ollama reads a JSON number as seconds but rejects a string without a unit.
            body["keep_alive"] = long.TryParse(duration, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long seconds) ? seconds : duration;
        }

        if (contextLength is int length)
        {
            body["options"] = new Dictionary<string, int> { ["num_ctx"] = length };
        }

        // The generate endpoint refuses embedding models; an empty embed request loads them instead.
        if (model.IsEmbeddingOnly)
        {
            body["input"] = string.Empty;
        }

        using HttpResponseMessage response = await Send(HttpMethod.Post, model.IsEmbeddingOnly ? "api/embed" : "api/generate", body, cancellation: cancellation);
    }

    /// <inheritdoc />
    public async Task Unload(string model, CancellationToken cancellation = default)
        => await Execute(HttpMethod.Post, "api/generate", new Dictionary<string, object> { ["model"] = model, ["keep_alive"] = 0, ["stream"] = false }, cancellation);

    /// <inheritdoc />
    public async IAsyncEnumerable<PullProgress> Pull(string model, [EnumeratorCancellation] CancellationToken cancellation = default)
    {
        using HttpResponseMessage response = await Send(HttpMethod.Post, "api/pull", new { model, stream = true }, HttpCompletionOption.ResponseHeadersRead, cancellation);
        using StreamReader reader = new(await response.Content.ReadAsStreamAsync(cancellation));
        bool succeeded = false;
        while (await reader.ReadLineAsync(cancellation) is string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            PullProgress progress = JsonSerializer.Deserialize<PullProgress>(line, options)!;
            if (progress.Error is not null)
            {
                throw new OllamaException(progress.Error);
            }

            succeeded = progress.Status == "success";
            yield return progress;
        }

        if (!succeeded)
        {
            throw new OllamaException($"The download of {model} ended before it finished.");
        }
    }

    /// <inheritdoc />
    public async Task Copy(string source, string destination, CancellationToken cancellation = default)
        => await Execute(HttpMethod.Post, "api/copy", new { source, destination }, cancellation);

    /// <inheritdoc />
    public async Task Delete(string model, CancellationToken cancellation = default)
        => await Execute(HttpMethod.Delete, "api/delete", new { model }, cancellation);

    private async Task<T> Query<T>(HttpMethod method, string path, object? body = null, CancellationToken cancellation = default)
        => await Quick(
            path,
            async token =>
            {
                using HttpResponseMessage response = await Send(method, path, body, cancellation: token);
                return await response.Content.ReadFromJsonAsync<T>(options, token) ?? throw new OllamaException($"The server sent an empty reply to {path}.");
            },
            cancellation);

    private async Task Execute(HttpMethod method, string path, object body, CancellationToken cancellation = default)
        => await Quick(
            path,
            async token =>
            {
                using HttpResponseMessage response = await Send(method, path, body, cancellation: token);
                return true;
            },
            cancellation);

    private async Task<T> Quick<T>(string path, Func<CancellationToken, Task<T>> request, CancellationToken cancellation = default)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(quickLimit);
        try
        {
            return await request(timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new OllamaException($"The server did not answer {path} in time.");
        }
    }

    private async Task<HttpResponseMessage> Send(HttpMethod method, string path, object? body, HttpCompletionOption completion = HttpCompletionOption.ResponseContentRead, CancellationToken cancellation = default)
    {
        using HttpRequestMessage request = new(method, new Uri(address.Current, path));
        if (body is not null)
        {
            // A string body carries a Content-Length, which some proxies in front of Ollama require.
            request.Content = new StringContent(JsonSerializer.Serialize(body, body.GetType(), options), Encoding.UTF8, "application/json");
        }

        HttpResponseMessage response = await http.SendAsync(request, completion, cancellation);
        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            throw new OllamaException(DescribeFailure(response, await response.Content.ReadAsStringAsync(cancellation)));
        }
    }

    private string DescribeFailure(HttpResponseMessage response, string body)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("error", out JsonElement error))
            {
                return error.ToString();
            }
        }
        catch (JsonException)
        {
        }

        return $"The server answered {(int)response.StatusCode}: {body}".Trim();
    }

    /// <summary>The envelope of the list endpoints.</summary>
    /// <typeparam name="T">The model type.</typeparam>
    private sealed record ModelList<T>
    {
        /// <summary>The listed models.</summary>
        public IReadOnlyList<T>? Models { get; init; }
    }
}
