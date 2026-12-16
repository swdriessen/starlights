using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Starlights.Integration.Authentication;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;
using Starlights.Modules.Characters.Endpoints.Characters.GetCharacterDetails;
using Starlights.Modules.Characters.Endpoints.Characters.GetCharacters;

namespace Starlights.Integration.Drivers.Characters.Manage;

/// <summary>
/// Creates and reads Characters and records build Choices through the current HTTP API.
/// </summary>
public sealed class CharacterCreationDriver(
    BrowserRequestHandler writes,
    IntegrationTestContext testContext,
    CharacterCreationDriverContext context) : IDriver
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
    /// Creates a standalone driver with its own creation context.
    /// </summary>
    public CharacterCreationDriver(BrowserRequestHandler writes, IntegrationTestContext testContext)
        : this(writes, testContext, new CharacterCreationDriverContext())
    {
    }

    /// <summary>
    /// Creates a Character using the default DND5E5 SRD content and returns its identifier.
    /// </summary>
    public Task<Guid> Create(HttpClient browser, string name)
    {
        return Create(browser, new CreateCharacterRequest
        {
            Name = name,
            RulesetId = "DND5E5",
            PackId = "srd-5.2.1",
            PackVersion = "0.2.0",
            CharacterElementId = "srd521:character:default"
        });
    }

    /// <summary>
    /// Creates a Character and remembers and returns its identifier after validating the response.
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

        context.LastCreatedCharacterId = created.Id;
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
    /// Gets the most recently created Character.
    /// </summary>
    public Task<CharacterDetailsDataModel> GetCharacter(HttpClient browser)
    {
        return GetCharacter(browser, CurrentCharacterId);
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
    /// Gets all pages of the authenticated owner's Character summaries.
    /// </summary>
    public async Task<IReadOnlyList<CharacterDetailsDataModel>> GetCharacters(HttpClient browser)
    {
        var characters = new List<CharacterDetailsDataModel>();
        var offset = 0;
        while (true)
        {
            var page = await GetCharactersPage(browser, offset);
            foreach (var character in page.Characters)
            {
                if (character is null || character.CharacterId == Guid.Empty || string.IsNullOrWhiteSpace(character.Name))
                {
                    throw new InvalidOperationException("Character collection returned an invalid Character summary.");
                }

                characters.Add(character);
            }

            if (page.NextOffset is null)
            {
                return characters;
            }

            if (page.NextOffset <= offset)
            {
                throw new InvalidOperationException(
                    $"Character collection returned invalid next offset {page.NextOffset} after offset {offset}.");
            }

            offset = page.NextOffset.Value;
        }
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

    private async Task<CharacterPage> GetCharactersPage(HttpClient browser, int offset)
    {
        using var response = await browser.GetAsync($"/api/characters?offset={offset}", testContext.CancellationToken);
        testContext.CancellationToken.ThrowIfCancellationRequested();
        if (response.StatusCode != HttpStatusCode.OK)
        {
            var body = await response.Content.ReadAsStringAsync(testContext.CancellationToken);
            throw new HttpRequestException(
                $"Character collection expected HTTP 200 OK, but received {(int)response.StatusCode} {response.StatusCode}: {body}",
                null,
                response.StatusCode);
        }

        CharacterPage? page;
        try
        {
            page = await response.Content.ReadFromJsonAsync<CharacterPage>(testContext.CancellationToken);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException("Character collection returned a malformed response.", exception);
        }

        if (page?.Characters is null)
        {
            throw new InvalidOperationException("Character collection returned a response without Character summaries.");
        }

        return page;
    }

    private sealed class CharacterPage
    {
        public required List<CharacterDetailsDataModel?> Characters { get; init; }

        public required int? NextOffset { get; init; }
    }
}
