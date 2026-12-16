using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.Integration.Drivers.Rulesets;

/// <summary>
/// Reads the available Character creation options through the application API.
/// </summary>
public sealed class RulesetDriver(IntegrationTestContext testContext) : IDriver
{
    /// <summary>
    /// Finds a single creation option by its exact, case-sensitive content pack name.
    /// Returns null if no option matches.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// More than one creation option has the specified pack name.
    /// </exception>
    public async Task<RulesetOptionResponse?> GetRulesetByPackName(HttpClient browser, string packName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packName);

        var options = await GetRulesets(browser);
        return options.SingleOrDefault(option => option.PackName == packName);
    }

    /// <summary>
    /// Gets the creation options available to the authenticated browser.
    /// </summary>
    public async Task<IReadOnlyList<RulesetOptionResponse>> GetRulesets(HttpClient browser)
    {
        using var response = await browser.GetAsync("/api/characters/rulesets", testContext.CancellationToken);
        testContext.CancellationToken.ThrowIfCancellationRequested();
        if (response.StatusCode != HttpStatusCode.OK)
        {
            var body = await response.Content.ReadAsStringAsync(testContext.CancellationToken);
            throw new HttpRequestException(
                $"Ruleset options expected HTTP 200 OK, but received {(int)response.StatusCode} {response.StatusCode}: {body}",
                null,
                response.StatusCode);
        }

        List<RulesetOptionResponse?>? options;
        try
        {
            options = await response.Content.ReadFromJsonAsync<List<RulesetOptionResponse?>>(testContext.CancellationToken);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException("Ruleset options returned a malformed response.", exception);
        }

        if (options is null)
        {
            throw new InvalidOperationException("Ruleset options returned a response without an options array.");
        }

        var result = new List<RulesetOptionResponse>(options.Count);
        foreach (var option in options)
        {
            if (option is null || string.IsNullOrWhiteSpace(option.RulesetId)
                || string.IsNullOrWhiteSpace(option.Name) || string.IsNullOrWhiteSpace(option.PackName)
                || option.Content is null || string.IsNullOrWhiteSpace(option.Content.PackId)
                || string.IsNullOrWhiteSpace(option.Content.PackVersion)
                || string.IsNullOrWhiteSpace(option.Content.CharacterElementId))
            {
                throw new InvalidOperationException("Ruleset options returned an incomplete creation option.");
            }

            result.Add(option);
        }

        return result;
    }
}
