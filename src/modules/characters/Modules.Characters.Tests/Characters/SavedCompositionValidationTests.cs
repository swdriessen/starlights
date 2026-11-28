using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using AwesomeAssertions;
using Starlights.RuleSets.DND5E5.Abilities;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class SavedCompositionValidationTests
{
    [TestMethod]
    public void Constructors_PreserveArgumentExceptionContractsForMalformedInputs()
    {
        var unsupportedStage = () => new BuildPart("unsupported-stage");
        unsupportedStage.Should().Throw<ArgumentException>().WithParameterName("stage");
        new BuildPart("awaiting-choices").Stage.Should().Be("awaiting-choices");
        var nullStage = () => new BuildPart(null!);
        nullStage.Should().Throw<ArgumentException>().WithParameterName("stage");

        var missingBuild = () => new CharacterComposition(null!);
        missingBuild.Should().Throw<ArgumentException>().WithParameterName("build");

        var unsupportedMethod = () => new AbilityGeneration("unsupported-method", []);
        unsupportedMethod.Should().Throw<ArgumentException>();
        var nullMethod = () => new AbilityGeneration(null!, []);
        nullMethod.Should().Throw<ArgumentException>();
        var nullRolls = () => new AbilityGeneration("standard-array", null!);
        nullRolls.Should().Throw<ArgumentNullException>().WithParameterName("rolls");
        var invalidRollCount = () => new AbilityGeneration("application-rolls", []);
        invalidRollCount.Should().Throw<ArgumentException>();
        AbilityRoll[] rolls =
        [
            null!,
            new([1, 1, 1, 1]),
            new([1, 1, 1, 1]),
            new([1, 1, 1, 1]),
            new([1, 1, 1, 1]),
            new([1, 1, 1, 1])
        ];
        var nullRollEntry = () => new AbilityGeneration("physical-dice", rolls);
        nullRollEntry.Should().Throw<ArgumentException>();

        var nullDice = () => new AbilityRoll(null!);
        nullDice.Should().Throw<ArgumentNullException>().WithParameterName("dice");
        var invalidDiceCount = () => new AbilityRoll([1, 2, 3]);
        invalidDiceCount.Should().Throw<ArgumentException>().WithParameterName("dice");
        var invalidDie = () => new AbilityRoll([0, 1, 1, 1]);
        invalidDie.Should().Throw<ArgumentException>().WithParameterName("dice");
    }

    [TestMethod]
    public void PublicJsonRoundTrips_HonorDefaultWebAndCustomNamingOptions()
    {
        var rolls = new AbilityGeneration("application-rolls",
        [
            new([6, 6, 6, 1]), new([5, 5, 5, 1]), new([4, 4, 4, 1]),
            new([3, 3, 3, 1]), new([2, 2, 2, 1]), new([1, 1, 1, 1])
        ]);
        var nonemptyFacts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int>(), [], null, null, rolls);
        var optionsCases = new (string Name, JsonSerializerOptions Options, string Build, string Stage,
            string Facts, string Generation, string Method, string Roll, string Dice, string Total)[]
        {
            ("default", new JsonSerializerOptions(), "Build", "Stage", "Facts", "AbilityGeneration",
                "Method", "Rolls", "Dice", "Total"),
            ("web", new JsonSerializerOptions(JsonSerializerDefaults.Web), "build", "stage", "facts",
                "abilityGeneration", "method", "rolls", "dice", "total"),
            ("custom", new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
                PropertyNameCaseInsensitive = true
            }, "build", "stage", "facts", "ability_generation", "method", "rolls", "dice", "total")
        };

        foreach (var testCase in optionsCases)
        {
            var partJson = JsonSerializer.Serialize(new BuildPart("awaiting-choices"), testCase.Options);
            using (var partDocument = JsonDocument.Parse(partJson))
            {
                partDocument.RootElement.GetProperty(testCase.Stage).GetString().Should().Be("awaiting-choices");
            }

            var part = JsonSerializer.Deserialize<BuildPart>(partJson, testCase.Options);
            part!.Stage.Should().Be("awaiting-choices");

            foreach (var facts in new[] { BuildFacts.Empty, nonemptyFacts })
            {
                var composition = new CharacterComposition(new BuildPart("awaiting-choices"), facts);
                var json = JsonSerializer.Serialize(composition, testCase.Options);
                using (var document = JsonDocument.Parse(json))
                {
                    var root = document.RootElement;
                    root.GetProperty(testCase.Build).GetProperty(testCase.Stage).GetString()
                        .Should().Be("awaiting-choices");
                    var generation = root.GetProperty(testCase.Facts).GetProperty(testCase.Generation);
                    generation.GetProperty(testCase.Method).GetString()
                        .Should().Be(facts.AbilityGeneration.Method);
                    var persistedRolls = generation.GetProperty(testCase.Roll);
                    persistedRolls.GetArrayLength().Should().Be(facts.AbilityGeneration.Rolls.Count);
                    if (persistedRolls.GetArrayLength() > 0)
                    {
                        persistedRolls[0].GetProperty(testCase.Dice).GetArrayLength().Should().Be(4);
                        persistedRolls[0].GetProperty(testCase.Total).GetInt32()
                            .Should().Be(facts.AbilityGeneration.Rolls[0].Total);
                    }
                }

                var restored = JsonSerializer.Deserialize<CharacterComposition>(json, testCase.Options)!;
                restored.Build.Stage.Should().Be("awaiting-choices");
                restored.Facts!.AbilityGeneration.Method.Should().Be(facts.AbilityGeneration.Method);
                restored.Facts.AbilityGeneration.Rolls.Select(roll => roll.Dice)
                    .Should().BeEquivalentTo(facts.AbilityGeneration.Rolls.Select(roll => roll.Dice));
                restored.Facts.AbilityGeneration.Rolls.Select(roll => roll.Total)
                    .Should().Equal(facts.AbilityGeneration.Rolls.Select(roll => roll.Total));

                if (testCase.Name == "custom" && facts.AbilityGeneration.Rolls.Count > 0)
                {
                    var foldedJson = UppercasePropertyNames(json,
                        "build", "stage", "facts", "choices", "inputs", "receipts", "armor_id",
                        "weapon_id", "ability_generation", "method", "rolls", "dice", "total",
                        "option_overrides", "source_ids");
                    var folded = JsonSerializer.Deserialize<CharacterComposition>(foldedJson, testCase.Options)!;
                    folded.Build.Stage.Should().Be("awaiting-choices");
                    folded.Facts!.AbilityGeneration.Rolls.Select(roll => roll.Total)
                        .Should().Equal(facts.AbilityGeneration.Rolls.Select(roll => roll.Total));
                }
            }
        }

        const string preChangeWebBuildPart = """{"stage":"awaiting-choices"}""";
        JsonSerializer.Deserialize<BuildPart>(preChangeWebBuildPart,
                new JsonSerializerOptions(JsonSerializerDefaults.Web))!
            .Stage.Should().Be("awaiting-choices");
        const string preChangeWebComposition = """
            {"build":{"stage":"awaiting-choices"},"facts":{"choices":{},"inputs":{},"receipts":[],
            "armorId":null,"weaponId":null,"abilityGeneration":{"method":"application-rolls","rolls":[
            {"dice":[6,6,6,1],"total":18},{"dice":[5,5,5,1],"total":15},
            {"dice":[4,4,4,1],"total":12},{"dice":[3,3,3,1],"total":9},
            {"dice":[2,2,2,1],"total":6},{"dice":[1,1,1,1],"total":3}]},
            "optionOverrides":{},"sourceIds":null}}
            """;
        var oldWebComposition = JsonSerializer.Deserialize<CharacterComposition>(preChangeWebComposition,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        oldWebComposition.Facts!.AbilityGeneration.Rolls.Select(roll => roll.Total)
            .Should().Equal(18, 15, 12, 9, 6, 3);
        var rewrittenWebComposition = JsonSerializer.Serialize(oldWebComposition,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        JsonSerializer.Deserialize<CharacterComposition>(rewrittenWebComposition,
                new JsonSerializerOptions(JsonSerializerDefaults.Web))!
            .Facts!.AbilityGeneration.Rolls.Select(roll => roll.Total).Should().Equal(18, 15, 12, 9, 6, 3);

        JsonSerializer.Deserialize<BuildPart>(
                """{"Stage":"awaiting-choices","Ignored":"legacy-compatible"}""")!.Stage
            .Should().Be("awaiting-choices");
        JsonSerializer.Deserialize<BuildPart>(
                """{"Stage":"unsupported-stage","Stage":"awaiting-choices"}""")!.Stage
            .Should().Be("awaiting-choices");
        JsonSerializer.Serialize<BuildPart?>(null).Should().Be("null");
        JsonSerializer.Deserialize<BuildPart>("null").Should().BeNull();

        const string duplicateMethod = """
            {"Build":{"Stage":"awaiting-choices"},"Facts":{"Choices":{},"Inputs":{},"Receipts":[],
            "ArmorId":null,"WeaponId":null,"AbilityGeneration":{"Method":"unsupported-method",
            "Method":"standard-array","Rolls":[],"Ignored":"legacy-compatible"}}}
            """;
        JsonSerializer.Deserialize<CharacterComposition>(duplicateMethod)!.Facts!
            .AbilityGeneration.Method.Should().Be("standard-array");

        var publicReadOnlyTotal = CompositionWithPersistedRolls().ToJsonString().Replace(
            "\"Total\":18", "\"Total\":\"ignored-read-only-value\"", StringComparison.Ordinal);
        JsonSerializer.Deserialize<CharacterComposition>(publicReadOnlyTotal)!.Facts!
            .AbilityGeneration.Rolls[0].Total.Should().Be(18);
    }

    [TestMethod]
    public void PublicJsonRoundTrips_HonorStrictNumberHandlingAndCallerRollConverters()
    {
        var composition = new CharacterComposition(new BuildPart("awaiting-choices"),
            new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
                new Dictionary<string, int>(), [], null, null,
                new AbilityGeneration("application-rolls",
                [
                    new([6, 6, 6, 1]), new([5, 5, 5, 1]), new([4, 4, 4, 1]),
                    new([3, 3, 3, 1]), new([2, 2, 2, 1]), new([1, 1, 1, 1])
                ])));

        var strictNumberOptions = new JsonSerializerOptions
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowDuplicateProperties = false,
            RespectRequiredConstructorParameters = true,
            NumberHandling = JsonNumberHandling.WriteAsString | JsonNumberHandling.AllowReadingFromString
        };
        var numberJson = JsonSerializer.Serialize(composition, strictNumberOptions);
        using (var numberDocument = JsonDocument.Parse(numberJson))
        {
            numberDocument.RootElement.GetProperty("Facts").GetProperty("AbilityGeneration")
                .GetProperty("Rolls")[0].GetProperty("Total").GetString().Should().Be("18");
        }

        var numberRoundTrip = JsonSerializer.Deserialize<CharacterComposition>(numberJson, strictNumberOptions)!;
        numberRoundTrip.Facts!.AbilityGeneration.Rolls.Select(roll => roll.Total)
            .Should().Equal(18, 15, 12, 9, 6, 3);

        var unsupportedStage = () => JsonSerializer.Deserialize<BuildPart>(
            """{"Stage":"unsupported-stage"}""", strictNumberOptions);
        unsupportedStage.Should().Throw<ArgumentException>();

        var publicNullOverrides = JsonNode.Parse(JsonSerializer.Serialize(composition))!.AsObject();
        publicNullOverrides["Facts"]!["OptionOverrides"] = null;
        JsonSerializer.Deserialize<CharacterComposition>(publicNullOverrides.ToJsonString())!
            .Facts!.OptionOverrides.Should().BeEmpty();

        var customRollOptions = new JsonSerializerOptions();
        customRollOptions.Converters.Add(new CompactAbilityRollJsonConverter());
        var customJson = JsonSerializer.Serialize(composition, customRollOptions);
        using (var customDocument = JsonDocument.Parse(customJson))
        {
            var roll = customDocument.RootElement.GetProperty("Facts").GetProperty("AbilityGeneration")
                .GetProperty("Rolls")[0];
            roll.GetProperty("faces").GetString().Should().Be("6,6,6,1");
            roll.TryGetProperty("Dice", out _).Should().BeFalse();
        }

        var customRoundTrip = JsonSerializer.Deserialize<CharacterComposition>(customJson, customRollOptions)!;
        customRoundTrip.Facts!.AbilityGeneration.Rolls.Select(roll => roll.Dice)
            .Should().BeEquivalentTo(composition.Facts!.AbilityGeneration.Rolls.Select(roll => roll.Dice));
        customRoundTrip.Facts.AbilityGeneration.Rolls.Select(roll => roll.Total)
            .Should().Equal(18, 15, 12, 9, 6, 3);
    }

    [TestMethod]
    public void Rehydration_TypesMalformedBuildAndAbilityFactsBeforeTheyCanEscape()
    {
        var malformedCases = new (string Name, Action<JsonObject> Corrupt)[]
        {
            ("null Build", json => json["Build"] = null),
            ("unsupported stage", json => json["Build"]!["Stage"] = "unsupported-stage"),
            ("null stage", json => json["Build"]!["Stage"] = null),
            ("null AbilityGeneration", json => json["Facts"]!["AbilityGeneration"] = null),
            ("null generation method", json => json["Facts"]!["AbilityGeneration"]!["Method"] = null),
            ("unsupported generation method", json =>
                json["Facts"]!["AbilityGeneration"]!["Method"] = "unsupported-method"),
            ("null retained rolls", json => json["Facts"]!["AbilityGeneration"]!["Rolls"] = null),
            ("invalid retained roll count", json =>
                json["Facts"]!["AbilityGeneration"]!["Rolls"] =
                    new JsonArray(JsonNode.Parse("""{"Dice":[1,2,3,4]}"""))),
            ("null retained roll entry", json =>
                json["Facts"]!["AbilityGeneration"]!["Rolls"] = new JsonArray
                {
                    null,
                    JsonNode.Parse("""{"Dice":[1,2,3,4]}"""),
                    JsonNode.Parse("""{"Dice":[1,2,3,4]}"""),
                    JsonNode.Parse("""{"Dice":[1,2,3,4]}"""),
                    JsonNode.Parse("""{"Dice":[1,2,3,4]}"""),
                    JsonNode.Parse("""{"Dice":[1,2,3,4]}""")
                }),
            ("null retained dice", json =>
                json["Facts"]!["AbilityGeneration"]!["Rolls"] =
                    new JsonArray(JsonNode.Parse("""{"Dice":null}"""))),
            ("invalid retained dice count", json =>
                json["Facts"]!["AbilityGeneration"]!["Rolls"] =
                    new JsonArray(JsonNode.Parse("""{"Dice":[1,2,3]}"""))),
            ("invalid die value", json =>
                json["Facts"]!["AbilityGeneration"]!["Rolls"] =
                    new JsonArray(JsonNode.Parse("""{"Dice":[0,1,1,1]}""")))
        };

        foreach (var (name, corrupt) in malformedCases)
        {
            var json = NewCompositionJson();
            corrupt(json);

            var rehydrate = () => DeserializeSavedComposition(json.ToJsonString());
            rehydrate.Should().Throw<InvalidSavedBuildCompositionException>(name);
        }
    }

    [TestMethod]
    public void StrictPersistedReader_KeepsPascalCaseAndRejectsUnknownOrDuplicateMembers()
    {
        var json = NewCompositionJson();
        using var document = JsonDocument.Parse(json.ToJsonString());
        document.RootElement.TryGetProperty("Build", out var build).Should().BeTrue();
        build.TryGetProperty("Stage", out _).Should().BeTrue();
        document.RootElement.GetProperty("Facts").TryGetProperty("AbilityGeneration", out _).Should().BeTrue();

        var duplicate = CompositionWithPersistedRolls().ToJsonString().Replace(
            "\"Method\":\"application-rolls\"",
            "\"Method\":\"unsupported-method\",\"Method\":\"application-rolls\"", StringComparison.Ordinal);
        var deserializeDuplicate = () => DeserializeSavedComposition(duplicate);
        deserializeDuplicate.Should().Throw<JsonException>();

        var duplicateStage = NewCompositionJson().ToJsonString().Replace(
            "\"Stage\":\"awaiting-choices\"",
            "\"Stage\":\"unsupported-stage\",\"Stage\":\"awaiting-choices\"", StringComparison.Ordinal);
        var deserializeDuplicateStage = () => DeserializeSavedComposition(duplicateStage);
        deserializeDuplicateStage.Should().Throw<JsonException>();

        var unknown = NewCompositionJson();
        unknown["Facts"]!["Unexpected"] = true;
        var deserializeUnknown = () => DeserializeSavedComposition(unknown.ToJsonString());
        deserializeUnknown.Should().Throw<JsonException>();

        var unknownGeneration = CompositionWithPersistedRolls();
        unknownGeneration["Facts"]!["AbilityGeneration"]!["Unexpected"] = true;
        var deserializeUnknownGeneration = () => DeserializeSavedComposition(unknownGeneration.ToJsonString());
        deserializeUnknownGeneration.Should().Throw<JsonException>();
    }

    [TestMethod]
    public void Rehydration_AcceptsPersistedAbilityRollTotalsAndRoundTripsCurrentSerialization()
    {
        var json = CompositionWithPersistedRolls();
        var composition = DeserializeSavedComposition(json.ToJsonString());
        var rolls = composition.Facts!.AbilityGeneration.Rolls;
        rolls.Select(roll => roll.Total).Should().Equal(18, 15, 12, 9, 6, 3);

        var serialized = JsonSerializer.Serialize(composition, composition.GetType());
        var serializedNode = JsonNode.Parse(serialized)!.AsObject();
        var serializedRolls = serializedNode["Facts"]!["AbilityGeneration"]!["Rolls"]!.AsArray();
        serializedRolls.Should().HaveCount(6);
        serializedRolls.Select(roll => roll!["Total"]!.GetValue<int>())
            .Should().Equal(18, 15, 12, 9, 6, 3);

        var roundTripped = DeserializeSavedComposition(serialized);
        var serializedAgain = JsonSerializer.Serialize(roundTripped, roundTripped.GetType());
        JsonNode.DeepEquals(JsonNode.Parse(serialized), JsonNode.Parse(serializedAgain)).Should().BeTrue();
        roundTripped.Facts!.AbilityGeneration.Rolls.Select(roll => roll.Total)
            .Should().Equal(18, 15, 12, 9, 6, 3);
    }

    [TestMethod]
    public void Rehydration_RejectsMalformedAbilityRollTotalsAndDuplicateMembers()
    {
        var wrongType = CompositionWithPersistedRolls();
        wrongType["Facts"]!["AbilityGeneration"]!["Rolls"]![0]!["Total"] = "eighteen";
        var deserializeWrongType = () => DeserializeSavedComposition(wrongType.ToJsonString());
        deserializeWrongType.Should().Throw<JsonException>();

        var inconsistentTotal = CompositionWithPersistedRolls();
        inconsistentTotal["Facts"]!["AbilityGeneration"]!["Rolls"]![0]!["Total"] = 17;
        var deserializeInconsistentTotal = () =>
            DeserializeSavedComposition(inconsistentTotal.ToJsonString());
        deserializeInconsistentTotal.Should().Throw<InvalidSavedBuildCompositionException>();

        var duplicateTotal = CompositionWithPersistedRolls().ToJsonString().Replace(
            "\"Total\":18", "\"Total\":18,\"Total\":18", StringComparison.Ordinal);
        var deserializeDuplicateTotal = () => DeserializeSavedComposition(duplicateTotal);
        deserializeDuplicateTotal.Should().Throw<JsonException>();

        var duplicateDice = CompositionWithPersistedRolls().ToJsonString().Replace(
            "\"Dice\":[6,6,6,1],\"Total\":18",
            "\"Dice\":[6,6,6,1],\"Dice\":[6,6,6,1],\"Total\":18", StringComparison.Ordinal);
        var deserializeDuplicateDice = () => DeserializeSavedComposition(duplicateDice);
        deserializeDuplicateDice.Should().Throw<JsonException>();
    }

    [TestMethod]
    public void MissingOverridesAndGenerationKeepLegacyDefaultsButExplicitEmptyIsPreserved()
    {
        var directNull = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int>(), [], null, null, optionOverrides: null);
        directNull.OptionOverrides.Should().BeEmpty();

        var missing = NewCompositionJson();
        missing["Facts"]!.AsObject().Remove("OptionOverrides");
        missing["Facts"]!.AsObject().Remove("AbilityGeneration");

        var legacy = DeserializeSavedComposition(missing.ToJsonString());
        legacy.Facts!.OptionOverrides.Should().BeEmpty();
        legacy.Facts.AbilityGeneration.Method.Should().Be("standard-array");

        var explicitEmpty = NewCompositionJson();
        explicitEmpty["Facts"]!["OptionOverrides"] = new JsonObject();
        var empty = DeserializeSavedComposition(explicitEmpty.ToJsonString());
        empty.Facts!.OptionOverrides.Should().BeEmpty();

        var explicitNull = NewCompositionJson();
        explicitNull["Facts"]!["OptionOverrides"] = null;
        var nullValue = DeserializeSavedComposition(explicitNull.ToJsonString());
        nullValue.Facts!.OptionOverrides.Should().BeNull();
        var structuralValidate = () => new Ruleset().Validate(nullValue);
        structuralValidate.Should().NotThrow();

        var wrongType = NewCompositionJson();
        wrongType["Facts"]!["OptionOverrides"] = "not-a-map";
        var deserializeWrongType = () => DeserializeSavedComposition(wrongType.ToJsonString());
        deserializeWrongType.Should().Throw<JsonException>();
    }

    [TestMethod]
    public void WrongJsonTokenTypesRemainJsonErrorsForTheNarrowAdapterBoundary()
    {
        var decodeNullRoot = () => new Ruleset().DeserializePersistedComposition("null");
        decodeNullRoot.Should().Throw<JsonException>();
        var decodeWrongRoot = () => new Ruleset().DeserializePersistedComposition("[]");
        decodeWrongRoot.Should().Throw<JsonException>();

        var wrongTypeCases = new (string Name, Action<JsonObject> Corrupt)[]
        {
            ("build stage token", json => json["Build"]!["Stage"] = 42),
            ("OptionOverrides token", json => json["Facts"]!["OptionOverrides"] = "not-a-map"),
            ("AbilityGeneration token", json => json["Facts"]!["AbilityGeneration"] = "not-an-object"),
            ("generation method token", json => json["Facts"]!["AbilityGeneration"]!["Method"] = 42),
            ("rolls token", json => json["Facts"]!["AbilityGeneration"]!["Rolls"] = 42),
            ("dice token", json =>
                json["Facts"]!["AbilityGeneration"]!["Rolls"] =
                    new JsonArray(JsonNode.Parse("""{"Dice":"not-an-array"}""")))
        };

        foreach (var (name, corrupt) in wrongTypeCases)
        {
            var json = NewCompositionJson();
            corrupt(json);

            var rehydrate = () => DeserializeSavedComposition(json.ToJsonString());
            rehydrate.Should().Throw<JsonException>(name);
        }
    }

    [TestMethod]
    public void DndDecoder_PreservesInitializationOnlyNullFacts()
    {
        const string legacy = """{"Build":{"Stage":"awaiting-choices"},"Facts":null}""";

        var restored = (CharacterComposition)new Ruleset().DeserializePersistedComposition(legacy);

        restored.Build.Stage.Should().Be("awaiting-choices");
        restored.Facts.Should().BeNull();
    }

    private static CharacterComposition DeserializeSavedComposition(string json)
        => (CharacterComposition)new Ruleset().DeserializePersistedComposition(json);

    private static string UppercasePropertyNames(string json, params string[] names)
    {
        foreach (var name in names)
        {
            json = json.Replace($"\"{name}\"", $"\"{name.ToUpperInvariant()}\"", StringComparison.Ordinal);
        }

        return json;
    }

    private static JsonObject NewCompositionJson()
    {
        var composition = new CharacterComposition(new BuildPart("awaiting-choices"), BuildFacts.Empty);
        return JsonNode.Parse(JsonSerializer.Serialize(composition, composition.GetType()))!.AsObject();
    }

    private static JsonObject CompositionWithPersistedRolls()
    {
        var composition = NewCompositionJson();
        composition["Facts"]!["AbilityGeneration"] = JsonNode.Parse(
            """{"Method":"application-rolls","Rolls":[{"Dice":[6,6,6,1],"Total":18},{"Dice":[5,5,5,1],"Total":15},{"Dice":[4,4,4,1],"Total":12},{"Dice":[3,3,3,1],"Total":9},{"Dice":[2,2,2,1],"Total":6},{"Dice":[1,1,1,1],"Total":3}]}""");
        return composition;
    }

    private sealed class CompactAbilityRollJsonConverter : JsonConverter<AbilityRoll>
    {
        public override AbilityRoll Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var faces = document.RootElement.GetProperty("faces").GetString()!;
            var dice = faces.Split(',').Select(face => int.Parse(face, System.Globalization.CultureInfo.InvariantCulture))
                .ToArray();
            return new AbilityRoll(dice);
        }

        public override void Write(Utf8JsonWriter writer, AbilityRoll value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            writer.WriteString("faces", string.Join(",", value.Dice));
            writer.WriteEndObject();
        }
    }
}
