namespace Markwardt.OllamaControlPanel.Models;

/// <summary>A <c>Key=Value</c> line of a systemd unit file.</summary>
internal sealed record UnitDirective
{
    /// <summary>The section containing the line, without brackets.</summary>
    public required string Section { get; init; }

    /// <summary>The directive name.</summary>
    public required string Key { get; init; }

    /// <summary>The unparsed text after the equals sign.</summary>
    public required string Value { get; init; }
}
