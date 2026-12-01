namespace Markwardt.OllamaControlPanel.Services;

/// <summary>Holds and persists this application's own settings.</summary>
internal interface IPreferencesStore
{
    /// <summary>The preferences in effect.</summary>
    Preferences Current { get; }

    /// <summary>Reads the saved preferences, keeping the defaults if there are none or they are unreadable.</summary>
    /// <param name="cancellation">Cancels the read.</param>
    /// <returns>A task that completes when <see cref="Current"/> is up to date.</returns>
    Task Load(CancellationToken cancellation = default);

    /// <summary>Saves preferences and makes them current.</summary>
    /// <param name="preferences">The preferences to save.</param>
    /// <param name="cancellation">Cancels the write.</param>
    /// <returns>A task that completes when the file is written.</returns>
    Task Save(Preferences preferences, CancellationToken cancellation = default);
}

/// <inheritdoc cref="IPreferencesStore"/>
/// <param name="path">The JSON file holding the preferences.</param>
internal sealed class PreferencesStore(string path) : IPreferencesStore
{
    private readonly JsonSerializerOptions options = new() { WriteIndented = true, RespectNullableAnnotations = true };

    /// <inheritdoc />
    public Preferences Current { get; private set; } = new();

    /// <inheritdoc />
    public async Task Load(CancellationToken cancellation = default)
    {
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            string json = await File.ReadAllTextAsync(path, cancellation);
            Current = JsonSerializer.Deserialize<Preferences>(json, options) ?? new();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            Current = new();
        }
    }

    /// <inheritdoc />
    public async Task Save(Preferences preferences, CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(preferences, options), cancellation);
        Current = preferences;
    }
}
