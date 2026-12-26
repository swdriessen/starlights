using System.Text.Json;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Starlights.Cli;

internal static class BrowserSmoke
{
    private const string _humanFighterPackVersion = "1.9.0";
    private const string _humanFighterPackOptionText = "Human Fighter/Soldier and authored Fighter progression subset v" + _humanFighterPackVersion;
    private const string _humanFighterPackId = "srd-5.2.1-fighter-authored";
    private const string _humanFighterCharacterElementId = "srd521:character:authored-fighter";
    private const string _humanFighterName = "Smoke2 Human Fighter";

    private static ILocator Button(IPage page, string name)
    {
        return page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });
    }

    internal static async Task<string> RegisterAccountAsync(
        IBrowser browser, string builderUrl, Uri mailpitUrl, string password, string? videoPath, int resolution,
        CancellationToken cancellationToken)
    {
        await using var recording = await BrowserRecording.StartAsync(browser, videoPath, resolution, ignoreHttpsErrors: true);
        var page = recording.Page;
        page.SetDefaultTimeout(30_000);
        var username = "smoke-" + Guid.NewGuid().ToString("N");
        var email = username + "@example.test";
        Console.Error.WriteLine("Registering and confirming a verification account through the account UI.");
        await page.GotoAsync(new Uri(new Uri(builderUrl), "/account/register").AbsoluteUri);
        await page.GetByLabel("Username", new() { Exact = true }).FillAsync(username);
        await page.GetByLabel("Email address").FillAsync(email);
        await page.GetByLabel("Password").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Register", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Status).WaitForAsync();

        var link = await ReadConfirmationLinkAsync(mailpitUrl, email, cancellationToken);
        await page.GotoAsync(link.AbsoluteUri);
        await page.GetByLabel("Password").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Confirm email", Exact = true }).ClickAsync();
        await page.GetByText("Email confirmed. Please sign in.").WaitForAsync();
        return username;
    }

    private static async Task<Uri> ReadConfirmationLinkAsync(Uri mailpitUrl, string email, CancellationToken cancellationToken)
    {
        using var client = new HttpClient { BaseAddress = mailpitUrl };
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(TimeSpan.FromSeconds(60));
        while (true)
        {
            var search = await client.GetFromJsonAsync<JsonElement>(
                $"/api/v1/search?query={Uri.EscapeDataString($"to:{email}")}", budget.Token);
            foreach (var item in search.GetProperty("messages").EnumerateArray())
            {
                var message = await client.GetFromJsonAsync<JsonElement>(
                    $"/api/v1/message/{item.GetProperty("ID").GetString()}", budget.Token);
                var text = message.GetProperty("Text").GetString() ?? string.Empty;
                var match = Regex.Match(text, @"https?://\S+");
                if (match.Success && Uri.TryCreate(match.Value, UriKind.Absolute, out var link))
                {
                    return link;
                }
            }
            await Task.Delay(TimeSpan.FromMilliseconds(250), budget.Token);
        }
    }

    internal static async Task VerifyLoginAsync(IBrowser browser, string url, string username, string password, string? videoPath, int resolution)
    {
        await using var recording = await BrowserRecording.StartAsync(browser, videoPath, resolution);
        var page = recording.Page;
        Console.Error.WriteLine("Signing in through the real builder UI.");
        await page.GotoAsync(url);
        await SignInAsync(page, username, password);
        Console.Error.WriteLine("Signing out and verifying the sign-in screen.");
        await Button(page, "Sign out").ClickAsync();
        await Button(page, "Sign in").WaitForAsync();
        Console.Error.WriteLine("Signing in again with the same account.");
        await SignInAsync(page, username, password);
    }

    internal static async Task VerifyLoginAndCreateCharacterAsync(IBrowser browser, string url, string username, string password, string? videoPath, int resolution)
    {
        await using var recording = await BrowserRecording.StartAsync(browser, videoPath, resolution);
        var page = recording.Page;
        page.SetDefaultTimeout(30_000);
        Console.Error.WriteLine("Signing in, signing out, and signing in again through the real builder UI.");
        await page.GotoAsync(url);
        await SignInAsync(page, username, password);
        await Button(page, "Sign out").ClickAsync();
        await Button(page, "Sign in").WaitForAsync();
        await SignInAsync(page, username, password);

        Console.Error.WriteLine("Creating a level 3 Human Fighter with the Soldier background.");
        var characterId = await CreateHumanFighterCharacterAsync(page, url);
        await SetHumanFighterAbilityScoresAsync(page, characterId);
        await ChooseFighterAsync(page, url, characterId);
        await ChooseHumanSoldierOptionsAsync(page, characterId);
        await ClaimHumanFighterEquipmentAsync(page, url, characterId);
        await AdvanceFighterToLevel3Async(page, characterId);
        await VerifySavedHumanFighterAsync(page, url, characterId);
    }

    private static async Task<string> CreateHumanFighterCharacterAsync(IPage page, string url)
    {
        var createUrl = new Uri(new Uri(url), "/characters/create").AbsoluteUri;
        await page.GotoAsync(createUrl);
        await page.GetByRole(AriaRole.Textbox, new() { Name = "Character name", Exact = true })
            .FillAsync(_humanFighterName);
        var packOption = page.Locator("#character-ruleset option")
            .Filter(new() { HasText = _humanFighterPackOptionText });
        await packOption.WaitForAsync(new() { State = WaitForSelectorState.Attached });
        var packValue = await packOption.GetAttributeAsync("value")
            ?? throw new InvalidOperationException("The Human Fighter/Soldier content option has no value.");
        await page.Locator("#character-ruleset").SelectOptionAsync(packValue);
        var creation = page.WaitForResponseAsync(response =>
            response.Request.Method == "POST"
            && new Uri(response.Url).AbsolutePath == "/api/characters");
        await Button(page, "Create character").ClickAsync();
        var created = await creation;
        if (created.Status != 201)
        {
            throw new InvalidOperationException($"Character creation returned HTTP {created.Status}: {await created.TextAsync()}");
        }
        using var createdJson = JsonDocument.Parse(await created.TextAsync());
        var characterId = createdJson.RootElement.GetProperty("id").GetString();
        if (string.IsNullOrWhiteSpace(characterId))
        {
            throw new InvalidOperationException("Character creation returned no Character ID.");
        }
        return characterId;
    }

    private static async Task SetHumanFighterAbilityScoresAsync(IPage page, string characterId)
    {
        await PostCharacterAsync(page, characterId, "ability-generation",
            new { method = "physical-dice", confirmReplacement = true });
        await PostCharacterAsync(page, characterId, "ability-scores",
            new { inputs = new { strength = 13, dexterity = 13, constitution = 14, intelligence = 12, wisdom = 10, charisma = 8 } });
    }

    private static async Task ChooseFighterAsync(IPage page, string url, string characterId)
    {
        await page.GotoAsync(new Uri(new Uri(url), $"/characters/{characterId}").AbsoluteUri);
        await page.GetByRole(AriaRole.Button, new() { Name = "Class" }).First.ClickAsync();
        var fighterSaved = page.WaitForResponseAsync(response =>
            response.Request.Method == "POST"
            && new Uri(response.Url).AbsolutePath == $"/api/characters/{characterId}/choices");
        await page.GetByRole(AriaRole.Button, new() { Name = "Choose Fighter for " }).ClickAsync();
        await RequireStatusAsync(fighterSaved, "Choosing Fighter");
    }

    private static async Task ChooseHumanSoldierOptionsAsync(IPage page, string characterId)
    {
        await ChooseAsync(page, characterId, "/class/srd521:class:fighter/skills",
            "srd521:skill:insight", "srd521:skill:survival");
        await ChooseAsync(page, characterId, "/background", "srd521:background:soldier");
        await ChooseAsync(page, characterId, "/size", "srd521:size:medium");
        await ChooseAsync(page, characterId, "/ability-increases", "srd521:soldier-increases:str-con");
        await ChooseAsync(page, characterId, "/skillful", "srd521:skill:perception");
        await ChooseAsync(page, characterId, "/gaming-set", "srd521:gaming-set:dice");
        await ChooseAsync(page, characterId, "/versatile", "srd521:origin-feat:alert");
        await ChooseAsync(page, characterId, "/languages", "srd521:language:dwarvish", "srd521:language:elvish");
        await ChooseAsync(page, characterId, "/weapon-masteries",
            "srd521:mastery:spear", "srd521:mastery:maul", "srd521:mastery:greatclub");
        await ChooseAsync(page, characterId, "/fighting-style", "srd521:fighting-style:defense");
        await ChooseAsync(page, characterId, "/class/srd521:class:fighter/equipment", "srd521:fighter-package:a");
        await ChooseAsync(page, characterId, "/background/srd521:background:soldier/equipment", "srd521:soldier-package:a");
    }

    private static async Task ClaimHumanFighterEquipmentAsync(IPage page, string url, string characterId)
    {
        var build = await ReadBuildAsync(page, characterId);
        var packages = build.GetProperty("selections").EnumerateArray()
            .Where(selection => selection.GetProperty("id").GetString()!.EndsWith("/equipment", StringComparison.Ordinal))
            .Select(selection => selection.GetProperty("id").GetString()!)
            .ToArray();
        if (packages.Length != 2)
        {
            throw new InvalidOperationException($"Expected two starting equipment packages, found {packages.Length}.");
        }
        foreach (var selectionId in packages)
        {
            await PostCharacterAsync(page, characterId, "equipment-claims", new { selectionId });
        }

        await page.GotoAsync(new Uri(new Uri(url), $"/characters/{characterId}/build").AbsoluteUri);
        await page.GetByRole(AriaRole.Button, new() { Name = "Equipment" }).First.ClickAsync();
        var armor = page.GetByLabel("Wear armor", new() { Exact = true });
        await armor.WaitForAsync();
        var equipmentSaved = page.WaitForResponseAsync(response =>
            response.Request.Method == "POST"
            && new Uri(response.Url).AbsolutePath == $"/api/characters/{characterId}/equipment");
        await armor.SelectOptionAsync(new SelectOptionValue { Label = "Chain Mail" });
        await RequireStatusAsync(equipmentSaved, "Wearing Chain Mail");
    }

    private static async Task AdvanceFighterToLevel3Async(IPage page, string characterId)
    {
        var advancement = await ReadAdvancementBuildAsync(page, characterId);
        var activeEntries = advancement.GetProperty("entries").EnumerateArray()
            .Where(entry => entry.GetProperty("active").GetBoolean())
            .ToArray();
        if (activeEntries.Length != 1 || activeEntries[0].GetProperty("level").GetInt32() != 1)
        {
            throw new InvalidOperationException("The new Human Fighter does not have one active level 1 class entry.");
        }
        await PostCharacterAsync(page, characterId, "authored-advancement/gains", new
        {
            expectedContent = new
            {
                packId = _humanFighterPackId,
                packVersion = _humanFighterPackVersion,
                characterElementId = _humanFighterCharacterElementId
            },
            entryId = activeEntries[0].GetProperty("entryId").GetGuid(),
            targetLevel = 3,
            newGains = new[]
            {
                new { attainedLevel = 2, method = "fixed", rawInput = 6 },
                new { attainedLevel = 3, method = "fixed", rawInput = 6 }
            }
        });
        await ChooseAsync(page, characterId, "/subclass", "srd521:subclass:champion");
    }

    private static async Task VerifySavedHumanFighterAsync(IPage page, string url, string characterId)
    {
        await page.GotoAsync(new Uri(new Uri(url), "/characters").AbsoluteUri);
        await page.GetByRole(AriaRole.Link, new() { Name = _humanFighterName, Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Heading, new() { Name = _humanFighterName, Exact = true }).WaitForAsync();
        await page.WaitForFunctionAsync(
            """
            async id => {
                try {
                    const response = await fetch(`/api/characters/${id}/build`);
                    if (!response.ok) return false;
                    const build = await response.json();
                    return build.sheetReady || build.status === "failed";
                } catch (error) {
                    if (error instanceof TypeError && error.message === "Failed to fetch") return false;
                    throw error;
                }
            }
            """,
            characterId,
            new() { Timeout = 90_000 });
        var build = await ReadBuildAsync(page, characterId);
        if (!build.GetProperty("sheetReady").GetBoolean())
        {
            throw new InvalidOperationException("The saved Character sheet did not become ready.");
        }
        var content = build.GetProperty("content");
        if (content.GetProperty("packId").GetString() != _humanFighterPackId
            || content.GetProperty("packVersion").GetString() != _humanFighterPackVersion
            || content.GetProperty("characterElementId").GetString() != _humanFighterCharacterElementId)
        {
            throw new InvalidOperationException("The reopened Character is not bound to the Human Fighter/Soldier content.");
        }
        RequireChoice(build, "/class", "srd521:class:fighter");
        RequireChoice(build, "/background", "srd521:background:soldier");
        RequireChoice(build, "/subclass", "srd521:subclass:champion");
        var humanEntries = build.GetProperty("sheet").GetProperty("entries").EnumerateArray()
            .Select(entry => entry.GetProperty("name").GetString());
        if (!humanEntries.Contains("Resourceful", StringComparer.Ordinal))
        {
            throw new InvalidOperationException("The saved Character sheet is missing the Human Resourceful trait.");
        }

        var advancement = await ReadAdvancementBuildAsync(page, characterId);
        var activeEntries = advancement.GetProperty("entries").EnumerateArray()
            .Where(entry => entry.GetProperty("active").GetBoolean())
            .ToArray();
        if (activeEntries.Length != 1 || activeEntries[0].GetProperty("level").GetInt32() != 3)
        {
            throw new InvalidOperationException("The reopened Human Fighter is not at level 3.");
        }
        Console.Error.WriteLine("Reopened the saved level 3 Human Fighter with Soldier background and Champion subclass.");
    }

    private static async Task ChooseAsync(IPage page, string characterId, string suffix, params string[] answers)
    {
        var build = await ReadBuildAsync(page, characterId);
        var selections = build.GetProperty("selections").EnumerateArray()
            .Where(selection => selection.GetProperty("id").GetString()!.EndsWith(suffix, StringComparison.Ordinal))
            .ToArray();
        if (selections.Length != 1)
        {
            throw new InvalidOperationException($"Expected one Character selection ending in '{suffix}', found {selections.Length}.");
        }
        var selectionId = selections[0].GetProperty("id").GetString()
            ?? throw new InvalidOperationException($"Character selection ending in '{suffix}' has no ID.");
        await PostCharacterAsync(page, characterId, "choices", new { selectionId, answers });
    }

    private static async Task<JsonElement> ReadBuildAsync(IPage page, string characterId)
    {
        return await page.EvaluateAsync<JsonElement>(
            """
            async id => {
                const response = await fetch(`/api/characters/${id}/build`);
                if (!response.ok) throw new Error(`Reading Character build returned HTTP ${response.status}: ${await response.text()}`);
                return response.json();
            }
            """,
            characterId);
    }

    private static async Task<JsonElement> ReadAdvancementBuildAsync(IPage page, string characterId)
    {
        return await page.EvaluateAsync<JsonElement>(
            """
            async id => {
                const response = await fetch(`/api/characters/${id}/authored-advancement/build`);
                if (!response.ok) throw new Error(`Reading class advancement returned HTTP ${response.status}: ${await response.text()}`);
                return response.json();
            }
            """,
            characterId);
    }

    private static async Task PostCharacterAsync(IPage page, string characterId, string operation, object payload)
    {
        await page.EvaluateAsync<JsonElement>(
            """
            async ({ characterId, operation, payload }) => {
                const buildResponse = await fetch(`/api/characters/${characterId}/build`);
                if (!buildResponse.ok) throw new Error(`Reading Character build returned HTTP ${buildResponse.status}: ${await buildResponse.text()}`);
                const build = await buildResponse.json();
                const tokenResponse = await fetch("/api/identity/antiforgery");
                if (!tokenResponse.ok) throw new Error(`Reading antiforgery token returned HTTP ${tokenResponse.status}: ${await tokenResponse.text()}`);
                const token = await tokenResponse.json();
                const response = await fetch(`/api/characters/${characterId}/${operation}`, {
                    method: "POST",
                    headers: { "Content-Type": "application/json", [token.headerName]: token.requestToken },
                    body: JSON.stringify({ ...payload, expectedRevision: build.revision, operationId: crypto.randomUUID() })
                });
                if (!response.ok) throw new Error(`${operation} returned HTTP ${response.status}: ${await response.text()}`);
                return response.json();
            }
            """,
            new { characterId, operation, payload });
    }

    private static async Task RequireStatusAsync(Task<IResponse> responseTask, string operation)
    {
        var response = await responseTask;
        if (response.Status != 200)
        {
            throw new InvalidOperationException($"{operation} returned HTTP {response.Status}: {await response.TextAsync()}");
        }
    }

    private static void RequireChoice(JsonElement build, string suffix, string expectedAnswer)
    {
        var selections = build.GetProperty("selections").EnumerateArray()
            .Where(selection => selection.GetProperty("id").GetString()!.EndsWith(suffix, StringComparison.Ordinal))
            .ToArray();
        if (selections.Length != 1
            || !selections[0].GetProperty("answers").EnumerateArray()
                .Any(answer => answer.GetString() == expectedAnswer))
        {
            throw new InvalidOperationException($"The reopened Character is missing the expected choice '{expectedAnswer}'.");
        }
    }

    private static async Task SignInAsync(IPage page, string username, string password)
    {
        await page.GetByRole(AriaRole.Textbox, new() { Name = "Username", Exact = true }).FillAsync(username);
        await page.GetByRole(AriaRole.Textbox, new() { Name = "Password", Exact = true }).FillAsync(password);
        await Button(page, "Sign in").ClickAsync();
        await Button(page, "Sign out").WaitForAsync();
    }
}
