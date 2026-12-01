namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="SettingsValidator"/>.</summary>
public sealed class SettingsValidatorTests
{
    private readonly SettingsValidator validator = new(new SettingCatalog());

    private IReadOnlyList<SettingsProblem> Validate(ServiceConfiguration configuration, params (string Name, string Value)[] applied)
        => validator.Validate([.. applied.Select(pair => new EnvironmentVariable { Name = pair.Name, Value = pair.Value })], configuration);

    private IReadOnlyList<SettingsProblem> Validate(params (string Name, string Value)[] applied)
        => Validate(new ServiceConfiguration { ManagedPath = "/m.conf", FirstUnprivilegedPort = 1024 }, applied);

    private Dictionary<string, SourcedValue> From(string file, params (string Name, string Value)[] values)
        => values.ToDictionary(pair => pair.Name, pair => new SourcedValue { Value = pair.Value, Source = $"/d/{file}" });

    /// <summary>A quantized cache with flash attention off is refused, whatever way each is spelled.</summary>
    /// <param name="type">The cache type.</param>
    /// <param name="flash">The flash attention value.</param>
    [Theory]
    [InlineData("q8_0", "0")]
    [InlineData("q4_0", "false")]
    [InlineData(" Q8_0 ", "F")]
    [InlineData("q5_1", "'0'")]
    public void BlocksQuantizedCacheWithoutFlashAttention(string type, string flash)
    {
        SettingsProblem problem = Assert.Single(Validate(("OLLAMA_KV_CACHE_TYPE", type), ("OLLAMA_FLASH_ATTENTION", flash)));

        Assert.True(problem.IsBlocking);
        Assert.Contains("every model load would fail", problem.Message);
        Assert.Contains("Set Flash attention to 1", problem.Message);
    }

    /// <summary>Combinations the engine can run are allowed.</summary>
    /// <param name="type">The cache type, empty for unset.</param>
    /// <param name="flash">The flash attention value, empty for automatic.</param>
    [Theory]
    [InlineData("q8_0", "1")]
    [InlineData("q4_0", "")]
    [InlineData("f16", "0")]
    [InlineData("bf16", "0")]
    [InlineData("", "0")]
    public void AllowsWorkingCacheCombinations(string type, string flash)
        => Assert.Empty(Validate(("OLLAMA_KV_CACHE_TYPE", type), ("OLLAMA_FLASH_ATTENTION", flash)));

    /// <summary>Either half of the combination can come from another file, and the message says which.</summary>
    [Fact]
    public void BlocksCombinationWithAnotherFile()
    {
        ServiceConfiguration offElsewhere = new() { ManagedPath = "/m.conf", Inherited = From("limits.conf", ("OLLAMA_FLASH_ATTENTION", "0")) };
        ServiceConfiguration quantizedElsewhere = new() { ManagedPath = "/m.conf", Inherited = From("limits.conf", ("OLLAMA_KV_CACHE_TYPE", "q8_0")) };

        SettingsProblem cacheApplied = Assert.Single(Validate(offElsewhere, ("OLLAMA_KV_CACHE_TYPE", "q8_0")));
        SettingsProblem flashApplied = Assert.Single(Validate(quantizedElsewhere, ("OLLAMA_FLASH_ATTENTION", "0")));

        Assert.True(cacheApplied.IsBlocking);
        Assert.Contains("set by limits.conf", cacheApplied.Message);
        Assert.Contains("to override that file", cacheApplied.Message);
        Assert.True(flashApplied.IsBlocking);
        Assert.Contains("set by limits.conf", flashApplied.Message);
    }

    /// <summary>The value that ends up in effect decides, so an override can repair another file.</summary>
    [Fact]
    public void OverrideCanRepairAnotherFile()
    {
        ServiceConfiguration broken = new() { ManagedPath = "/m.conf", Inherited = From("limits.conf", ("OLLAMA_FLASH_ATTENTION", "0"), ("OLLAMA_KV_CACHE_TYPE", "q8_0")) };

        Assert.Empty(Validate(broken, ("OLLAMA_FLASH_ATTENTION", "1")));

        // An empty override unsets the variable, which leaves flash attention automatic.
        Assert.Empty(Validate(broken, ("OLLAMA_FLASH_ATTENTION", "")));
    }

