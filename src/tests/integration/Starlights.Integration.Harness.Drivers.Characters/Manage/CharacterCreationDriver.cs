using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Starlights.Integration.Authentication;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;

namespace Starlights.Integration.Drivers.Characters.Manage;

/// <summary>
/// Creates Characters through the current HTTP API.
/// </summary>
public sealed class CharacterCreationDriver(BrowserRequestHandler writes, IntegrationTestContext testContext) : IDriver
{
    /// <summary>
    /// Creates a Character and returns its identifier after validating the response.
    /// </summary>
    public async Task<Guid> Create(HttpClient browser, CreateCharacterRequest request)
    {
        using var response = await CreateRaw(browser, request);
        testContext.CancellationToken.ThrowIfCancellationRequested();
        if (response.StatusCode != HttpStatusCode.Created)
        {
            var body = await response.Content.ReadAsStringAsync(testContext.CancellationToken);
            throw new HttpRequestException(
                $"Character creation expected HTTP 201 Created, but received {(int)response.StatusCode} {response.StatusCode}: {body}",
                null,
                response.StatusCode);
        }

        CreateCharacterResponse? created;
        try
        {
            created = await response.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException("Character creation returned a malformed response.", exception);
        }

        if (created is null || created.Id == Guid.Empty)
        {
            throw new InvalidOperationException("Character creation returned a response without a valid Character ID.");
        }

        return created.Id;
    }

    /// <summary>
    /// Sends a creation request and returns the unvalidated response for the caller to dispose.
    /// </summary>
    public Task<HttpResponseMessage> CreateRaw(HttpClient browser, CreateCharacterRequest request)
    {
        return writes.PostJson(browser, "/api/characters", request);
    }
}
