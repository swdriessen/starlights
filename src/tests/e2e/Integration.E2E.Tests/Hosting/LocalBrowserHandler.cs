namespace Starlights.Integration.E2E.Tests.Hosting;

/// <summary>
/// Keeps cookies as a browser does on localhost, where Secure cookies are accepted over HTTP.
/// </summary>
internal sealed class LocalBrowserHandler() : DelegatingHandler(new SocketsHttpHandler { UseCookies = false })
{
    private readonly Dictionary<string, string> _cookies = new(StringComparer.Ordinal);

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (_cookies.Count > 0)
        {
            request.Headers.Add("Cookie", string.Join("; ", _cookies.Select(cookie => $"{cookie.Key}={cookie.Value}")));
        }

        var response = await base.SendAsync(request, cancellationToken);
        if (response.Headers.TryGetValues("Set-Cookie", out var values))
        {
            foreach (var value in values)
            {
                var cookie = value.Split(';', 2)[0].Split('=', 2);
                _cookies[cookie[0]] = cookie[1];
            }
        }

        return response;
    }
}
