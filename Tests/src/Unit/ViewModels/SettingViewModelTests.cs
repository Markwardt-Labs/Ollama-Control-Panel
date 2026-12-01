namespace Markwardt.OllamaControlPanel.Tests.Unit;

/// <summary>Tests of <see cref="SettingViewModel"/>.</summary>
public sealed class SettingViewModelTests
{
    private SettingViewModel Free()
        => new(new() { Name = "A", Title = "A", Description = "A", DefaultText = "its default" });

    private SettingViewModel Choice()
        => new(new() { Name = "C", Title = "C", Description = "C", DefaultText = "off", Choices = ["1", "0"] });

    private SourcedValue From(string file, string value)
        => new() { Value = value, Source = $"/d/{file}" };

    /// <summary>The list editor cannot erase a free text value.</summary>
    [Fact]
    public void HiddenChoiceListCannotClearText()
    {
        SettingViewModel setting = Free();
        setting.Value = "keep";

        void Choose(string? choice)
            => setting.SelectedChoice = choice;

        Choose(null);
        Choose(string.Empty);

        Assert.Equal("keep", setting.Value);
        Assert.Null(setting.SelectedChoice);
    }

    /// <summary>Choosing from the list sets the value, and clearing the choice goes back to blank.</summary>
    [Fact]
    public void ChoosingSetsTheValue()
    {
        SettingViewModel setting = Choice();

        setting.SelectedChoice = "1";
        Assert.Equal("1", setting.Value);
        Assert.Equal("1", setting.SelectedChoice);

        setting.SelectedChoice = string.Empty;
        Assert.Equal(string.Empty, setting.Value);
        Assert.True(setting.HasChoices);
        Assert.Equal(["", "1", "0"], setting.Choices);
    }

    /// <summary>Only fields this application sets are marked as changed.</summary>
    [Fact]
    public void IsModifiedWhenItHasValue()
    {
        SettingViewModel setting = Free();
        List<string?> changed = [];
        setting.PropertyChanged += (_, change) => changed.Add(change.PropertyName);

        Assert.False(setting.IsModified);
        setting.Value = " ";
        Assert.False(setting.IsModified);
        setting.Value = "1";

        Assert.True(setting.IsModified);
        Assert.Contains(nameof(SettingViewModel.IsModified), changed);
    }

    /// <summary>A blank field says what applies instead: another file's value, or the Ollama default.</summary>
    [Fact]
    public void ShowExplainsWhatAppliesWhenBlank()
    {
        SettingViewModel setting = Free();

        setting.Show(new() { ManagedPath = "/m.conf" });
        Assert.Equal("If blank: Ollama default, its default", setting.FallbackText);

        setting.Show(new() { ManagedPath = "/m.conf", Inherited = new Dictionary<string, SourcedValue> { ["A"] = From("limits.conf", "2m") } });
        Assert.Equal("If blank: 2m (from limits.conf)", setting.FallbackText);
    }

    /// <summary>The field shows the value this application sets, and warns when a later file overrides it.</summary>
    [Fact]
    public void ShowFillsValueAndWarnsOfLaterFile()
    {
        SettingViewModel setting = Free();

        setting.Show(new()
        {
            ManagedPath = "/m.conf",
            Overrides = new Dictionary<string, string> { ["A"] = "mine" },
            Shadowing = new Dictionary<string, SourcedValue> { ["A"] = From("zzz.conf", "theirs") },
        });

        Assert.Equal("mine", setting.Value);
        Assert.Equal("No effect: zzz.conf is applied later and sets theirs.", setting.ShadowText);

        setting.Show(new() { ManagedPath = "/m.conf" });
        Assert.Equal(string.Empty, setting.ShadowText);
        Assert.Equal(string.Empty, setting.Value);
    }

    /// <summary>A value set by hand that is not among the offered choices stays selectable instead of being dropped.</summary>
    [Fact]
    public void HandSetValueStaysSelectable()
    {
        SettingViewModel setting = Choice();

        setting.Show(new() { ManagedPath = "/m.conf", Overrides = new Dictionary<string, string> { ["C"] = "true" } });

        Assert.Contains("true", setting.Choices);
        Assert.Equal("true", setting.SelectedChoice);
    }
}
