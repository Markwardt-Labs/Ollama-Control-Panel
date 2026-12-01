namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="SettingCatalog"/>, which must stay consistent with <see cref="SettingsValidator"/>.</summary>
public sealed class SettingCatalogTests
{
    private readonly SettingCatalog catalog = new();

    /// <summary>Every setting is a distinct, described Ollama variable.</summary>
    [Fact]
    public void DefinitionsAreDistinctAndDescribed()
    {
        Assert.Equal(catalog.Definitions.Count, catalog.Definitions.Select(definition => definition.Name).Distinct().Count());
        Assert.All(catalog.Definitions, definition =>
        {
            Assert.Matches("^[A-Z][A-Z0-9_]+$", definition.Name);
            Assert.False(string.IsNullOrWhiteSpace(definition.Title));
            Assert.False(string.IsNullOrWhiteSpace(definition.Description));
            Assert.False(string.IsNullOrWhiteSpace(definition.DefaultText));
        });
    }

    /// <summary>Every value the editors offer is one the validator accepts, so the lists cannot offer a failing choice.</summary>
    [Fact]
    public void OfferedChoicesPassValidation()
    {
        SettingsValidator validator = new(catalog);
        ServiceConfiguration configuration = new() { ManagedPath = "/m.conf", FirstUnprivilegedPort = 1024 };

        foreach (SettingDefinition definition in catalog.Definitions.Where(definition => definition.Choices.Count > 0))
        {
            foreach (string choice in definition.Choices)
            {
                IReadOnlyList<SettingsProblem> problems = validator.Validate([new() { Name = definition.Name, Value = choice }], configuration);

                Assert.True(problems.Count == 0, $"{definition.Name}={choice}: {string.Join(' ', problems.Select(problem => problem.Message))}");
            }
        }
    }
}
