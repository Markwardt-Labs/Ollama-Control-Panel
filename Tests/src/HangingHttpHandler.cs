namespace Markwardt.OllamaControlPanel.Tests;

/// <summary>Never answers, until the request is cancelled.</summary>
internal sealed class HangingHttpHandler : HttpMessageHandler
{
    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return new(HttpStatusCode.OK);
    }
}
