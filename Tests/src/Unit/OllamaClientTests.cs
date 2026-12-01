namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="OllamaClient"/> against a stubbed transport.</summary>
public sealed class OllamaClientTests
{
    private (OllamaClient Client, StubHttpHandler Handler) Create(string body, HttpStatusCode status = HttpStatusCode.OK)
    {
        StubHttpHandler handler = new(_ => (status, body));
        return (new(new HttpClient(handler), new ServerAddress(null)), handler);
    }

    /// <summary>The model list is read from Ollama's snake case JSON.</summary>
    [Fact]
    public async Task ListModelsReadsFields()
    {
        (OllamaClient client, _) = Create("""{"models":[{"name":"a:1","size":2500000000,"modified_at":"2026-11-26T23:11:02.5579-06:00","details":{"family":"f","parameter_size":"7B","quantization_level":"Q4","context_length":4096},"capabilities":["completion"]}]}""");

        OllamaModel model = Assert.Single(await client.ListModels(TestContext.Current.CancellationToken));

        Assert.Equal("2.5 GB", model.SizeText);
        Assert.Equal("7B", model.Details!.ParameterSize);
        Assert.Equal(4096, model.Details.ContextLength);
        Assert.Equal("f  |  7B  |  Q4  |  completion", model.Summary);
    }

    /// <summary>Loaded models report their processor split.</summary>
    [Fact]
    public async Task ListRunningReadsMemorySplit()
    {
        (OllamaClient client, _) = Create("""{"models":[{"name":"a:1","size":1000,"size_vram":750,"expires_at":"2318-01-01T00:00:00Z","context_length":8192}]}""");

        RunningModel model = Assert.Single(await client.ListRunning(TestContext.Current.CancellationToken));

        Assert.Equal("25% CPU / 75% GPU", model.ProcessorText);
        Assert.Equal("never", model.DescribeExpiry(DateTimeOffset.UnixEpoch));
        Assert.Equal(8192, model.ContextLength);
    }

    /// <summary>Whole numbers are sent as JSON numbers, which Ollama reads as seconds, and durations as strings.</summary>
    /// <param name="keepAlive">What the user typed.</param>
    /// <param name="expected">The JSON that must be sent.</param>
    [Theory]
    [InlineData("-1", "\"keep_alive\":-1")]
    [InlineData("300", "\"keep_alive\":300")]
    [InlineData(" 10m ", "\"keep_alive\":\"10m\"")]
    public async Task LoadSendsKeepAlive(string keepAlive, string expected)
    {
        (OllamaClient client, StubHttpHandler handler) = Create("{}");

        await client.Load(new() { Name = "a:1" }, keepAlive, 2048, TestContext.Current.CancellationToken);

        (string _, string path, string body) = Assert.Single(handler.Requests);
        Assert.Equal("/api/generate", path);
        Assert.Contains(expected, body);
        Assert.Contains("\"num_ctx\":2048", body);
        Assert.DoesNotContain("prompt", body);
    }

    /// <summary>Blank options are left to the server.</summary>
    [Fact]
    public async Task LoadOmitsBlankOptions()
    {
        (OllamaClient client, StubHttpHandler handler) = Create("{}");

        await client.Load(new() { Name = "a:1" }, "", null, TestContext.Current.CancellationToken);

        Assert.Equal("""{"model":"a:1","stream":false}""", Assert.Single(handler.Requests).Body);
    }

    /// <summary>Embedding models are loaded through the embed endpoint, because generate rejects them.</summary>
    [Fact]
    public async Task LoadUsesEmbedForEmbeddingModels()
    {
        (OllamaClient client, StubHttpHandler handler) = Create("{}");

        await client.Load(new() { Name = "e:1", Capabilities = ["embedding"] }, "", null, TestContext.Current.CancellationToken);

        (string _, string path, string body) = Assert.Single(handler.Requests);
        Assert.Equal("/api/embed", path);
        Assert.Contains("\"input\":\"\"", body);
    }

    /// <summary>Unloading is a generate request with a zero keep alive.</summary>
    [Fact]
    public async Task UnloadSendsZeroKeepAlive()
    {
        (OllamaClient client, StubHttpHandler handler) = Create("{}");

        await client.Unload("a:1", TestContext.Current.CancellationToken);

        Assert.Equal("""{"model":"a:1","keep_alive":0,"stream":false}""", Assert.Single(handler.Requests).Body);
    }

    /// <summary>Delete and copy use the documented methods and bodies.</summary>
    [Fact]
    public async Task DeleteAndCopySendRequests()
    {
        (OllamaClient client, StubHttpHandler handler) = Create(string.Empty);

        await client.Delete("a:1", TestContext.Current.CancellationToken);
        await client.Copy("a:1", "b:2", TestContext.Current.CancellationToken);

        Assert.Equal(("DELETE", "/api/delete", """{"model":"a:1"}"""), handler.Requests[0]);
        Assert.Equal(("POST", "/api/copy", """{"source":"a:1","destination":"b:2"}"""), handler.Requests[1]);
    }

    /// <summary>The server's own explanation is surfaced.</summary>
    [Fact]
    public async Task FailureCarriesServerError()
    {
        (OllamaClient client, _) = Create("""{"error":"model 'x' not found"}""", HttpStatusCode.NotFound);

        OllamaException exception = await Assert.ThrowsAsync<OllamaException>(() => client.Show("x", TestContext.Current.CancellationToken));

        Assert.Equal("model 'x' not found", exception.Message);
    }

    /// <summary>A download reports each line and succeeds on the final status.</summary>
    [Fact]
    public async Task PullStreamsProgress()
    {
        (OllamaClient client, _) = Create("{\"status\":\"pulling\",\"total\":200,\"completed\":50}\n{\"status\":\"success\"}\n");

        List<PullProgress> updates = [];
        await foreach (PullProgress progress in client.Pull("a", TestContext.Current.CancellationToken))
        {
            updates.Add(progress);
        }

        Assert.Equal(25, updates[0].Percent);
        Assert.Equal("success", updates[1].Status);
    }

    /// <summary>An error line, or a stream that stops early, fails the download.</summary>
    /// <param name="body">The streamed reply.</param>
    [Theory]
    [InlineData("{\"error\":\"pull model manifest: file does not exist\"}\n")]
    [InlineData("{\"status\":\"pulling\"}\n")]
    public async Task PullFailsWithoutSuccess(string body)
    {
        (OllamaClient client, _) = Create(body);

        await Assert.ThrowsAsync<OllamaException>(async () =>
        {
            await foreach (PullProgress progress in client.Pull("a", TestContext.Current.CancellationToken))
            {
                Assert.NotNull(progress);
            }
        });
    }
}
