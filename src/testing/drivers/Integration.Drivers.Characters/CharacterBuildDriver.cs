using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Starlights.Integration.Authentication;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.Integration.Drivers.Characters;

/// <summary>
/// Reads Character builds and records build Choices through the current HTTP API.
/// </summary>
public sealed class CharacterBuildDriver(
    BrowserRequestHandler writes,
    IntegrationTestContext testContext,
    CharactersDriverContext context) : IDriver
{
    private Guid CurrentCharacterId
    {
        get
        {
            if (context.LastCreatedCharacterId is not { } characterId)
            {
                throw new InvalidOperationException("No Character has been created in this driver context.");
            }

            return characterId;
        }
    }

    /// <summary>
    /// Reads an owned Character's authoritative build through the HTTP API.
    /// </summary>
    public async Task<CharacterBuildResponse> GetBuild(HttpClient browser, Guid characterId)
    {
        using var response = await browser.GetAsync($"/api/characters/{characterId}/build", testContext.CancellationToken);
        return await ReadBuildResponse(response, characterId, "Character build retrieval");
    }

    /// <summary>
    /// Reads the authoritative build of the most recently created Character.
    /// </summary>
    public Task<CharacterBuildResponse> GetBuild(HttpClient browser)
    {
        return GetBuild(browser, CurrentCharacterId);
    }

    /// <summary>
    /// Records a revision-checked Choice and returns its authoritative build response.
    /// </summary>
    public async Task<CharacterBuildResponse> RecordChoice(HttpClient browser, Guid characterId, RecordCharacterChoiceRequest request)
    {
        using var response = await writes.PostJson(browser, $"/api/characters/{characterId}/choices", request);
        return await ReadBuildResponse(response, characterId, "Character choice recording");
    }

    /// <summary>
    /// Changes an owned Character's Ability Generation Method through the HTTP API.
    /// </summary>
    public async Task<CharacterBuildResponse> ChangeAbilityGeneration(
        HttpClient browser, Guid characterId, ChangeCharacterAbilityGenerationRequest request)
    {
        using var response = await writes.PostJson(browser, $"/api/characters/{characterId}/ability-generation", request);
        return await ReadBuildResponse(response, characterId, "Ability Generation Method change");
    }

    /// <summary>
    /// Sends an Ability Generation Method change and returns the unvalidated response for the caller to dispose.
    /// </summary>
    public Task<HttpResponseMessage> ChangeAbilityGenerationRaw(
        HttpClient browser, Guid characterId, ChangeCharacterAbilityGenerationRequest request)
    {
        return writes.PostJson(browser, $"/api/characters/{characterId}/ability-generation", request);
    }

    /// <summary>
    /// Replaces the specified Character's recorded Ability Base Scores.
    /// </summary>
    public async Task<CharacterBuildResponse> AssignAbilityScores(
        HttpClient browser, Guid characterId, AssignCharacterAbilitiesRequest request)
    {
        using var response = await writes.PostJson(browser, $"/api/characters/{characterId}/ability-scores", request);
        return await ReadBuildResponse(response, characterId, "Ability Base Score assignment");
    }

    private async Task<CharacterBuildResponse> ReadBuildResponse(HttpResponseMessage response, Guid characterId, string operation)
    {
        testContext.CancellationToken.ThrowIfCancellationRequested();
        if (response.StatusCode != HttpStatusCode.OK)
        {
            var body = await response.Content.ReadAsStringAsync(testContext.CancellationToken);
            throw new HttpRequestException(
                $"{operation} expected HTTP 200 OK, but received {(int)response.StatusCode} {response.StatusCode}: {body}",
                null,
                response.StatusCode);
        }

        CharacterBuildResponse? build;
        try
        {
            build = await response.Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"{operation} returned a malformed response.", exception);
        }

        if (build is null)
        {
            throw new InvalidOperationException($"{operation} returned no Character build.");
        }

        if (build.CharacterId != characterId)
        {
            throw new InvalidOperationException(
                $"{operation} returned Character '{build.CharacterId}' for requested Character '{characterId}'.");
        }

        return build;
    }
}