    /// <summary>Problems entirely in other files are shown without blocking unrelated changes or removal.</summary>
    [Fact]
    public void OtherFilesProblemsDoNotBlock()
    {
        ServiceConfiguration broken = new()
        {
            ManagedPath = "/m.conf",
            Inherited = From("limits.conf", ("OLLAMA_FLASH_ATTENTION", "0"), ("OLLAMA_KV_CACHE_TYPE", "q8_0"), ("OLLAMA_KEEP_ALIVE", "1d")),
        };

        foreach (IReadOnlyList<SettingsProblem> problems in new[] { Validate(broken, ("OLLAMA_NUM_PARALLEL", "2")), Validate(broken) })
        {
            Assert.Equal(2, problems.Count);
            Assert.All(problems, problem => Assert.False(problem.IsBlocking));
        }
    }

    /// <summary>A later file that turns flash attention off cannot be overridden, and the message says where to fix it.</summary>
    [Fact]
    public void LaterFileDecidesCombination()
    {
        ServiceConfiguration configuration = new() { ManagedPath = "/m.conf", Shadowing = From("zzz.conf", ("OLLAMA_FLASH_ATTENTION", "0")) };

        SettingsProblem problem = Assert.Single(Validate(configuration, ("OLLAMA_KV_CACHE_TYPE", "q8_0"), ("OLLAMA_FLASH_ATTENTION", "1")));

        Assert.True(problem.IsBlocking);
        Assert.Contains("Change flash attention in zzz.conf", problem.Message);
    }

    /// <summary>The engine's own cache variable counts when Ollama passes no cache type, and not otherwise.</summary>
    [Fact]
    public void ChecksEngineCacheVariableOnlyWhenUsed()
    {
        Assert.True(Assert.Single(Validate(("LLAMA_ARG_CACHE_TYPE_V", "q8_0"), ("OLLAMA_FLASH_ATTENTION", "0"))).IsBlocking);
        Assert.True(Assert.Single(Validate(("LLAMA_ARG_CACHE_TYPE_K", "Q8_0"))).IsBlocking);
        Assert.Empty(Validate(("LLAMA_ARG_CACHE_TYPE_V", "q8_0"), ("OLLAMA_KV_CACHE_TYPE", "f16"), ("OLLAMA_FLASH_ATTENTION", "0")));
    }

    /// <summary>
    /// Values that break or are silently misread are blocked with a reason. The origin, models directory, port,
    /// switch, duration and debug cases match what an isolated Ollama 0.40.13 server did with them.
    /// </summary>
    /// <param name="name">The variable.</param>
    /// <param name="value">The bad value.</param>
    /// <param name="reason">Part of the explanation.</param>
    [Theory]
    [InlineData("OLLAMA_ORIGINS", "https://a.example, https://b.example", "has a space")]
    [InlineData("OLLAMA_ORIGINS", "https://a.example, https://*.b.example", "would never match")]
    [InlineData("OLLAMA_ORIGINS", "https://*.b.example ,https://a.example", "would never match")]
    [InlineData("OLLAMA_ORIGINS", "a.example", "without a scheme")]
    [InlineData("OLLAMA_ORIGINS", "HTTPS://a.example", "without a scheme")]
    [InlineData("OLLAMA_ORIGINS", "https://a.example,", "empty entry")]
    [InlineData("OLLAMA_ORIGINS", "https://*.example.*", "more than one *")]
    [InlineData("OLLAMA_MODELS", "~/models", "full path")]
    [InlineData("OLLAMA_MODELS", "$HOME/models", "full path")]
    [InlineData("OLLAMA_MODELS", "models", "full path")]
    [InlineData("OLLAMA_HOST", "127.0.0.1:80", "uses port 80")]
    [InlineData("OLLAMA_HOST", "http://127.0.0.1", "default for http://")]
    [InlineData("OLLAMA_HOST", "https://0.0.0.0", "uses port 443")]
    [InlineData("OLLAMA_HOST", "127.0.0.1:99999", "invalid port")]
    [InlineData("OLLAMA_HOST", "localhost:abc", "invalid port")]
    [InlineData("OLLAMA_HOST", "localhost:", "invalid port")]
    [InlineData("OLLAMA_HOST", "[::1]:x", "invalid port")]
    [InlineData("OLLAMA_HOST", "0.0.0.0:0", "random port")]
    [InlineData("OLLAMA_HOST", "a:1:2", "not a valid host and port")]
    [InlineData("OLLAMA_HOST", "[abc", "not a valid host and port")]
    [InlineData("OLLAMA_HOST", "[::1]x", "not a valid host and port")]
    [InlineData("OLLAMA_HOST", "127.0.0.1 11434", "not a single address")]
    [InlineData("OLLAMA_FLASH_ATTENTION", "off", "as on")]
    [InlineData("OLLAMA_NO_CLOUD", "no", "as on")]
    [InlineData("OLLAMA_NOPRUNE", "yes", "as on")]
    [InlineData("OLLAMA_IGPU_ENABLE", "on", "as on")]
    [InlineData("OLLAMA_MAX_TRANSFER_STREAMS", "many", "whole number")]
    [InlineData("OLLAMA_SCHED_SPREAD", "2", "as on")]
    [InlineData("OLLAMA_DEBUG", "yes", "debug logging off")]
    [InlineData("OLLAMA_KEEP_ALIVE", "1d", "not a duration")]
    [InlineData("OLLAMA_KEEP_ALIVE", "5 minutes", "not a duration")]
    [InlineData("OLLAMA_LOAD_TIMEOUT", "5min", "not a duration")]
    [InlineData("OLLAMA_KV_CACHE_TYPE", "q8", "every model load would fail")]
    [InlineData("OLLAMA_NUM_PARALLEL", "-1", "whole number")]
    [InlineData("OLLAMA_CONTEXT_LENGTH", "8k", "whole number")]
    [InlineData("OLLAMA_GPU_OVERHEAD", "1.5", "whole number")]
    [InlineData("OLLAMA_MAX_QUEUE", "0", "deadlocks")]
    public void BlocksBadValues(string name, string value, string reason)
    {
        SettingsProblem problem = Assert.Single(Validate((name, value)));

        Assert.True(problem.IsBlocking);
        Assert.Contains(name, problem.Message);
        Assert.Contains(reason, problem.Message);
    }

