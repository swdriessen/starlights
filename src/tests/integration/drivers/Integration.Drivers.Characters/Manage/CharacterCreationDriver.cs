using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Starlights.Integration.Authentication;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;
using Starlights.Modules.Characters.Endpoints.Characters.GetCharacterDetails;
using Starlights.Modules.Characters.Endpoints.Characters.GetCharacters;

namespace Starlights.Integration.Drivers.Characters.Manage;

/// <summary>
/// Creates and reads Characters through the current HTTP API.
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

    /// <summary>
    /// Gets an owned Character by identifier after validating the response.
    /// </summary>
    public async Task<CharacterDetailsDataModel> GetCharacter(HttpClient browser, Guid characterId)
    {
        using var response = await GetCharacterRaw(browser, characterId);
        testContext.CancellationToken.ThrowIfCancellationRequested();
        if (response.StatusCode != HttpStatusCode.OK)
        {
            var body = await response.Content.ReadAsStringAsync(testContext.CancellationToken);
            throw new HttpRequestException(
                $"Character retrieval expected HTTP 200 OK, but received {(int)response.StatusCode} {response.StatusCode}: {body}",
                null,
                response.StatusCode);
        }

        GetCharacterDetailsResponse? details;
        try
        {
            details = await response.Content.ReadFromJsonAsync<GetCharacterDetailsResponse>(testContext.CancellationToken);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException("Character retrieval returned a malformed response.", exception);
        }

        if (details?.Character is null)
        {
            throw new InvalidOperationException("Character retrieval returned a response without Character details.");
        }

        if (details.Character.CharacterId != characterId)
        {
            throw new InvalidOperationException(
                $"Character retrieval returned Character '{details.Character.CharacterId}' for requested Character '{characterId}'.");
        }

        return details.Character;
    }

    /// <summary>
    /// Sends a Character retrieval request and returns the unvalidated response for the caller to dispose.
    /// </summary>
    public Task<HttpResponseMessage> GetCharacterRaw(HttpClient browser, Guid characterId)
    {
        return browser.GetAsync($"/api/characters/{characterId}", testContext.CancellationToken);
    }
}
