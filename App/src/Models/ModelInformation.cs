namespace Markwardt.OllamaControlPanel.Models;

/// <summary>The detailed information Ollama reports for one model.</summary>
internal sealed record ModelInformation
{
    /// <summary>The Modelfile that describes the model.</summary>
    public string? Modelfile { get; init; }

    /// <summary>The default parameters set by the Modelfile.</summary>
    public string? Parameters { get; init; }

    /// <summary>The prompt template.</summary>
    public string? Template { get; init; }

    /// <summary>Formats the information as readable text.</summary>
    /// <returns>The text.</returns>
    public string Describe()
    {
        StringBuilder text = new();
        Append("Parameters", Parameters);
        Append("Template", Template);
        Append("Modelfile", Modelfile);
        return text.Length == 0 ? "No details reported." : text.ToString().TrimEnd();

        void Append(string title, string? body)
        {
            if (!string.IsNullOrWhiteSpace(body))
            {
                text.Append("== ").Append(title).Append(" ==\n").Append(body.TrimEnd()).Append("\n\n");
            }
        }
    }
}
