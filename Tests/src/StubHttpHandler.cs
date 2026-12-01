namespace Markwardt.OllamaControlPanel.Tests;

/// <summary>Answers HTTP requests from a function and records them.</summary>
/// <param name="respond">Produces the status and body for a request path.</param>
internal sealed class StubHttpHandler(Func<string, (HttpStatusCode Status, string Body)> respond) : HttpMessageHandler
{
    /// <summary>The requests seen, as method, path and body.</summary>
    public List<(string Method, string Path, string Body)> Requests { get; } = [];

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string path = request.RequestUri!.AbsolutePath;
        Requests.Add((request.Method.Method, path, request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken)));
        (HttpStatusCode status, string body) = respond(path);
        return new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
