namespace Markwardt.OllamaControlPanel.Services;

/// <summary>Lists the Ollama settings that have their own editor.</summary>
internal interface ISettingCatalog
{
    /// <summary>The settings, most commonly changed first.</summary>
    IReadOnlyList<SettingDefinition> Definitions { get; }
}

/// <inheritdoc cref="ISettingCatalog"/>
internal sealed class SettingCatalog : ISettingCatalog
{
    /// <inheritdoc />
    public IReadOnlyList<SettingDefinition> Definitions { get; } =
    [
        new() { Name = "OLLAMA_HOST", Title = "Listen address", Description = "Address and port the server listens on. The API has no authentication: 0.0.0.0 lets anyone who can reach this machine use and delete your models.", DefaultText = "127.0.0.1:11434" },
        new() { Name = "OLLAMA_MODELS", Title = "Models directory", Description = "Where models are stored. The service user needs read and write access. Existing models are not moved.", DefaultText = "~/.ollama/models of the service user" },
        new() { Name = "OLLAMA_KEEP_ALIVE", Title = "Keep alive", Description = "How long an idle model stays loaded, such as 5m or 24h. Use -1 to keep it loaded and 0 to unload at once.", DefaultText = "5m" },
        new() { Name = "OLLAMA_CONTEXT_LENGTH", Title = "Context length", Description = "Default context window in tokens. Larger values use more memory.", DefaultText = "chosen from available GPU memory", IsNumber = true },
        new() { Name = "OLLAMA_MAX_LOADED_MODELS", Title = "Max loaded models", Description = "Models that may be loaded at once per GPU.", DefaultText = "automatic", IsNumber = true },
        new() { Name = "OLLAMA_NUM_PARALLEL", Title = "Parallel requests", Description = "Requests each model handles at once. Memory use grows with this.", DefaultText = "1", IsNumber = true },
        new() { Name = "OLLAMA_MAX_QUEUE", Title = "Max queued requests", Description = "Requests that may wait before the server rejects new ones.", DefaultText = "512", IsNumber = true },
        new() { Name = "OLLAMA_LOAD_TIMEOUT", Title = "Load timeout", Description = "How long a model load may stall before it is abandoned.", DefaultText = "5m" },
        new() { Name = "OLLAMA_ORIGINS", Title = "Allowed origins", Description = "Comma separated browser origins allowed to call the API.", DefaultText = "local origins only" },
        new() { Name = "OLLAMA_FLASH_ATTENTION", Title = "Flash attention", Description = "Reduces memory use at large context lengths on supported hardware.", DefaultText = "automatic", Choices = ["1", "0"] },
        new() { Name = "OLLAMA_KV_CACHE_TYPE", Title = "K/V cache type", Description = "Quantizes the context cache to save memory. The q8_0 and q4_0 types need flash attention.", DefaultText = "f16", Choices = ["f16", "q8_0", "q4_0"] },
        new() { Name = "OLLAMA_SCHED_SPREAD", Title = "Spread across GPUs", Description = "Always split a model across all GPUs.", DefaultText = "off", Choices = ["1", "0"] },
        new() { Name = "OLLAMA_GPU_OVERHEAD", Title = "Reserved GPU memory", Description = "Bytes of memory to leave free on each GPU.", DefaultText = "0", IsNumber = true },
        new() { Name = "OLLAMA_LLM_LIBRARY", Title = "Compute library", Description = "Forces a compute library instead of autodetecting one.", DefaultText = "autodetect" },
        new() { Name = "OLLAMA_NO_CLOUD", Title = "Disable cloud", Description = "Turns off remote inference and web search.", DefaultText = "off", Choices = ["1", "0"] },
        new() { Name = "OLLAMA_NOPRUNE", Title = "Keep unused blobs", Description = "Skips removal of unused model files at startup.", DefaultText = "off", Choices = ["1", "0"] },
        new() { Name = "OLLAMA_DEBUG", Title = "Debug logging", Description = "Writes verbose logs to the journal.", DefaultText = "off", Choices = ["1", "0"] },
    ];
}