    /// <summary>Values Ollama reads as intended are not refused.</summary>
    /// <param name="name">The variable.</param>
    /// <param name="value">The good value.</param>
    [Theory]
    [InlineData("OLLAMA_ORIGINS", "https://a.example,chrome-extension://abc,*")]
    [InlineData("OLLAMA_ORIGINS", "http://*,https://b.example ")]
    [InlineData("OLLAMA_ORIGINS", "/^https://.+$/")]
    [InlineData("OLLAMA_MODELS", "/srv/ollama models")]
    [InlineData("OLLAMA_HOST", "0.0.0.0")]
    [InlineData("OLLAMA_HOST", "0.0.0.0:1024")]
    [InlineData("OLLAMA_HOST", ":11500")]
    [InlineData("OLLAMA_HOST", "::")]
    [InlineData("OLLAMA_HOST", "[::1]:11434")]
    [InlineData("OLLAMA_HOST", "[::1]")]
    [InlineData("OLLAMA_HOST", "http://box.lan:11434/path")]
    [InlineData("OLLAMA_FLASH_ATTENTION", "TRUE")]
    [InlineData("OLLAMA_DEBUG", "2")]
    [InlineData("OLLAMA_KEEP_ALIVE", "-1")]
    [InlineData("OLLAMA_KEEP_ALIVE", "0")]
    [InlineData("OLLAMA_KEEP_ALIVE", "1h30m")]
    [InlineData("OLLAMA_KEEP_ALIVE", "-1m")]
    [InlineData("OLLAMA_LOAD_TIMEOUT", "1.5h")]
    [InlineData("OLLAMA_KV_CACHE_TYPE", "q5_0")]
    [InlineData("OLLAMA_CONTEXT_LENGTH", "0")]
    [InlineData("OLLAMA_MAX_QUEUE", "1")]
    [InlineData("OLLAMA_MAX_TRANSFER_STREAMS", "8")]
    [InlineData("OLLAMA_IGPU_ENABLE", "1")]
    [InlineData("OLLAMA_LLM_LIBRARY", "anything")]
    [InlineData("CUSTOM", "off")]
    public void AllowsGoodValues(string name, string value)
        => Assert.Empty(Validate((name, value)));

    /// <summary>Low ports are fine for a service that is allowed to use them.</summary>
    [Fact]
    public void AllowsLowPortWhenServiceCanBindIt()
        => Assert.Empty(Validate(new ServiceConfiguration { ManagedPath = "/m.conf", FirstUnprivilegedPort = 0 }, ("OLLAMA_HOST", "0.0.0.0:80")));

    /// <summary>A bad value is refused even while a later file hides it.</summary>
    [Fact]
    public void BlocksHiddenBadValue()
    {
        ServiceConfiguration configuration = new() { ManagedPath = "/m.conf", Shadowing = From("zzz.conf", ("OLLAMA_KEEP_ALIVE", "5m")) };

        Assert.True(Assert.Single(Validate(configuration, ("OLLAMA_KEEP_ALIVE", "1d"))).IsBlocking);
    }
}
