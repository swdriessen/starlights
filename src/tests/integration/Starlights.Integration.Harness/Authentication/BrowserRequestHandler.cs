using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using Starlights.Modules.Identity.Features.Antiforgery;

namespace Starlights.Integration.Authentication;

/// <summary>
/// Sends browser JSON writes with a per-browser antiforgery token.
/// </summary>
public sealed class BrowserRequestHandler(IntegrationTestContext testContext)
{
    private readonly ConditionalWeakTable<HttpClient, AntiforgeryTokenState> _tokens = new();

    /// <summary>
    /// Sends a JSON POST and returns a response owned by the caller.
    /// </summary>
    public async Task<HttpResponseMessage> PostJson(HttpClient browser, string path, object body)
    {
        var token = await GetAntiforgeryToken(browser);
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add(token.HeaderName, token.RequestToken);
        return await browser.SendAsync(request, testContext.CancellationToken);
    }

    /// <summary>
    /// Clears the cached antiforgery token for the specified browser.
    /// </summary>
    public async Task ClearAntiforgeryToken(HttpClient browser)
    {
        var state = _tokens.GetValue(browser, _ => new AntiforgeryTokenState());
        await state.Gate.WaitAsync(testContext.CancellationToken);
        try
        {
            state.Token = null;
        }
        finally
        {
            state.Gate.Release();
        }
    }

    private async Task<AntiforgeryResponse> GetAntiforgeryToken(HttpClient browser)
    {
        var state = _tokens.GetValue(browser, _ => new AntiforgeryTokenState());
        await state.Gate.WaitAsync(testContext.CancellationToken);
        try
        {
            state.Token ??= await browser.GetFromJsonAsync<AntiforgeryResponse>(
                "/api/identity/antiforgery", testContext.CancellationToken)
                ?? throw new InvalidOperationException("Missing antiforgery token.");
            return state.Token;
        }
        finally
        {
            state.Gate.Release();
        }
    }
}
