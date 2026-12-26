using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using Starlights.Modules.Identity.Features.Antiforgery;

namespace Starlights.Integration.Authentication;

/// <summary>
/// Sends browser writes with a per-browser antiforgery token.
/// </summary>
public sealed class BrowserRequestHandler(IntegrationTestContext testContext)
{
    private readonly ConditionalWeakTable<HttpClient, AntiforgeryTokenState> _tokens = new();

    /// <summary>
    /// Sends a JSON POST and returns a response owned by the caller.
    /// </summary>
    public Task<HttpResponseMessage> PostJson(HttpClient browser, string path, object body)
    {
        return Write(browser, path, HttpMethod.Post, body);
    }

    /// <summary>
    /// Sends a DELETE and returns a response owned by the caller.
    /// </summary>
    public Task<HttpResponseMessage> Delete(HttpClient browser, string path)
    {
        return Write(browser, path, HttpMethod.Delete, null);
    }

    private async Task<HttpResponseMessage> Write(HttpClient browser, string path, HttpMethod method, object? body)
    {
        var token = await GetAntiforgeryToken(browser);
        using var request = new HttpRequestMessage(method, path);
        if (method == HttpMethod.Post)
        {
            request.Content = JsonContent.Create(body);
        }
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
