using System.Net.Http.Json;
using Starlights.Modules.Identity.Features.Antiforgery;

namespace Starlights.Integration.Eventing;

internal sealed class BrowserClientHandler(HttpClient browser, Uri origin) : HttpMessageHandler
{
    internal static void ValidateOrigin(Uri address, Uri origin)
    {
        if (!address.IsAbsoluteUri || address.Scheme != origin.Scheme
            || address.IdnHost != origin.IdnHost || address.Port != origin.Port
            || address.UserInfo.Length != 0)
        {
            throw new InvalidOperationException("Notification requests must remain on the integration host's origin.");
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var address = request.RequestUri ?? throw new InvalidOperationException("A notification request has no address.");
        ValidateOrigin(address, origin);
        using var forwarded = new HttpRequestMessage(request.Method, address)
        {
            Version = request.Version,
            VersionPolicy = request.VersionPolicy
        };
        foreach (var header in request.Headers)
        {
            forwarded.Headers.Add(header.Key, header.Value);
        }
        if (request.Content is not null)
        {
            forwarded.Content = new ByteArrayContent(await request.Content.ReadAsByteArrayAsync(cancellationToken));
            foreach (var header in request.Content.Headers)
            {
                forwarded.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }
        if (request.Method != HttpMethod.Get && request.Method != HttpMethod.Head && request.Method != HttpMethod.Options)
        {
            var token = await browser.GetFromJsonAsync<AntiforgeryResponse>(
                new Uri(origin, "/api/identity/antiforgery"), cancellationToken)
                ?? throw new InvalidOperationException("The antiforgery response is missing.");
            forwarded.Headers.Add(token.HeaderName, token.RequestToken);
        }
        return await browser.SendAsync(forwarded, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }
}
