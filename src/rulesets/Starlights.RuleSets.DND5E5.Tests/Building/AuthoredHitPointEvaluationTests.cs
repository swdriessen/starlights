using AwesomeAssertions;
using System.Text.Json.Nodes;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Progression;
using Starlights.RuleSets.DND5E5.Abilities;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.RuleSets.DND5E5.Tests.Building;

[TestClass]
public sealed class AuthoredHitPointEvaluationTests
{
    [TestMethod]
    public void ProgressionSelection_RetainsSuppressesAndRestoresAnswersAcrossLevels()
    {
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var owner = elements.Single(item => item!["id"]!.GetValue<string>() == "test:class:umbra")!;
        owner["rules"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"choices","kind":"selection","options":{"type":"test-choice"},
             "countByProgression":{"subject":"current-or-nearest","progression":"class-level",
               "thresholds":[{"atLeast":1,"count":3},{"atLeast":4,"count":4}]}}
            """));
        foreach (var name in new[] { "a", "b", "c", "d" })
        {
            elements.Add(JsonNode.Parse($$"""
                {"id":"test:choice:{{name}}","name":"{{name}}","type":"test-choice",
                 "ruleset":"DND5E5","source":"test:source",
                 "rules":[{"id":"effect","kind":"statistic",
                   "target":{"subject":"character","statistic":"test-{{name}}"},
                   "operation":"increase","value":1}]}
                """));
        }
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var rules = new BuildRules(pack, key.Content, new Ruleset(new AuthoredCapabilityKeys([key])));
        const string classDecision = "test:character:one/class";
        const string decision = "test:character:one/class/test:class:umbra/choices";
        string[] selected = ["test:choice:a", "test:choice:b", "test:choice:c", "test:choice:d"];
        var entryId = Guid.NewGuid();
        var gains = Enumerable.Range(1, 4).Select(level => new AuthoredHitPointGain(Guid.NewGuid(), entryId,
            "vitality", "test:feature:vitality", level, level == 1 ? "automatic-starting" : "fixed",
            level == 1 ? null : 5, null, "accepted", 3, level == 1 ? 11 : 8)).ToArray();
        CharacterComposition AtLevel(int level)
        {
            var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>
            {
                [classDecision] = ["test:class:umbra"],
                [decision] = selected
            }, new Dictionary<string, int> { ["intelligence"] = 16, ["constitution"] = 8, ["dexterity"] = 10 },
                [], null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
            {
                AuthoredAdvancement = new(1, [new(entryId, "test:class:umbra", classDecision, level, true)], gains)
            };
            return new(new BuildPart("awaiting-choices"), facts);
        }

        var atFour = rules.View(AtLevel(4));
        atFour.Selections.Single(item => item.Id == decision).Count.Should().Be(4);
        atFour.Occurrences.Count(item => item.Element.Type == "test-choice").Should().Be(4);
        var below = AtLevel(3);
        var atThree = rules.View(below);
        var retained = atThree.Selections.Single(item => item.Id == decision);
        retained.Count.Should().Be(3);
        retained.Answers.Should().Equal(selected);
        retained.AnswerStatuses.Should().OnlyContain(item => item.State == AnswerState.Invalid);
        atThree.Occurrences.Should().NotContain(item => item.Element.Type == "test-choice");
        atThree.CompletionIssues.Should().Contain(item => item.Code == "decision.excess");
        var corrected = rules.RecordChoice(below, decision, selected[..3]);
        var afterCorrection = rules.View(corrected);
        afterCorrection.Selections.Single(item => item.Id == decision).Answers.Should().Equal(selected[..3]);
        afterCorrection.Occurrences.Count(item => item.Element.Type == "test-choice").Should().Be(3);
        rules.View(AtLevel(4)).Occurrences.Count(item => item.Element.Type == "test-choice").Should().Be(4);
    }

    [TestMethod]
    public void ProviderGraph_DoesNotReconstructOwnerThroughIncompleteFeat()
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var root = elements.Single(item => item!["id"]!.GetValue<string>() == "test:character:one")!;
        root["rules"]!.AsArray().Add(JsonNode.Parse(
            """{"id":"incomplete","kind":"grant","target":"test:feat:incomplete"}"""));
        elements.Add(JsonNode.Parse("""
            {"id":"test:feat:incomplete","name":"Incomplete","type":"general-feat","ruleset":"DND5E5","source":"test:source",
             "properties":[{"kind":"feat-definition","category":"general","repeatability":{"kind":"once"},
             "prerequisite":{"kind":"none"},"effects":[]}],
             "rules":[{"id":"owner","kind":"grant","target":"test:rule:feat-owner"}]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:rule:feat-owner","name":"Feat owner","type":"rule","ruleset":"DND5E5","source":"test:source",
             "rules":[{"id":"class","kind":"selection","options":{"ids":["test:class:umbra"]}}]}
            """));
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key]));
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy,
            DndMechanicRegistry.CreateDefault());
        var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int>(), [], null, null, sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };

        // act - use the provider's actual owner-reconstruction graph.
        var graph = (BuildOccurrenceGraph)typeof(AuthoredAdvancementCapabilityProvider)
            .GetMethod("BuildGraph", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(provider, [facts])!;

        // assert
        graph.Occurrences.Should().NotContain(item => item.Element.Id == "test:feat:incomplete"
            || item.Element.Id == "test:rule:feat-owner");
        graph.UnsupportedFeats.Should().ContainSingle(item => item.ElementId == "test:feat:incomplete");
        Action capture = () => graph.CaptureOwner("test:character:one/incomplete/owner/class", key.CharacterElementId);
        capture.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void PersistedAuthoredEntryCannotRetainOwnerThroughIncompleteFeatDescendant()
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var root = elements.Single(item => item!["id"]!.GetValue<string>() == "test:character:one")!;
        root["rules"]!.AsArray().Add(JsonNode.Parse(
            """{"id":"incomplete","kind":"grant","target":"test:feat:incomplete"}"""));
        elements.Add(JsonNode.Parse("""
            {"id":"test:feat:incomplete","name":"Incomplete","type":"general-feat","ruleset":"DND5E5","source":"test:source",
             "properties":[{"kind":"feat-definition","category":"general","repeatability":{"kind":"once"},
             "prerequisite":{"kind":"none"},"effects":[]}],
             "rules":[{"id":"bonus","kind":"statistic","target":{"subject":"character","statistic":"incomplete-bonus"},"operation":"increase","value":1},
             {"id":"owner","kind":"grant","target":"test:rule:feat-owner"}]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:rule:feat-owner","name":"Feat owner","type":"rule","ruleset":"DND5E5","source":"test:source",
             "rules":[{"id":"class","kind":"selection","options":{"ids":["test:class:umbra"]}}]}
            """));
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key]));
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy,
            DndMechanicRegistry.CreateDefault());
        var entryId = Guid.NewGuid();
        var facts = new BuildFacts(
            new Dictionary<string, IReadOnlyList<string>>
            {
                ["test:character:one/incomplete/owner/class"] = ["test:class:umbra"]
            },
            new Dictionary<string, int>(), [], null, null, new AbilityGeneration("physical-dice", []),
            sourceIds: ["test:source"])
        {
            // Version 1 intentionally has no stored OwnerEvidence: the provider
            // must reconstruct authority from the actual current graph.
            AuthoredAdvancement = new(1,
                [new(entryId, "test:class:umbra", "test:character:one/incomplete/owner/class", 1, true)],
                [new(Guid.NewGuid(), entryId, "vitality", "test:feature:vitality", 1,
                    "automatic-starting", null, null, "pending", null, null)])
        };
        var retained = new CharacterComposition(new BuildPart("awaiting-choices"), facts);

        // act and assert - current persisted validation cannot derive this retained owner.
        Action validate = () => provider.ValidatePersistedComposition(retained);
        validate.Should().Throw<InvalidSavedBuildCompositionException>()
            .WithMessage("*retained authored entry lacks its real supported occurrence and Grant*");
    }

    [TestMethod]
    public void ConditionalGrantExclusion_UsesTypedOwnerRatherThanDisplayPath()
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var root = elements.Single(item => item!["id"]!.GetValue<string>() == "test:character:one")!;
        var declarations = root["rules"]!.AsArray();
        declarations.Remove(declarations.Single(item => item!["id"]!.GetValue<string>() == "class"));
        declarations.Add(JsonNode.Parse("""
            {"id":"p/q","kind":"grant","target":"test:rule:a",
             "requirement":{"subject":"character","abilityInput":"intelligence","atLeast":12}}
            """));
        declarations.Add(JsonNode.Parse("""
            {"id":"p","kind":"grant","target":"test:rule:c",
             "requirement":{"subject":"character","abilityInput":"constitution","atLeast":12}}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:rule:a","name":"Owner A","type":"rule","ruleset":"DND5E5","source":"test:source",
             "rules":[{"id":"class","kind":"selection","options":{"ids":["test:class:umbra"]}}]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:rule:c","name":"Intermediate C","type":"rule","ruleset":"DND5E5","source":"test:source",
             "rules":[{"id":"q","kind":"grant","target":"test:rule:b"}]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:rule:b","name":"Owner B","type":"rule","ruleset":"DND5E5","source":"test:source",
             "rules":[{"id":"class","kind":"selection","options":{"ids":["test:class:umbra"]}}]}
            """));
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var rules = new BuildRules(pack, new("test-pack", "1.0.0", "test:character:one"));
        var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int> { ["intelligence"] = 8, ["constitution"] = 16, ["dexterity"] = 10 },
            [], null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"]);

        // act
        var view = rules.View(new CharacterComposition(new BuildPart("awaiting-choices"), facts));

        // assert
        const string decision = "test:character:one/p/q/class";
        view.Selections.Single(selection => selection.Id == decision).Name.Should().Be("Owner B: class");
        view.CaptureOwner(decision, "test:character:one").Edges.Should().Equal(
            new AuthoredOwnerEdge("grant", "p", "test:rule:c"),
            new AuthoredOwnerEdge("grant", "q", "test:rule:b"));
        view.Occurrences.Select(occurrence => occurrence.Element.Id).Should().NotContain("test:rule:a");
    }

    [TestMethod]
    public void OwnerProvenance_PreservesRealNestedSelectionAnswer()
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var root = elements.Single(item => item!["id"]!.GetValue<string>() == "test:character:one")!;
        root["rules"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"x","kind":"grant","target":"test:rule:owner"}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:rule:owner","name":"Owner","type":"rule","ruleset":"DND5E5","source":"test:source",
             "rules":[{"id":"branch","kind":"selection","options":{"ids":["test:rule:child"]}}]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:rule:child","name":"Child","type":"rule","ruleset":"DND5E5","source":"test:source",
             "rules":[{"id":"class","kind":"selection","options":{"ids":["test:class:umbra"]}}]}
            """));
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var facts = new BuildFacts(
            new Dictionary<string, IReadOnlyList<string>> { ["test:character:one/x/branch"] = ["test:rule:child"] },
            new Dictionary<string, int>(), [], null, null, new AbilityGeneration("physical-dice", []),
            sourceIds: ["test:source"]);
        var graph = new BuildOccurrenceGraph(pack, BuildEvaluationIntent.FromCompositionFacts(facts, ["test:source"]),
            null, _ => false, _ => false);

        // act
        graph.Apply("test:character:one", "test:character:one", 0);
        var path = graph.CaptureOwner("test:character:one/x/branch/test:rule:child/class", "test:character:one");

        // assert
        path.Edges.Should().Equal(
            new AuthoredOwnerEdge("grant", "x", "test:rule:owner"),
            new AuthoredOwnerEdge("answer", "branch", "test:rule:child"));
        var rules = new BuildRules(pack, new("test-pack", "1.0.0", "test:character:one"), new Ruleset());
        var projected = rules.View(new CharacterComposition(new BuildPart("awaiting-choices"), facts));
        projected.CaptureOwner("test:character:one/x/branch/test:rule:child/class", "test:character:one")
            .SamePath(path).Should().BeTrue();
        AuthoredOwnerEvidence.Captured(path).ValidateDeclarations(pack,
            new("test-pack", "1.0.0", "test:character:one"), "test:class:umbra");
        var forged = new AuthoredOwnerPath("test:character:one",
            [new("grant", "x", "test:rule:owner"), new("answer", "other", "test:rule:child")], "class");
        Action validateForged = () => AuthoredOwnerEvidence.Captured(forged).ValidateDeclarations(pack,
            new("test-pack", "1.0.0", "test:character:one"), "test:class:umbra");
        validateForged.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void OwnerProvenance_DistinguishesGrantAndOptionWithIdenticalOccurrenceKeys()
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var root = elements.Single(item => item!["id"]!.GetValue<string>() == "test:character:one")!;
        root["rules"] = JsonNode.Parse("""
            [{"id":"x","kind":"grant","target":"test:rule:owner",
              "requirement":{"subject":"character","abilityInput":"intelligence","atLeast":12}}]
            """);
        root["characterOptions"] = JsonNode.Parse("""
            [{"id":"general","name":"General","offers":[{"id":"x","target":"test:rule:owner","defaultEnabled":false}]}]
            """);
        elements.Add(JsonNode.Parse("""
            {"id":"test:rule:owner","name":"Owner","type":"rule","ruleset":"DND5E5","source":"test:source",
             "rules":[{"id":"class","kind":"selection","options":{"ids":["test:class:umbra"]}},
               {"id":"extra","kind":"grant","target":"test:rule:extra"}]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:rule:extra","name":"Extra","type":"rule","ruleset":"DND5E5","source":"test:source","rules":[]}
            """));
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        BuildOccurrenceGraph Graph(int intelligence, bool option)
        {
            var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
                new Dictionary<string, int> { ["intelligence"] = intelligence }, [], null, null, null,
                sourceIds: ["test:source"]);
            var graph = new BuildOccurrenceGraph(pack, BuildEvaluationIntent.FromCompositionFacts(facts, ["test:source"]),
                null, _ => false, _ => false);
            graph.Apply("test:character:one", "test:character:one", 0);
            if (option)
            {
                var offer = pack.Elements["test:character:one"].CharacterOptions.Single().Offers.Single();
                graph.Apply(offer.TargetElementId, "test:character:one/option/x", 1,
                    key: OccurrenceKey.Grant(graph.OccurrenceKeys["test:character:one"], offer.Id, offer.TargetElementId),
                    isCharacterOption: true);
            }
            return graph;
        }

        // act
        var grant = Graph(16, false);
        var option = Graph(8, true);
        var grantOwner = grant.DecisionOrigins["test:character:one/x/class"].Owner;
        var optionOwner = option.DecisionOrigins["test:character:one/option/x/class"].Owner;

        // assert
        grantOwner.Should().Be(optionOwner);
        grant.EdgeProvenance(grantOwner).Should().Be(BuildOccurrenceGraph.EdgeKind.Grant);
        option.EdgeProvenance(optionOwner).Should().Be(BuildOccurrenceGraph.EdgeKind.Option);
        var grantPath = grant.CaptureOwner("test:character:one/x/class", "test:character:one");
        var optionPath = option.CaptureOwner("test:character:one/option/x/class", "test:character:one");
        grantPath.RootElementId.Should().Be("test:character:one");
        grantPath.DecisionRuleId.Should().Be("class");
        grantPath.Edges.Should().ContainSingle()
            .Which.Should().Be(new AuthoredOwnerEdge("grant", "x", "test:rule:owner"));
        optionPath.Edges.Should().ContainSingle()
            .Which.Should().Be(new AuthoredOwnerEdge("option", "x", "test:rule:owner"));
        grantPath.SamePath(optionPath).Should().BeFalse();
        var pin = new CharacterContentBinding("test-pack", "1.0.0", "test:character:one");
        AuthoredOwnerEvidence.Captured(grantPath).ValidateDeclarations(pack, pin, "test:class:umbra");
        AuthoredOwnerEvidence.Captured(optionPath).ValidateDeclarations(pack, pin, "test:class:umbra");
        AuthoredOwnerEvidence.LegacyBaseline(grantPath, "vitality", "test:feature:vitality")
            .ValidateDeclarations(pack, pin, "test:class:umbra");
        Action forgedGrant = () => AuthoredOwnerEvidence.LegacyBaseline(grantPath, "other", "test:feature:vitality")
            .ValidateDeclarations(pack, pin, "test:class:umbra");
        forgedGrant.Should().Throw<InvalidSavedBuildCompositionException>();
        Action wrongPin = () => AuthoredOwnerEvidence.Captured(grantPath)
            .ValidateDeclarations(pack, new("test-pack", "2.0.0", "test:character:one"), "test:class:umbra");
        wrongPin.Should().Throw<InvalidSavedBuildCompositionException>();
        var both = Graph(16, true);
        Action ambiguous = () => both.EdgeProvenance(grantOwner);
        ambiguous.Should().Throw<InvalidOperationException>().WithMessage("*ambiguous*");
        var graphFacts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int> { ["intelligence"] = 16 }, [], null, null, null, sourceIds: ["test:source"]);
        var disabledGrant = new BuildOccurrenceGraph(pack,
            BuildEvaluationIntent.FromCompositionFacts(graphFacts, ["test:source"]),
            new HashSet<BuildOccurrenceGraph.RuleIdentity>([new(grantOwner, "test:character:one/x", "extra")]), _ => false, _ => false);
        disabledGrant.Apply("test:character:one", "test:character:one", 0);
        disabledGrant.Apply("test:rule:owner", "test:character:one/option/x", 1,
            key: OccurrenceKey.Grant(disabledGrant.OccurrenceKeys["test:character:one"], "x", "test:rule:owner"),
            isCharacterOption: true);
        disabledGrant.Occurrences.Select(item => item.Path).Should().NotContain("test:character:one/x/extra")
            .And.Contain("test:character:one/option/x/extra");
        Action ambiguousOwner = () => both.CaptureOwner("test:character:one/x/class", "test:character:one");
        ambiguousOwner.Should().Throw<InvalidOperationException>().WithMessage("*ambiguous*");
        Action wrongRoot = () => grant.CaptureOwner("test:character:one/x/class", "different:root");
        wrongRoot.Should().Throw<InvalidOperationException>();
        var anchor = grant.Register(OccurrenceKey.Entry(grantOwner, Guid.NewGuid().ToString("D")));
        grant.RegisterDecision("unsupported-entry", anchor, "class");
        Action entryNesting = () => grant.CaptureOwner("unsupported-entry", "test:character:one");
        entryNesting.Should().Throw<InvalidOperationException>().WithMessage("*unsupported entry nesting*");
        option.Clear();
        Action cleared = () => option.EdgeProvenance(optionOwner);
        cleared.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void CharacterizeV1CollidingDecisionOwners()
    {
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var root = elements.Single(item => item!["id"]!.GetValue<string>() == "test:character:one")!;
        var rootRules = root["rules"]!.AsArray();
        rootRules.Remove(rootRules.Single(item => item!["id"]!.GetValue<string>() == "class"));
        rootRules.Add(JsonNode.Parse("""
            {"id":"option/x","kind":"grant","target":"test:rule:a",
             "requirement":{"subject":"character","abilityInput":"intelligence","atLeast":12}}
            """));
        rootRules.Add(JsonNode.Parse("""
            {"id":"independent","kind":"selection","options":{"ids":["test:rule:independent"]}}
            """));
        root["characterOptions"] = JsonNode.Parse("""
            [{"id":"general","name":"General","offers":[{"id":"x","target":"test:rule:b","defaultEnabled":false},
             {"id":"y","target":"test:rule:c","defaultEnabled":false}]}]
            """);
        elements.Add(JsonNode.Parse("""
            {"id":"test:rule:a","name":"Owner A","type":"rule","ruleset":"DND5E5","source":"test:source",
             "rules":[{"id":"class","kind":"selection","options":{"ids":["test:class:umbra","test:class:other"]}}]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:rule:b","name":"Owner B","type":"rule","ruleset":"DND5E5","source":"test:source",
             "rules":[{"id":"class","kind":"selection","options":{"ids":["test:class:umbra","test:class:other"]}}]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:rule:c","name":"Owner C","type":"rule","ruleset":"DND5E5","source":"test:source",
             "rules":[{"id":"class","kind":"selection","options":{"ids":["test:class:umbra","test:class:other"]}}]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:rule:independent","name":"Independent","type":"rule","ruleset":"DND5E5","source":"test:source","rules":[]}
            """));
        var other = elements.Single(item => item!["id"]!.GetValue<string>() == "test:class:umbra")!.DeepClone();
        other["id"] = "test:class:other";
        elements.Add(other);
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key]));
        var rules = new BuildRules(pack, key.Content, policy);
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy,
            DndMechanicRegistry.CreateDefault());
        var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int> { ["intelligence"] = 16, ["constitution"] = 8, ["dexterity"] = 10 },
            [], null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };
        ICharacterComposition before = new CharacterComposition(new BuildPart("awaiting-choices"), facts);
        var emptyEnvelope = provider.CreateLegacyEnvelope(before);
        emptyEnvelope.Facts!.AuthoredAdvancement!.Entries.Should().BeEmpty();
        provider.ValidateLegacyEnvelope(before, emptyEnvelope);
        const string decision = "test:character:one/option/x/class";
        rules.View(before).Selections.Single(item => item.Id == decision).Options
            .Select(item => item.Id).Should().Contain("test:class:umbra");
        var ownerA = rules.View(before).DecisionOrigins[decision].Owner;
        var selected = rules.RecordChoice(before, decision, ["test:class:umbra"]);
        var saved = (CharacterComposition)provider.Reconcile(before, selected,
            new(CompositionEditKind.Choice, decision, EditAcceptanceCandidate.Create(Guid.NewGuid(), 0)));
        var entry = saved.Facts!.AuthoredAdvancement!.Entries.Single();
        var emptyV2 = provider.CreateLegacyEnvelope(before);
        var initialLedger = saved.Facts.AuthoredAdvancement;
        var initialOwner = rules.View(saved).CaptureOwner(decision, key.CharacterElementId);
        var initialV2 = new CharacterComposition(saved.Build, saved.Facts with
        {
            AuthoredAdvancement = new(2, [entry with { OwnerEvidence = AuthoredOwnerEvidence.Captured(initialOwner) }],
                initialLedger.Gains)
        });
        provider.ValidateV2WitnessContinuity(emptyV2, initialV2);
        provider.ValidateLegacyCandidateWitnesses(before, initialV2);
        var forgedInitial = new CharacterComposition(saved.Build, saved.Facts with
        {
            AuthoredAdvancement = new(2, [entry with
            {
                OwnerEvidence = AuthoredOwnerEvidence.Captured(new("test:character:one",
                    [new("option", "x", "test:rule:b")], "class"))
            }], initialLedger.Gains)
        });
        Action forgedNewOwner = () => provider.ValidateV2WitnessContinuity(emptyV2, forgedInitial);
        forgedNewOwner.Should().Throw<InvalidSavedBuildCompositionException>();
        Action forgedConversionOwner = () => provider.ValidateLegacyCandidateWitnesses(before, forgedInitial);
        forgedConversionOwner.Should().Throw<InvalidSavedBuildCompositionException>();
        var context = CharacterCompositionValidationContext.Persisted(Guid.NewGuid(), Guid.NewGuid(), "DND5E5",
            key.Content, 3, pack.RawPackSha256);
        var noEvidence = new CharacterOperationEvidenceSet(CharacterOperationEvidencePhase.DirectCandidate, []);
        provider.ValidateOperationTransition(before, saved, context, noEvidence);
        var savedFactsForCompound = saved.Facts!;
        var compound = new CharacterComposition(saved.Build,
            new BuildFacts(savedFactsForCompound.Choices,
                new Dictionary<string, int>(savedFactsForCompound.Inputs) { ["dexterity"] = 12 },
                savedFactsForCompound.Receipts, savedFactsForCompound.ArmorId, savedFactsForCompound.WeaponId,
                savedFactsForCompound.AbilityGeneration, savedFactsForCompound.OptionOverrides,
                savedFactsForCompound.SourceIds)
            { AuthoredAdvancement = savedFactsForCompound.AuthoredAdvancement });
        Action compoundIntroduction = () => provider.ValidateOperationTransition(before, compound, context, noEvidence);
        compoundIntroduction.Should().Throw<InvalidSavedBuildCompositionException>();
        var intent = new AuthoredHitPointPreviewPayload.RequestIntent(Guid.NewGuid(), 3, key.Content, entry.EntryId, 2,
            [new(2, "application-roll", null)]);
        var roller = new FixedPreviewRoller();
        var payload = provider.PrepareLevelPreview(saved, context, intent, roller);
        var candidate = (CharacterComposition)((ICharacterCompositionEdit<AuthoredHitPointPreviewPayload>)provider)
            .Apply(saved, payload);
        var provisional = new CharacterOperationEvidence(intent.OperationId, 2, new string('A', 64),
            AuthoredHitPointPreviewValidation.OperationKind, "preview", "PreviewReady", 3, null, false,
            payload.Serialize(), new string('B', 64));
        var tentative = CharacterCompositionValidationContext.Tentative(context.CharacterId, context.OwnerId,
            context.RulesetId, context.Content, context.RawPackSha256,
            EditAcceptanceCandidate.Create(intent.OperationId, 3), false);
        var confirmEvidence = new CharacterOperationEvidenceSet(CharacterOperationEvidencePhase.ConfirmCandidate, [provisional]);
        provider.ValidateOperationTransition(saved, candidate, tentative, confirmEvidence);
        saved = (CharacterComposition)provider.Reconcile(saved, candidate,
            new(CompositionEditKind.CapabilityEdit, null, EditAcceptanceCandidate.Create(intent.OperationId, 3)));
        var accepted = new CharacterOperationEvidence(intent.OperationId, 2, new string('A', 64),
            AuthoredHitPointPreviewValidation.OperationKind, "preview", "Accepted", 3, 4, true,
            payload.Serialize(), new string('B', 64));
        var persistedContext = CharacterCompositionValidationContext.Persisted(context.CharacterId, context.OwnerId,
            context.RulesetId, key.Content, 4, pack.RawPackSha256);
        var acceptedEvidence = new CharacterOperationEvidenceSet(CharacterOperationEvidencePhase.Persisted, [accepted]);
        var directEvidence = new CharacterOperationEvidenceSet(CharacterOperationEvidencePhase.DirectCandidate, [accepted]);
        CharacterComposition RoundTrip(ICharacterComposition value)
        {
            var result = (CharacterComposition)policy.DeserializePersistedComposition(
                System.Text.Json.JsonSerializer.Serialize(value, value.GetType()));
            provider.ValidatePersistedComposition(result, persistedContext);
            provider.ValidateOperationEvidence(result, persistedContext, acceptedEvidence);
            return result;
        }
        saved = RoundTrip(saved);
        var savedFacts = saved.Facts!;
        var savedLedger = savedFacts.AuthoredAdvancement!;
        var alteredStarting = savedLedger.Gains.Select(gain => gain.Kind == "automatic-starting"
            ? gain with { ModifierAtGain = 4, AcceptedBase = 12 }
            : gain).ToArray();
        var forgedStarting = new CharacterComposition(saved.Build,
            savedFacts with { AuthoredAdvancement = new(savedLedger.Version, savedLedger.Entries, alteredStarting) });
        Action alterStarting = () => provider.ValidateOperationTransition(saved, forgedStarting, persistedContext, directEvidence);
        alterStarting.Should().Throw<InvalidSavedBuildCompositionException>().WithMessage("*gain*");
        var activeBaseline = provider.DeriveLegacyBaselines(saved)[entry.EntryId];
        activeBaseline.Kind.Should().Be("legacy-validation-baseline");
        activeBaseline.GrantId.Should().Be("vitality");
        activeBaseline.GrantTargetElementId.Should().Be("test:feature:vitality");
        var envelopeEntry = savedLedger.Entries.Single() with { OwnerEvidence = activeBaseline };
        var envelope = new CharacterComposition(saved.Build, savedFacts with
        {
            AuthoredAdvancement = new(2, [envelopeEntry], savedLedger.Gains)
        });
        provider.ValidateLegacyEnvelope(saved, envelope);
        var generatedEnvelope = provider.CreateLegacyEnvelope(saved);
        provider.ValidateLegacyEnvelope(saved, generatedEnvelope);
        generatedEnvelope.Facts!.AuthoredAdvancement!.Entries.Single().OwnerEvidence!.Path
            .SamePath(activeBaseline.Path).Should().BeTrue();
        // A single ability edit cannot also remove the retained class answer.
        var compoundChoices = savedFacts.Choices.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        compoundChoices.Remove(decision);
        var compoundInputs = new Dictionary<string, int>(savedFacts.Inputs) { ["intelligence"] = 8 };
        var compoundConversion = new CharacterComposition(saved.Build,
            new BuildFacts(compoundChoices, compoundInputs, savedFacts.Receipts, savedFacts.ArmorId,
                savedFacts.WeaponId, savedFacts.AbilityGeneration, savedFacts.OptionOverrides,
                savedFacts.SourceIds)
            {
                AuthoredAdvancement = new(2, [envelopeEntry with { Active = false }], savedLedger.Gains)
            });
        Action rejectCompoundConversion = () =>
            provider.ValidateOperationTransition(saved, compoundConversion, persistedContext, directEvidence);
        rejectCompoundConversion.Should().Throw<InvalidSavedBuildCompositionException>();
        var compoundOwnerFacts = new BuildFacts(savedFacts.Choices, compoundInputs, savedFacts.Receipts,
            savedFacts.ArmorId, savedFacts.WeaponId, savedFacts.AbilityGeneration,
            new Dictionary<string, bool> { ["x"] = true }, savedFacts.SourceIds,
            null)
        {
            AuthoredAdvancement = new(2, [envelopeEntry with { Active = false }], savedLedger.Gains)
        };
        var compoundOwner = new CharacterComposition(saved.Build, compoundOwnerFacts);
        Action rejectCompoundOwner = () =>
            provider.ValidateOperationTransition(saved, compoundOwner, persistedContext, directEvidence);
        rejectCompoundOwner.Should().Throw<InvalidSavedBuildCompositionException>();
        var compoundSourceFacts = new BuildFacts(savedFacts.Choices, compoundInputs, savedFacts.Receipts,
            savedFacts.ArmorId, savedFacts.WeaponId, savedFacts.AbilityGeneration, savedFacts.OptionOverrides,
            [])
        {
            AuthoredAdvancement = new(2, [envelopeEntry with { Active = false }], savedLedger.Gains)
        };
        Action rejectCompoundSource = () => provider.ValidateOperationTransition(saved,
            new CharacterComposition(saved.Build, compoundSourceFacts), persistedContext, directEvidence);
        rejectCompoundSource.Should().Throw<InvalidSavedBuildCompositionException>();
        var otherOwner = new AuthoredOwnerPath("test:character:one",
            [new("option", "x", "test:rule:b")], "class");
        var forgedEnvelope = new CharacterComposition(saved.Build, savedFacts with
        {
            AuthoredAdvancement = new(2,
                [envelopeEntry with
                {
                    OwnerEvidence = AuthoredOwnerEvidence.LegacyBaseline(otherOwner, "vitality", "test:feature:vitality")
                }], savedLedger.Gains)
        });
        Action forgedBaseline = () => provider.ValidateLegacyEnvelope(saved, forgedEnvelope);
        forgedBaseline.Should().Throw<InvalidSavedBuildCompositionException>();
        var alteredEnvelope = new CharacterComposition(saved.Build,
            savedFacts with { AuthoredAdvancement = new(2, [envelopeEntry], alteredStarting) });
        Action forgedGain = () => provider.ValidateLegacyEnvelope(saved, alteredEnvelope);
        forgedGain.Should().Throw<InvalidSavedBuildCompositionException>();
        var promotedEnvelope = new CharacterComposition(saved.Build, savedFacts with
        {
            AuthoredAdvancement = new(2,
                [envelopeEntry with { OwnerEvidence = AuthoredOwnerEvidence.Captured(activeBaseline.Path) }],
                savedLedger.Gains)
        });
        Action promoteBaseline = () => provider.ValidateLegacyEnvelope(saved, promotedEnvelope);
        promoteBaseline.Should().Throw<InvalidSavedBuildCompositionException>();
        var removedGainEnvelope = new CharacterComposition(saved.Build, savedFacts with
        {
            AuthoredAdvancement = new(2, [envelopeEntry],
                savedLedger.Gains.Where(gain => gain.Kind != "application-roll").ToArray())
        });
        Action removeGain = () => provider.ValidateLegacyEnvelope(saved, removedGainEnvelope);
        removeGain.Should().Throw<InvalidSavedBuildCompositionException>();
        var alteredInputs = new Dictionary<string, int>(savedFacts.Inputs) { ["intelligence"] = 8 };
        var alteredFactsEnvelope = new CharacterComposition(saved.Build, new BuildFacts(savedFacts.Choices,
            alteredInputs, savedFacts.Receipts, savedFacts.ArmorId, savedFacts.WeaponId,
            savedFacts.AbilityGeneration, savedFacts.OptionOverrides, savedFacts.SourceIds,
            null)
            { AuthoredAdvancement = new(2, [envelopeEntry], savedLedger.Gains) });
        Action forgedInput = () => provider.ValidateLegacyEnvelope(saved, alteredFactsEnvelope);
        forgedInput.Should().Throw<InvalidSavedBuildCompositionException>();
        var gains = saved.Facts!.AuthoredAdvancement!.Gains.Select(gain => gain.GainId).ToArray();
        var cleared = (CharacterComposition)provider.Reconcile(saved, rules.RecordChoice(saved, decision, []),
            new(CompositionEditKind.Choice, decision, EditAcceptanceCandidate.Create(Guid.NewGuid(), 4)));
        provider.ValidateOperationTransition(saved, cleared, persistedContext, directEvidence);
        cleared = RoundTrip(cleared);
        provider.DeriveLegacyBaselines(cleared)[entry.EntryId].Path.SamePath(activeBaseline.Path).Should().BeTrue();
        provider.ValidateLegacyEnvelope(cleared, provider.CreateLegacyEnvelope(cleared));
        var ordinary = rules.AssignAbilities(cleared,
            new Dictionary<string, int> { ["intelligence"] = 15, ["constitution"] = 8, ["dexterity"] = 10 });
        var edited = (CharacterComposition)provider.Reconcile(cleared, ordinary,
            new(CompositionEditKind.AbilityInput, null, EditAcceptanceCandidate.Create(Guid.NewGuid(), 5)));
        provider.ValidateOperationTransition(cleared, edited, persistedContext, directEvidence);
        cleared = RoundTrip(edited);
        var reselected = (CharacterComposition)provider.Reconcile(cleared,
            rules.RecordChoice(cleared, decision, ["test:class:umbra"]),
            new(CompositionEditKind.Choice, decision, EditAcceptanceCandidate.Create(Guid.NewGuid(), 6)));
        reselected.Facts!.AuthoredAdvancement!.Entries.Single().EntryId.Should().Be(entry.EntryId);
        reselected.Facts.AuthoredAdvancement.Gains.Select(gain => gain.GainId).Should().Equal(gains);
        reselected.Facts.AuthoredAdvancement.Gains.Single(gain => gain.Kind == "application-roll").RollOperationId
            .Should().Be(intent.OperationId);
        provider.ValidateOperationTransition(cleared, reselected, persistedContext, directEvidence);
        RoundTrip(reselected);
        var activeEdited = (CharacterComposition)provider.Reconcile(reselected,
            rules.AssignAbilities(reselected, new Dictionary<string, int>
                { ["intelligence"] = 16, ["constitution"] = 8, ["dexterity"] = 10 }),
            new(CompositionEditKind.AbilityInput, null, EditAcceptanceCandidate.Create(Guid.NewGuid(), 7)));
        provider.ValidateOperationTransition(reselected, activeEdited, persistedContext, directEvidence);
        activeEdited.Facts!.AuthoredAdvancement!.Gains.Select(gain => gain.GainId).Should().Equal(gains);
        RoundTrip(activeEdited);
        Console.WriteLine("A JSON roundtrip, deselect, ordinary edit, reselect: accepted; entry/gain IDs and synthetic receipt evidence retained; roller calls=" + roller.Calls);
        Action enableB = () => provider.Reconcile(cleared,
            rules.SetCharacterOptionOverride(cleared, "x", true),
            new(CompositionEditKind.OptionOverride, null, EditAcceptanceCandidate.Create(Guid.NewGuid(), 7)));
        enableB.Should().Throw<InvalidOperationException>().WithMessage("*occurrence path is ambiguous*");
        var disabledA = (CharacterComposition)provider.Reconcile(cleared,
            rules.AssignAbilities(cleared, new Dictionary<string, int>
                { ["intelligence"] = 8, ["constitution"] = 8, ["dexterity"] = 10 }),
            new(CompositionEditKind.AbilityInput, null, EditAcceptanceCandidate.Create(Guid.NewGuid(), 7)));
        disabledA.Facts!.AuthoredAdvancement!.Version.Should().Be(2);
        disabledA.Facts.AuthoredAdvancement.Entries.Single().Active.Should().BeFalse();
        provider.ValidateOperationTransition(cleared, disabledA, persistedContext, directEvidence);
        RoundTrip(disabledA);
        Action enableBActive = () => provider.Reconcile(reselected,
            rules.SetCharacterOptionOverride(reselected, "x", true),
            new(CompositionEditKind.OptionOverride, null, EditAcceptanceCandidate.Create(Guid.NewGuid(), 7)));
        enableBActive.Should().Throw<InvalidOperationException>().WithMessage("*occurrence path is ambiguous*");
        var disabledAActive = (CharacterComposition)provider.Reconcile(reselected,
            rules.AssignAbilities(reselected, new Dictionary<string, int>
                { ["intelligence"] = 8, ["constitution"] = 8, ["dexterity"] = 10 }),
            new(CompositionEditKind.AbilityInput, null, EditAcceptanceCandidate.Create(Guid.NewGuid(), 7)));
        disabledAActive.Facts!.AuthoredAdvancement!.Version.Should().Be(2);
        disabledAActive.Facts.AuthoredAdvancement.Entries.Single().Active.Should().BeFalse();
        provider.ValidateOperationTransition(reselected, disabledAActive, persistedContext, directEvidence);
        RoundTrip(disabledAActive);
        Console.WriteLine("Ambiguous simultaneous owners rejected; disabling A preserves active and deselected entries.");

        var freshLow = rules.AssignAbilities(before, new Dictionary<string, int>
            { ["intelligence"] = 8, ["constitution"] = 8, ["dexterity"] = 10 });
        var freshB = rules.SetCharacterOptionOverride(freshLow, "x", true);
        rules.View(freshB).Selections.Single(item => item.Id == decision);
        rules.View(freshB).DecisionOrigins[decision].Owner.Should().NotBe(ownerA);
        // A's retained answer must never be applied or offered under B's
        // indistinguishable display ID, even in candidate-excluding passes.
        var bFacts = ((CharacterComposition)freshB).Facts!;
        var dormantFacts = new BuildFacts(savedFacts.Choices, bFacts.Inputs, bFacts.Receipts,
            bFacts.ArmorId, bFacts.WeaponId, bFacts.AbilityGeneration, bFacts.OptionOverrides,
            bFacts.SourceIds)
        {
            AuthoredAdvancement = new(2, [envelopeEntry with { Active = false }], savedLedger.Gains)
        };
        var dormant = new CharacterComposition(saved.Build, dormantFacts);
        provider.ValidateV2RetainedDeclarations(dormant);
        provider.ValidateV2WitnessContinuity(envelope, dormant);
        var forgedDeclaration = new CharacterComposition(saved.Build, dormantFacts with
        {
            AuthoredAdvancement = new(2,
                [envelopeEntry with
                {
                    Active = false,
                    OwnerEvidence = AuthoredOwnerEvidence.Captured(new("test:character:one",
                        [new("grant", "option/x", "test:rule:b")], "class"))
                }], savedLedger.Gains)
        });
        Action invalidDeclaration = () => provider.ValidateV2RetainedDeclarations(forgedDeclaration);
        invalidDeclaration.Should().Throw<InvalidSavedBuildCompositionException>();
        var wrongGrantGains = savedLedger.Gains.Select(gain => gain with { GrantId = "wrong" }).ToArray();
        var wrongGrantCandidate = new CharacterComposition(saved.Build, dormantFacts with
        {
            AuthoredAdvancement = new(2,
                [envelopeEntry with { Active = false, OwnerEvidence = AuthoredOwnerEvidence.Captured(activeBaseline.Path) }],
                wrongGrantGains)
        });
        Action invalidGrant = () => provider.ValidateV2RetainedDeclarations(wrongGrantCandidate);
        invalidGrant.Should().Throw<InvalidSavedBuildCompositionException>();
        provider.ReconcileSelectedSlots(dormant).Entries.Single().Active.Should().BeFalse();
        provider.ValidateLegacyCandidateWitnesses(saved, dormant);
        Action closedTransition = () => provider.ValidateOperationTransition(saved, dormant, persistedContext, directEvidence);
        closedTransition.Should().Throw<InvalidSavedBuildCompositionException>();
        var rebound = new CharacterComposition(saved.Build, dormantFacts with
        {
            AuthoredAdvancement = new(2,
                [envelopeEntry with
                {
                    Active = false,
                    OwnerEvidence = AuthoredOwnerEvidence.LegacyBaseline(otherOwner, "vitality", "test:feature:vitality")
                }], savedLedger.Gains)
        });
        Action forgedTransition = () => provider.ValidateOperationTransition(saved, rebound, persistedContext, directEvidence);
        forgedTransition.Should().Throw<InvalidSavedBuildCompositionException>().WithMessage("*owner*");
        Action missingTransition = () => provider.ValidateLegacyCandidateWitnesses(saved,
            new CharacterComposition(saved.Build, dormantFacts with { AuthoredAdvancement = new(2, [], []) }));
        missingTransition.Should().Throw<InvalidSavedBuildCompositionException>();
        var initialGraph = new BuildOccurrenceGraph(pack,
            BuildEvaluationIntent.FromCompositionFacts(dormantFacts, ["test:source"]),
            null, _ => false, _ => false, dormantFacts.AuthoredAdvancement);
        initialGraph.Apply("test:character:one", "test:character:one", 0);
        initialGraph.Apply("test:rule:b", "test:character:one/option/x", 1,
            key: OccurrenceKey.Grant(initialGraph.OccurrenceKeys["test:character:one"], "x", "test:rule:b"),
            isCharacterOption: true);
        initialGraph.Occurrences.Select(item => item.Element.Id).Should().NotContain("test:class:umbra");
        var dormantView = rules.View(dormant);
        rules.CharacterLevel(dormantFacts, dormantView).Should().BeNull();
        dormantView.Occurrences.Select(item => item.Element.Id).Should().NotContain("test:class:umbra");
        dormantView.Occurrences.Select(item => item.Element.Id).Should().NotContain("test:feature:vitality");
        var collidingSelection = dormantView.Selections.Single(item => item.Id == decision);
        collidingSelection.AnswerStatuses.Single().State.Should().Be(AnswerState.Invalid);
        collidingSelection.AnswerStatuses.Single().Reasons.Select(reason => reason.Code)
            .Should().Contain("class.owner-conflict");
        collidingSelection.CandidateResults.Where(item => item.Element.Type == "class")
            .Should().OnlyContain(item => item.Eligibility.State != EligibilityState.Eligible);
        var independent = dormantView.Selections.Single(item => item.Id == "test:character:one/independent");
        independent.CandidateResults.Single(item => item.Element.Id == "test:rule:independent")
            .Eligibility.State.Should().Be(EligibilityState.Eligible);
        ((CharacterComposition)rules.RecordChoice(dormant, independent.Id, ["test:rule:independent"]))
            .Facts!.Choices[independent.Id].Should().ContainSingle().Which.Should().Be("test:rule:independent");
        Action selectColliding = () => rules.RecordChoice(dormant, decision, ["test:class:other"]);
        selectColliding.Should().Throw<ArgumentException>();
        Action clearColliding = () => rules.RecordChoice(dormant, decision, []);
        clearColliding.Should().Throw<ArgumentException>().WithMessage("*retained*owner*");
        var malformedActive = new CharacterComposition(saved.Build, dormantFacts with
        {
            AuthoredAdvancement = new(2, [envelopeEntry with { Active = true }], savedLedger.Gains)
        });
        rules.View(malformedActive).Occurrences.Select(item => item.Element.Id).Should().NotContain("test:class:umbra");
        Action forgedMarker = () => provider.ValidateV2WitnessContinuity(envelope, malformedActive);
        forgedMarker.Should().Throw<InvalidSavedBuildCompositionException>().WithMessage("*selected*");
        var restoredView = rules.View(envelope);
        rules.CharacterLevel(envelope.Facts!, restoredView).Should().Be(2);
        restoredView.Occurrences.Select(item => item.Element.Id).Should().Contain("test:class:umbra")
            .And.Contain("test:feature:vitality");
        restoredView.Statistics.Single(item => item.Id == "hit-points").Value.Should()
            .Be(rules.View(saved).Statistics.Single(item => item.Id == "hit-points").Value);
        var staleMarker = new CharacterComposition(saved.Build, savedFacts with
        {
            AuthoredAdvancement = new(2, [envelopeEntry with { Active = false }], savedLedger.Gains)
        });
        rules.View(staleMarker).Occurrences.Select(item => item.Element.Id).Should().NotContain("test:class:umbra");
        provider.ReconcileSelectedSlots(staleMarker).Entries.Single().Active.Should().BeTrue();
        var capturedEnvelope = new CharacterComposition(saved.Build, savedFacts with
        {
            AuthoredAdvancement = new(2,
                [envelopeEntry with { OwnerEvidence = AuthoredOwnerEvidence.Captured(activeBaseline.Path) }],
                savedLedger.Gains)
        });
        Action promoteStoredBaseline = () => provider.ValidateV2WitnessContinuity(envelope, capturedEnvelope);
        promoteStoredBaseline.Should().Throw<InvalidSavedBuildCompositionException>().WithMessage("*evidence*");
        rules.View(capturedEnvelope).Occurrences.Select(item => item.Element.Id).Should().Contain("test:class:umbra");

        // Representable A/B/A uses two opaque keys and retains both entries.
        const string decisionB = "test:character:one/option/y/class";
        var entryB = envelopeEntry with
        {
            EntryId = Guid.NewGuid(), SelectionId = decisionB, Level = 1, Active = false,
            OwnerEvidence = AuthoredOwnerEvidence.Captured(new("test:character:one",
                [new("option", "y", "test:rule:c")], "class"))
        };
        var gainB = savedLedger.Gains.Single(gain => gain.Kind == "automatic-starting") with
        {
            GainId = Guid.NewGuid(), EntryId = entryB.EntryId, State = "pending",
            ModifierAtGain = null, AcceptedBase = null
        };
        var twoChoices = savedFacts.Choices.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        twoChoices[decisionB] = ["test:class:umbra"];
        CharacterComposition TwoOwners(int intelligence, bool enableY)
        {
            var inputs = new Dictionary<string, int>(savedFacts.Inputs) { ["intelligence"] = intelligence };
            var options = new Dictionary<string, bool> { ["y"] = enableY };
            var twoFacts = new BuildFacts(twoChoices, inputs, savedFacts.Receipts,
                savedFacts.ArmorId, savedFacts.WeaponId, savedFacts.AbilityGeneration, options,
                savedFacts.SourceIds)
            {
                AuthoredAdvancement = new(2, [envelopeEntry, entryB], savedLedger.Gains.Append(gainB).ToArray())
            };
            return new CharacterComposition(saved.Build, twoFacts);
        }
        var switchToB = provider.ReconcileSelectedSlots(TwoOwners(8, true));
        switchToB.Entries.Single(item => item.EntryId == envelopeEntry.EntryId).Active.Should().BeFalse();
        switchToB.Entries.Single(item => item.EntryId == entryB.EntryId).Active.Should().BeTrue();
        var switchToA = provider.ReconcileSelectedSlots(TwoOwners(16, false));
        switchToA.Entries.Single(item => item.EntryId == envelopeEntry.EntryId).Active.Should().BeTrue();
        switchToA.Entries.Single(item => item.EntryId == entryB.EntryId).Active.Should().BeFalse();
        switchToA.Gains.Select(item => item.GainId).Should().Equal(switchToB.Gains.Select(item => item.GainId));
        Action twoLiveClasses = () => provider.ReconcileSelectedSlots(TwoOwners(16, true));
        twoLiveClasses.Should().Throw<InvalidSavedBuildCompositionException>().WithMessage("*More than one*");
        var bSelected = (CharacterComposition)provider.Reconcile(freshB,
            rules.RecordChoice(freshB, decision, ["test:class:umbra"]),
            new(CompositionEditKind.Choice, decision, EditAcceptanceCandidate.Create(Guid.NewGuid(), 0)));
        var bEntry = bSelected.Facts!.AuthoredAdvancement!.Entries.Single().EntryId;
        var bCleared = (CharacterComposition)provider.Reconcile(bSelected, rules.RecordChoice(bSelected, decision, []),
            new(CompositionEditKind.Choice, decision, EditAcceptanceCandidate.Create(Guid.NewGuid(), 1)));
        var bAgain = (CharacterComposition)provider.Reconcile(bCleared,
            rules.RecordChoice(bCleared, decision, ["test:class:umbra"]),
            new(CompositionEditKind.Choice, decision, EditAcceptanceCandidate.Create(Guid.NewGuid(), 2)));
        bAgain.Facts!.AuthoredAdvancement!.Entries.Single().EntryId.Should().Be(bEntry);
        Console.WriteLine("Independent B selection/deselect/reselect accepted; same display ID, distinct typed owner, B entry retained.");

        // This compound mutation is deliberately not exposed by the ordinary edit API.
        {
            var low = rules.AssignAbilities(cleared, new Dictionary<string, int>
                { ["intelligence"] = 8, ["constitution"] = 8, ["dexterity"] = 10 });
            var switched = rules.SetCharacterOptionOverride(low, "x", true);
            var valid = (CharacterComposition)provider.Reconcile(cleared, switched,
                new(CompositionEditKind.AbilityInput, null, EditAcceptanceCandidate.Create(Guid.NewGuid(), 7)));
            Action ownerSwitch = () => provider.ValidateOperationTransition(cleared, valid, persistedContext, directEvidence);
            ownerSwitch.Should().Throw<InvalidSavedBuildCompositionException>();
            rules.View(valid).Selections.Single(item => item.Id == decision);
            Action selectB = () => rules.RecordChoice(valid, decision, ["test:class:umbra"]);
            selectB.Should().Throw<ArgumentException>();
            Console.WriteLine("The compound A-to-B transition and indistinguishable B choice were rejected.");
        }
        {
            var replacement = (CharacterComposition)provider.Reconcile(reselected,
                rules.RecordChoice(reselected, decision, ["test:class:other"]),
                new(CompositionEditKind.Choice, decision, EditAcceptanceCandidate.Create(Guid.NewGuid(), 7)));
            replacement.Facts!.AuthoredAdvancement!.Entries.Should().HaveCount(2);
            replacement.Facts.AuthoredAdvancement.Entries.Single(item => item.ClassElementId == "test:class:other")
                .EntryId.Should().NotBe(entry.EntryId);
            replacement.Facts.AuthoredAdvancement.Gains.Select(gain => gain.GainId).Should().Contain(gains);
            var replacementLedgerBefore = replacement.Facts.AuthoredAdvancement;
            var newEntry = replacementLedgerBefore.Entries.Single(item => item.Active);
            var replacementV2 = new CharacterComposition(replacement.Build, replacement.Facts with
            {
                AuthoredAdvancement = new(2, replacementLedgerBefore.Entries.Select(item =>
                    item.EntryId == entry.EntryId
                        ? item with { OwnerEvidence = activeBaseline }
                        : item with { OwnerEvidence = AuthoredOwnerEvidence.Captured(activeBaseline.Path) }).ToArray(),
                    replacementLedgerBefore.Gains)
            });
            Action compoundChoice = () => provider.ValidateV2WitnessContinuity(envelope, replacementV2);
            compoundChoice.Should().Throw<InvalidSavedBuildCompositionException>().WithMessage("*Choice*");
            var replacementBefore = new CharacterComposition(reselected.Build, reselected.Facts! with
            {
                AuthoredAdvancement = new(2, [envelopeEntry], savedLedger.Gains)
            });
            provider.ValidateV2WitnessContinuity(replacementBefore, replacementV2);
            var forgedNewGains = replacementLedgerBefore.Gains.Select(gain => gain.EntryId == newEntry.EntryId
                ? gain with { ModifierAtGain = 4, AcceptedBase = 12 }
                : gain).ToArray();
            var forgedNew = new CharacterComposition(replacement.Build, replacement.Facts with
            {
                AuthoredAdvancement = new(1, replacementLedgerBefore.Entries, forgedNewGains)
            });
            Action forgeNewGain = () => provider.ValidateOperationTransition(reselected, forgedNew, persistedContext, directEvidence);
            forgeNewGain.Should().Throw<InvalidSavedBuildCompositionException>().WithMessage("*gain*");
            provider.DeriveLegacyBaselines(replacement).Should().HaveCount(2);
            var replacementEnvelope = provider.CreateLegacyEnvelope(replacement);
            replacementEnvelope.Facts!.AuthoredAdvancement!.Entries.Should().HaveCount(2);
            provider.ValidateLegacyEnvelope(replacement, replacementEnvelope);
            var replacementFacts = replacementEnvelope.Facts!;
            var replacementLedger = replacementFacts.AuthoredAdvancement!;
            var keptEntry = replacementLedger.Entries.Single(item => item.Active);
            var removedEntryEnvelope = new CharacterComposition(replacementEnvelope.Build, replacementFacts with
            {
                AuthoredAdvancement = new(2, [keptEntry],
                    replacementLedger.Gains.Where(gain => gain.EntryId == keptEntry.EntryId).ToArray())
            });
            Action removeEntry = () => provider.ValidateLegacyEnvelope(replacement, removedEntryEnvelope);
            removeEntry.Should().Throw<InvalidSavedBuildCompositionException>();
            provider.ValidateOperationTransition(reselected, replacement, persistedContext, directEvidence);
            RoundTrip(replacement);
            Console.WriteLine("Different supported class replacement on A accepted; new entry, old gain IDs and synthetic receipt retained.");
        }
    }

    [TestMethod]
    public void AuthoredPreview_ValidatesWholeIntentBeforeRollingAndAllocatesStablePayload()
    {
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(_content));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key]));
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy,
            DndMechanicRegistry.CreateDefault());
        var entry = Guid.NewGuid();
        var facts = new BuildFacts(
            new Dictionary<string, IReadOnlyList<string>> { ["test:character:one/class"] = ["test:class:umbra"] },
            new Dictionary<string, int> { ["intelligence"] = 16, ["constitution"] = 8, ["dexterity"] = 10 },
            [], null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
        {
            AuthoredAdvancement = new(1, [new(entry, "test:class:umbra", "test:character:one/class", 1, true)],
            [new(Guid.NewGuid(), entry, "vitality", "test:feature:vitality", 1,
                "automatic-starting", null, null, "accepted", 3, 11)])
        };
        var composition = new CharacterComposition(new BuildPart("awaiting-choices"), facts);
        var context = CharacterCompositionValidationContext.Persisted(Guid.NewGuid(), Guid.NewGuid(), "DND5E5",
            key.Content, 3, pack.RawPackSha256);
        var roller = new FixedPreviewRoller();
        var intent = new AuthoredHitPointPreviewPayload.RequestIntent(Guid.NewGuid(), 3, key.Content, entry, 3,
            [new(2, "application-roll", null), new(3, "fixed", 5)]);
        Action invalid = () => provider.PrepareLevelPreview(composition, context,
            intent with { NewGains = [new(2, "application-roll", null), new(3, "fixed", 4)] }, roller);
        invalid.Should().Throw<ArgumentException>();
        roller.Calls.Should().Be(0);
        var preview = provider.PrepareLevelPreview(composition, context, intent, roller);
        preview.Gains.Should().HaveCount(2);
        preview.Gains[0].RawInput.Should().Be(7);
        preview.Gains[1].RawInput.Should().Be(5);
        preview.Gains.Select(value => value.GainId).Distinct().Should().HaveCount(2);
        roller.Calls.Should().Be(1);
        AuthoredHitPointPreviewPayload.Deserialize(preview.Serialize()).Gains.Should().Equal(preview.Gains);
        var candidate = (CharacterComposition)((ICharacterCompositionEdit<AuthoredHitPointPreviewPayload>)provider)
            .Apply(composition, preview);
        candidate.Facts!.AuthoredAdvancement!.Gains.Single(value => value.AttainedLevel == 2).GainId
            .Should().Be(preview.Gains[0].GainId);
        var provisional = new CharacterOperationEvidence(intent.OperationId, 2, new string('A', 64),
            AuthoredHitPointPreviewValidation.OperationKind, "preview", "PreviewReady", 3, null, false,
            preview.Serialize(), new string('B', 64));
        AuthoredHitPointPreviewValidation.Validate(preview, provisional, context,
            candidate.Facts.AuthoredAdvancement, pack);
        var tentative = CharacterCompositionValidationContext.Tentative(context.CharacterId, context.OwnerId,
            context.RulesetId, context.Content, context.RawPackSha256,
            EditAcceptanceCandidate.Create(intent.OperationId, 3), false);
        var evidence = new CharacterOperationEvidenceSet(CharacterOperationEvidencePhase.ConfirmCandidate, [provisional]);
        provider.ValidateOperationEvidence(candidate, tentative, evidence).Should().ContainSingle()
            .Which.OperationId.Should().Be(intent.OperationId);
        provider.ValidateOperationTransition(composition, candidate, tentative, evidence);
        var direct = new CharacterOperationEvidenceSet(CharacterOperationEvidencePhase.DirectCandidate, [provisional]);
        Action introduceDirectly = () => provider.ValidateOperationTransition(composition, candidate, tentative, direct);
        introduceDirectly.Should().Throw<InvalidSavedBuildCompositionException>();
        var altered = candidate.Facts.AuthoredAdvancement.Gains.Select(value => value.AttainedLevel == 2
            ? value with { RawInput = 6 } : value).ToArray();
        var forged = new CharacterComposition(candidate.Build,
            candidate.Facts with { AuthoredAdvancement = new(1, candidate.Facts.AuthoredAdvancement.Entries, altered) });
        Action changedRoll = () => provider.ValidateOperationEvidence(forged, tentative, evidence);
        changedRoll.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    private sealed class FixedPreviewRoller : IHitPointDieRoller
    {
        public int Calls { get; private set; }

        public int Roll(int dieSize)
        {
            dieSize.Should().Be(8);
            Calls++;
            return 7;
        }
    }

    [TestMethod]
    public void AuthoredPreview_RequiresExactOwnerPinIdentityAndCompleteGainEvidence()
    {
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(_content));
        var content = new CharacterContentBinding("test-pack", "1.0.0", "test:character:one");
        var character = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var operation = Guid.NewGuid();
        var entry = Guid.NewGuid();
        var gain = Guid.NewGuid();
        var intent = new AuthoredHitPointPreviewPayload.RequestIntent(operation, 3, content, entry, 2,
            [new(2, "application-roll", null)]);
        var payload = new AuthoredHitPointPreviewPayload(1, character, owner, "DND5E5", content,
            pack.RawPackSha256, operation, 3, entry, "test:class:umbra", "test:character:one/class",
            "vitality", "test:feature:vitality", 2, intent, [new(gain, 2, "application-roll", 7)]);
        var evidence = new CharacterOperationEvidence(operation, 2, new string('A', 64),
            AuthoredHitPointPreviewValidation.OperationKind, "preview", "Accepted", 3, 4, true,
            payload.Serialize(), new string('B', 64));
        var context = CharacterCompositionValidationContext.Persisted(character, owner, "DND5E5", content,
            4, pack.RawPackSha256);
        var facts = new AuthoredAdvancementFacts(1,
            [new(entry, "test:class:umbra", "test:character:one/class", 2, true)],
            [
                new(Guid.NewGuid(), entry, "vitality", "test:feature:vitality", 1,
                    "automatic-starting", null, null, "pending", null, null),
                new(gain, entry, "vitality", "test:feature:vitality", 2,
                    "application-roll", 7, operation, "pending", null, null)
            ]);
        facts.ValidateStructure();
        AuthoredHitPointPreviewValidation.Validate(payload, evidence, context, facts, pack);
        foreach (var invalid in new[]
        {
            payload with { OwnerId = Guid.NewGuid() },
            payload with { Content = new("other-pack", "1.0.0", "test:character:one") },
            payload with { GrantId = "other" },
            payload with { SelectionId = "other" },
            payload with { Gains = [new(gain, 2, "application-roll", 6)] },
            payload with { OriginalIntent = intent with { NewGains = [new(2, "application-roll", 7)] } },
            payload with { Gains = [new(Guid.NewGuid(), 2, "application-roll", 7)] }
        })
        {
            Action validate = () => AuthoredHitPointPreviewValidation.Validate(invalid, evidence, context, facts, pack);
            validate.Should().Throw<InvalidSavedBuildCompositionException>();
        }
    }

    [TestMethod]
    public void AuthoredLevelRequirements_UseCharacterZeroAndActualClassAncestry()
    {
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var root = elements.Single(element => element!["id"]!.GetValue<string>() == "test:character:one")!;
        root["rules"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"zero","kind":"grant","target":"test:feature:zero",
             "requirement":{"subject":"character-level","atLeast":0}}
            """));
        root["rules"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"one","kind":"grant","target":"test:feature:one",
             "requirement":{"subject":"character-level","atLeast":1}}
            """));
        root["rules"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"background-nearest","kind":"grant","target":"test:feature:background-nearest",
             "requirement":{"subject":"current-or-nearest","progression":"class-level","atLeast":1}}
            """));
        var classElement = elements.Single(element => element!["id"]!.GetValue<string>() == "test:class:umbra")!;
        classElement["rules"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"second","kind":"grant","target":"test:feature:second",
             "requirement":{"subject":"current-or-nearest","progression":"class-level","atLeast":2}}
            """));
        classElement["rules"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"second-choice","kind":"selection","options":{"ids":["test:feature:option"]},
             "requirement":{"subject":"current-or-nearest","progression":"class-level","atLeast":2}}
            """));
        foreach (var name in new[] { "zero", "one", "background-nearest", "second", "option" })
        {
            elements.Add(JsonNode.Parse($$"""
                {"id":"test:feature:{{name}}","name":"{{name}}","type":"feature",
                 "ruleset":"DND5E5","source":"test:source","rules":[]}
                """));
        }
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var rules = new BuildRules(pack, key.Content, new Ruleset(new AuthoredCapabilityKeys([key])));
        var entryId = Guid.NewGuid();
        BuildView Evaluate(int level)
        {
            var choices = new Dictionary<string, IReadOnlyList<string>>();
            var entries = new List<AuthoredClassEntry>();
            var gains = new List<AuthoredHitPointGain>();
            if (level > 0)
            {
                choices["test:character:one/class"] = ["test:class:umbra"];
                entries.Add(new(entryId, "test:class:umbra", "test:character:one/class", level, true));
                gains.Add(new(Guid.NewGuid(), entryId, "vitality", "test:feature:vitality", 1,
                    "automatic-starting", null, null, "accepted", 3, 11));
                if (level > 1)
                {
                    gains.Add(new(Guid.NewGuid(), entryId, "vitality", "test:feature:vitality", 2,
                        "fixed", 5, null, "accepted", 3, 8));
                }
            }
            var facts = new BuildFacts(choices,
                new Dictionary<string, int> { ["intelligence"] = 16, ["constitution"] = 8, ["dexterity"] = 10 },
                [], null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
                { AuthoredAdvancement = new(1, entries, gains) };
            return rules.View(new CharacterComposition(new BuildPart("awaiting-choices"), facts));
        }

        var before = Evaluate(0);
        before.Occurrences.Should().Contain(item => item.Element.Id == "test:feature:zero");
        before.Occurrences.Should().NotContain(item => item.Element.Id == "test:feature:one");
        before.Occurrences.Should().NotContain(item => item.Element.Id == "test:feature:background-nearest");
        var first = Evaluate(1);
        first.Occurrences.Should().Contain(item => item.Element.Id == "test:feature:one");
        first.Occurrences.Should().NotContain(item => item.Element.Id == "test:feature:background-nearest");
        first.Occurrences.Should().NotContain(item => item.Element.Id == "test:feature:second");
        first.Selections.Should().NotContain(item => item.Id.EndsWith("/second-choice", StringComparison.Ordinal));
        var second = Evaluate(2);
        second.Occurrences.Should().Contain(item => item.Element.Id == "test:feature:second");
        second.Selections.Should().Contain(item => item.Id.EndsWith("/second-choice", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Reconcile_AllocatesStartingIdentityOnceAndRetainsItAcrossReselection()
    {
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(_content));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key]));
        var rules = new BuildRules(pack, key.Content, policy);
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy,
            DndMechanicRegistry.CreateDefault());
        var beforeFacts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int> { ["constitution"] = 8, ["dexterity"] = 10 },
            [], null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };
        var before = new CharacterComposition(new BuildPart("awaiting-choices"), beforeFacts);
        rules.CharacterLevel(beforeFacts, rules.View(before)).Should().Be(0);
        CharacterComposition WithChoices(BuildFacts facts, IReadOnlyList<string> answers)
        {
            return new(new BuildPart("awaiting-choices"),
                new BuildFacts(new Dictionary<string, IReadOnlyList<string>> { ["test:character:one/class"] = answers },
                    facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId, facts.AbilityGeneration,
                    facts.OptionOverrides, facts.SourceIds)
                { AuthoredAdvancement = facts.AuthoredAdvancement });
        }
        var context = new CompositionEditContext(CompositionEditKind.Choice, "test:character:one/class",
            EditAcceptanceCandidate.Create(Guid.NewGuid(), 0));
        var selected = (CharacterComposition)provider.Reconcile(before, WithChoices(beforeFacts, ["test:class:umbra"]), context);
        var initial = selected.Facts!.AuthoredAdvancement!;
        rules.CharacterLevel(selected.Facts, rules.View(selected)).Should().Be(1);
        initial.Entries.Should().ContainSingle(entry => entry.Active);
        initial.Gains.Should().ContainSingle(gain => gain.Kind == "automatic-starting"
            && gain.State == "pending" && gain.RawInput == null && gain.RollOperationId == null);
        var entryId = initial.Entries.Single().EntryId;
        var gainId = initial.Gains.Single().GainId;

        var deselected = (CharacterComposition)provider.Reconcile(selected, WithChoices(selected.Facts, []), context);
        deselected.Facts!.AuthoredAdvancement!.Entries.Single().Active.Should().BeFalse();
        var restored = (CharacterComposition)provider.Reconcile(deselected,
            WithChoices(deselected.Facts, ["test:class:umbra"]), context);
        restored.Facts!.AuthoredAdvancement!.Entries.Single().EntryId.Should().Be(entryId);
        restored.Facts.AuthoredAdvancement.Gains.Single().GainId.Should().Be(gainId);

        var updatedFacts = new BuildFacts(restored.Facts.Choices,
            new Dictionary<string, int> { ["intelligence"] = 16, ["constitution"] = 8, ["dexterity"] = 10 },
            [], null, null, restored.Facts.AbilityGeneration, sourceIds: ["test:source"])
            { AuthoredAdvancement = restored.Facts.AuthoredAdvancement };
        var updated = (CharacterComposition)provider.Reconcile(restored,
            new CharacterComposition(new BuildPart("awaiting-choices"), updatedFacts),
            new CompositionEditContext(CompositionEditKind.AbilityInput, null, EditAcceptanceCandidate.Create(Guid.NewGuid(), 1)));
        var accepted = updated.Facts!.AuthoredAdvancement!.Gains.Single();
        accepted.GainId.Should().Be(gainId);
        accepted.State.Should().Be("accepted");
        accepted.AcceptedBase.Should().Be(11);
        accepted.ModifierAtGain.Should().Be(3);
    }

    [TestMethod]
    public void ConditionalRecursion_AffectsOnlyItsActiveStatisticSubgraph()
    {
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var root = elements.Single(element => element!["id"]!.GetValue<string>() == "test:character:one")!;
        root["rules"]!.AsArray().Add(JsonNode.Parse("""{"id":"cycle","kind":"grant","target":"test:feature:a"}"""));
        root["rules"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"independent","kind":"statistic","target":{"subject":"character","statistic":"test.independent"},
             "operation":"increase","value":7}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:feature:a","name":"A","type":"feature","ruleset":"DND5E5","source":"test:source",
             "rules":[
               {"id":"effect","kind":"statistic","target":{"subject":"character","statistic":"test.affected"},
                "operation":"increase","value":2},
               {"id":"conditional","kind":"grant","target":"test:feature:b",
                "requirement":{"subject":"character","abilityInput":"intelligence","atLeast":12}}
             ]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:feature:b","name":"B","type":"feature","ruleset":"DND5E5","source":"test:source",
             "rules":[{"id":"back","kind":"grant","target":"test:feature:a"}]}
            """));
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(document.ToJsonString()));
        var binding = new CharacterContentBinding("test-pack", "1.0.0", "test:character:one");
        var rules = new BuildRules(pack, binding);
        BuildView Evaluate(int intelligence)
        {
            var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
                new Dictionary<string, int> { ["intelligence"] = intelligence, ["constitution"] = 8, ["dexterity"] = 10 },
                [], null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"]);
            return rules.View(new CharacterComposition(new BuildPart("awaiting-choices"), facts));
        }
        var inactive = Evaluate(8);
        inactive.Statistics.Single(item => item.Id == "test.affected").Value.Should().Be(2);
        inactive.ReadinessIssues.Should().NotContain(item => item.Code == "occurrence.recursion");
        var active = Evaluate(16);
        active.Statistics.Single(item => item.Id == "test.affected").Value.Should().BeNull();
        active.Statistics.Single(item => item.Id == "test.independent").Value.Should().Be(7);
        active.ReadinessIssues.Should().Contain(item => item.Code == "occurrence.recursion"
            && item.Subject.Id == "test:feature:a" && item.Dependencies.Any(subject => subject.Id == "back"));
    }

    [TestMethod]
    public void UnsupportedMultipleAndIndirectHitPointGrants_DoNotPreventSupportedClass()
    {
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var root = elements.Single(element => element!["id"]!.GetValue<string>() == "test:character:one")!;
        var selection = root["rules"]!.AsArray().Single(rule => rule!["id"]!.GetValue<string>() == "class")!;
        selection["options"]!["ids"]!.AsArray().Add("test:class:multiple");
        selection["options"]!["ids"]!.AsArray().Add("test:class:indirect");
        elements.Add(JsonNode.Parse("""
            {"id":"test:class:multiple","name":"Multiple","type":"class","ruleset":"DND5E5","source":"test:source",
             "properties":{"progression":{"key":"class-level","minimum":1,"maximum":4}},
             "rules":[{"id":"a","kind":"grant","target":"test:feature:vitality"},
                      {"id":"b","kind":"grant","target":"test:feature:vitality"}]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:class:indirect","name":"Indirect","type":"class","ruleset":"DND5E5","source":"test:source",
             "properties":{"progression":{"key":"class-level","minimum":1,"maximum":4}},
             "rules":[{"id":"outer","kind":"grant","target":"test:feature:wrapper"}]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:feature:wrapper","name":"Wrapper","type":"feature","ruleset":"DND5E5","source":"test:source",
             "rules":[{"id":"inner","kind":"grant","target":"test:feature:vitality"}]}
            """));
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var ruleset = new Ruleset(new AuthoredCapabilityKeys([key]));
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, ruleset,
            DndMechanicRegistry.CreateDefault());
        var inputs = new Dictionary<string, int> { ["intelligence"] = 16, ["constitution"] = 8, ["dexterity"] = 10 };
        var beforeFacts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(), inputs, [], null, null,
            new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };
        var before = new CharacterComposition(new BuildPart("awaiting-choices"), beforeFacts);
        var classSelection = new BuildRules(pack, key.Content, ruleset).View(before).Selections
            .Single(item => item.Id == "test:character:one/class");
        classSelection.Options.Select(item => item.Id).Should().Contain("test:class:umbra");
        classSelection.Options.Select(item => item.Id).Should().NotContain("test:class:multiple")
            .And.NotContain("test:class:indirect");
        foreach (var unsupported in new[] { "test:class:multiple", "test:class:indirect" })
        {
            var result = classSelection.CandidateResults.Single(item => item.Element.Id == unsupported);
            result.Eligibility.State.Should().NotBe(EligibilityState.Eligible);
            result.Eligibility.Reasons.Should().Contain(reason => reason.Subject.Id == unsupported
                && reason.Dependencies.Any(subject => subject.Kind == "rule"));
        }
        var multipleReason = classSelection.CandidateResults.Single(item => item.Element.Id == "test:class:multiple")
            .Eligibility.Reasons.Single();
        multipleReason.Dependencies.Select(item => item.Id).Should().BeEquivalentTo("a", "b");
        var indirectReason = classSelection.CandidateResults.Single(item => item.Element.Id == "test:class:indirect")
            .Eligibility.Reasons.Single();
        indirectReason.Dependencies.Should().Contain(item => item.Id == "inner"
            && item.OriginId == "test:feature:wrapper");
        var context = new CompositionEditContext(CompositionEditKind.Choice, "test:character:one/class",
            EditAcceptanceCandidate.Create(Guid.NewGuid(), 0));
        CharacterComposition Choose(string classId)
        {
            var facts = new BuildFacts(
                new Dictionary<string, IReadOnlyList<string>> { ["test:character:one/class"] = [classId] },
                inputs, [], null, null, beforeFacts.AbilityGeneration, sourceIds: ["test:source"])
                { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };
            return new(new BuildPart("awaiting-choices"), facts);
        }

        foreach (var unsupported in new[] { "test:class:multiple", "test:class:indirect" })
        {
            provider.Invoking(value => value.Reconcile(before, Choose(unsupported), context))
                .Should().Throw<CharacterDependencyUnavailableException>();
            before.Facts!.AuthoredAdvancement!.Entries.Should().BeEmpty();
        }
        var supported = (CharacterComposition)provider.Reconcile(before, Choose("test:class:umbra"), context);
        supported.Facts!.AuthoredAdvancement!.Gains.Single().AcceptedBase.Should().Be(11);
        new BuildRules(pack, key.Content, ruleset).View(supported).Statistics
            .Single(item => item.Id == "hit-points").Value.Should().Be(11);
    }

    [TestMethod]
    public void AuthoredClassWithoutProgression_IsNotOfferedOrAcceptedWithoutAnEntry()
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var root = elements.Single(item => item!["id"]!.GetValue<string>() == "test:character:one")!;
        root["rules"]!.AsArray().Single(item => item!["id"]!.GetValue<string>() == "class")!
            ["options"]!["ids"]!.AsArray().Add("test:class:no-progression");
        root["rules"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"side","kind":"selection","options":{"ids":["test:feature:side"]}}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:class:no-progression","name":"No progression","type":"class",
             "ruleset":"DND5E5","source":"test:source","rules":[]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:feature:side","name":"Side","type":"feature",
             "ruleset":"DND5E5","source":"test:source","rules":[]}
            """));
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key]));
        var rules = new BuildRules(pack, key.Content, policy);
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy,
            DndMechanicRegistry.CreateDefault());
        var inputs = new Dictionary<string, int> { ["intelligence"] = 16, ["constitution"] = 8, ["dexterity"] = 10 };
        var empty = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(), inputs, [], null, null,
            new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };
        var before = new CharacterComposition(new BuildPart("awaiting-choices"), empty);
        const string decision = "test:character:one/class";
        const string unsupported = "test:class:no-progression";
        var forged = new CharacterComposition(before.Build, new BuildFacts(
            new Dictionary<string, IReadOnlyList<string>> { [decision] = [unsupported] },
            inputs, [], null, null, empty.AbilityGeneration, sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty });

        // act and assert
        var selection = rules.View(before).Selections.Single(item => item.Id == decision);
        selection.Options.Select(item => item.Id).Should().Contain("test:class:umbra");
        selection.Options.Select(item => item.Id).Should().NotContain(unsupported);
        selection.CandidateResults.Single(item => item.Element.Id == unsupported).Eligibility.Reasons
            .Should().Contain(item => item.Subject.Id == unsupported && item.Message.Contains("progression"));
        rules.Invoking(value => value.RecordChoice(before, decision, [unsupported])).Should().Throw<ArgumentException>();
        var context = new CompositionEditContext(CompositionEditKind.Choice, decision,
            EditAcceptanceCandidate.Create(Guid.NewGuid(), 0));
        provider.Invoking(value => value.Reconcile(before, forged, context))
            .Should().Throw<CharacterDependencyUnavailableException>();
        provider.Invoking(value => value.ValidatePersistedComposition(forged))
            .Should().Throw<InvalidSavedBuildCompositionException>();
        var dormant = new CharacterComposition(before.Build, empty with
        {
            AuthoredAdvancement = new(1, [new(Guid.NewGuid(), unsupported, decision, 1, false)], [])
        });
        provider.Invoking(value => value.ValidatePersistedComposition(dormant))
            .Should().Throw<InvalidSavedBuildCompositionException>();
        var side = rules.RecordChoice(before, "test:character:one/side", ["test:feature:side"]);
        provider.Invoking(value => value.Reconcile(before, side, new(CompositionEditKind.Choice,
            "test:character:one/side", EditAcceptanceCandidate.Create(Guid.NewGuid(), 0))))
            .Should().NotThrow();
        var valid = rules.RecordChoice(before, decision, ["test:class:umbra"]);
        var saved = (CharacterComposition)provider.Reconcile(before, valid, context);
        saved.Facts!.AuthoredAdvancement!.Entries.Should().ContainSingle(item => item.Active);
        before.Facts!.AuthoredAdvancement!.Entries.Should().BeEmpty();
    }

    [TestMethod]
    [DataRow(false, 8)]
    [DataRow(false, 16)]
    [DataRow(true, 8)]
    [DataRow(true, 16)]
    public void ConvergingGrantPaths_ClassifyDistinctIndirectOccurrence(bool reverse, int intelligence)
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var root = elements.Single(item => item!["id"]!.GetValue<string>() == "test:character:one")!;
        root["rules"]!.AsArray().Single(item => item!["id"]!.GetValue<string>() == "class")!
            ["options"]!["ids"]!.AsArray().Add("test:class:convergent");
        var grants = reverse
            ? """[{"id":"via-y","kind":"grant","target":"test:feature:y"},{"id":"direct","kind":"grant","target":"test:feature:hp"}]"""
            : """[{"id":"direct","kind":"grant","target":"test:feature:hp"},{"id":"via-y","kind":"grant","target":"test:feature:y"}]""";
        var convergent = JsonNode.Parse("""
            {"id":"test:class:convergent","name":"Convergent","type":"class","ruleset":"DND5E5","source":"test:source",
             "properties":{"progression":{"key":"class-level","minimum":1,"maximum":4}},"rules":[]}
            """)!;
        convergent["rules"] = JsonNode.Parse(grants);
        elements.Add(convergent);
        var hp = elements.Single(item => item!["id"]!.GetValue<string>() == "test:feature:vitality")!.DeepClone();
        hp["id"] = "test:feature:hp";
        hp["rules"]!.AsArray().Add(JsonNode.Parse("""{"id":"via-x","kind":"grant","target":"test:feature:x"}"""));
        elements.Add(hp);
        elements.Add(JsonNode.Parse("""
            {"id":"test:feature:y","name":"Y","type":"feature","ruleset":"DND5E5","source":"test:source",
             "rules":[{"id":"via-x","kind":"grant","target":"test:feature:x"}]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:feature:x","name":"X","type":"feature","ruleset":"DND5E5","source":"test:source",
             "rules":[{"id":"to-hp","kind":"grant","target":"test:feature:hp",
                       "requirement":{"subject":"character","abilityInput":"intelligence","atLeast":12}}]}
            """));
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key]));
        var rules = new BuildRules(pack, key.Content, policy);
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy,
            DndMechanicRegistry.CreateDefault());
        var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int> { ["intelligence"] = intelligence, ["constitution"] = 8, ["dexterity"] = 10 },
            [], null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };
        var before = new CharacterComposition(new BuildPart("awaiting-choices"), facts);
        const string decision = "test:character:one/class";
        const string candidate = "test:class:convergent";

        // act and assert
        var selection = rules.View(before).Selections.Single(item => item.Id == decision);
        selection.Options.Select(item => item.Id).Should().Contain("test:class:umbra");
        selection.Options.Select(item => item.Id).Should().NotContain(candidate);
        var reason = selection.CandidateResults.Single(item => item.Element.Id == candidate).Eligibility.Reasons.Single();
        reason.Subject.Id.Should().Be(candidate);
        reason.Dependencies.Should().Contain(item => item.Kind == "rule" && item.Id == "to-hp"
            && item.OriginId == "test:feature:x");
        rules.Invoking(value => value.RecordChoice(before, decision, [candidate])).Should().Throw<ArgumentException>();
        var forged = new CharacterComposition(before.Build, new BuildFacts(
            new Dictionary<string, IReadOnlyList<string>> { [decision] = [candidate] },
            facts.Inputs, [], null, null, facts.AbilityGeneration, sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty });
        provider.Invoking(value => value.Reconcile(before, forged, new(CompositionEditKind.Choice, decision,
            EditAcceptanceCandidate.Create(Guid.NewGuid(), 0)))).Should().Throw<CharacterDependencyUnavailableException>();
        var graph = new BuildOccurrenceGraph(pack,
            BuildEvaluationIntent.FromCompositionFacts(forged.Facts!, ["test:source"]),
            null, _ => false, _ => false, AuthoredAdvancementFacts.Empty);
        graph.Apply("test:character:one", "test:character:one", 0);
        graph.RecursiveEdges.Any(item => item.ElementId == "test:feature:hp" && item.RuleId == "to-hp")
            .Should().Be(intelligence >= 12);
        graph.Occurrences.Count(item => item.Element.Id == "test:feature:hp")
            .Should().Be(intelligence >= 12 ? 2 : 1);
    }

    [TestMethod]
    [DataRow("missing-hp")]
    [DataRow("wrong-key")]
    [DataRow("wrong-minimum")]
    [DataRow("wrong-maximum")]
    [DataRow("wrong-target")]
    [DataRow("wrong-modifier")]
    [DataRow("wrong-scope")]
    [DataRow("wrong-mechanic")]
    [DataRow("wrong-starting")]
    public void AuthoredClass_UnsupportedDeclarationsAreNotOffered(string variant)
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var classElement = elements.Single(item => item!["id"]!.GetValue<string>() == "test:class:umbra")!;
        var progression = classElement["properties"]!["progression"]!;
        var mechanic = elements.Single(item => item!["id"]!.GetValue<string>() == "test:feature:vitality")!
            ["properties"]!["hitPointGain"]!;
        switch (variant)
        {
            case "missing-hp": classElement["rules"]!.AsArray().Clear(); break;
            case "wrong-key": progression["key"] = "other-level"; break;
            case "wrong-minimum": progression["minimum"] = 2; break;
            case "wrong-maximum": progression["maximum"] = 21; break;
            case "wrong-target": mechanic["target"] = "other"; break;
            case "wrong-modifier": mechanic["modifier"] = "other.modifier"; break;
            case "wrong-scope": mechanic["scope"]!["progression"] = "other-level"; break;
            case "wrong-mechanic": mechanic["mechanic"]!["id"] = "other"; break;
            case "wrong-starting": mechanic["starting"] = "other"; break;
        }
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var rules = new BuildRules(pack, key.Content, new Ruleset(new AuthoredCapabilityKeys([key])));
        var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int>(), [], null, null, new AbilityGeneration("physical-dice", []),
            sourceIds: ["test:source"]) { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };

        // act and assert
        var selection = rules.View(new CharacterComposition(new BuildPart("awaiting-choices"), facts))
            .Selections.Single(item => item.Id == "test:character:one/class");
        selection.Options.Select(item => item.Id).Should().NotContain("test:class:umbra");
        selection.CandidateResults.Single().Eligibility.Reasons.Should()
            .Contain(item => item.Subject.Id == "test:class:umbra");
    }

    [TestMethod]
    [DataRow("\"key\":\"class-level\",\"minimum\":1", "\"key\":\"wrong\",\"key\":\"class-level\",\"minimum\":1", true)]
    [DataRow("\"progression\":{\"key\":\"class-level\",\"minimum\":1,\"maximum\":4}", "\"progression\":{\"key\":\"class-level\",\"minimum\":1,\"maximum\":4},\"progression\":{\"key\":\"class-level\",\"minimum\":1,\"maximum\":4}", true)]
    [DataRow("\"key\":\"class-level\",\"minimum\":1,\"maximum\":4", "\"key\":\"class-level\",\"maximum\":4", false)]
    [DataRow("\"die\":8,\"fixed\":5", "\"die\":8,\"die\":8,\"fixed\":5", true)]
    [DataRow("\"die\":8,\"fixed\":5", "\"die\":8", false)]
    public void AuthoredDeclarations_RejectDuplicateAndMissingFields(string original, string replacement, bool duplicate)
    {
        // arrange
        _content.Should().Contain(original);
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var altered = _content.Replace(original, replacement, StringComparison.Ordinal);

        // act and assert
        Action read = () => interpreter.Interpret(reader.Read(altered));
        if (duplicate)
        {
            read.Should().Throw<System.Text.Json.JsonException>();
        }
        else
        {
            read.Should().Throw<InvalidOperationException>();
        }
    }

    [TestMethod]
    [DataRow(8)]
    [DataRow(16)]
    public void ConditionalSelfGrant_IsNotARealHitPointOccurrence(int intelligence)
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var root = elements.Single(item => item!["id"]!.GetValue<string>() == "test:character:one")!;
        root["rules"]!.AsArray().Single(item => item!["id"]!.GetValue<string>() == "class")!
            ["options"]!["ids"]!.AsArray().Add("test:class:self");
        var self = elements.Single(item => item!["id"]!.GetValue<string>() == "test:class:umbra")!.DeepClone();
        self["id"] = "test:class:self";
        self["properties"]!["hitPointGain"] = elements.Single(item =>
            item!["id"]!.GetValue<string>() == "test:feature:vitality")!["properties"]!["hitPointGain"]!.DeepClone();
        self["rules"] = JsonNode.Parse("""
            [{"id":"self-hp","kind":"grant","target":"test:class:self",
              "requirement":{"subject":"character","abilityInput":"intelligence","atLeast":12}}]
            """);
        elements.Add(self);
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var rules = new BuildRules(pack, key.Content, new Ruleset(new AuthoredCapabilityKeys([key])));
        var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int> { ["intelligence"] = intelligence, ["constitution"] = 8, ["dexterity"] = 10 },
            [], null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };
        var before = new CharacterComposition(new BuildPart("awaiting-choices"), facts);
        const string decision = "test:character:one/class";

        // act and assert
        var selection = rules.View(before).Selections.Single(item => item.Id == decision);
        selection.Options.Select(item => item.Id).Should().Contain("test:class:umbra").And.NotContain("test:class:self");
        var reason = selection.CandidateResults.Single(item => item.Element.Id == "test:class:self").Eligibility.Reasons;
        reason.Should().Contain(item => item.Subject.Id == "test:class:self"
            && item.Message.Contains("recurs", StringComparison.OrdinalIgnoreCase)
            && item.Dependencies.Any(subject => subject.Kind == "rule" && subject.Id == "self-hp"));
        rules.Invoking(value => value.RecordChoice(before, decision, ["test:class:self"])).Should().Throw<ArgumentException>();
        var forged = new BuildFacts(new Dictionary<string, IReadOnlyList<string>> { [decision] = ["test:class:self"] },
            facts.Inputs, [], null, null, facts.AbilityGeneration, sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };
        var graph = new BuildOccurrenceGraph(pack, BuildEvaluationIntent.FromCompositionFacts(forged, ["test:source"]),
            null, _ => false, _ => false, AuthoredAdvancementFacts.Empty);
        graph.Apply("test:character:one", "test:character:one", 0);
        graph.RecursiveEdges.Any(item => item.ElementId == "test:class:self" && item.RuleId == "self-hp")
            .Should().Be(intelligence >= 12);
    }

    [TestMethod]
    public void ConditionalHitPointGrant_AbilityEditRetainsAndRestoresRealEntry()
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        document["elements"]!.AsArray().Single(item => item!["id"]!.GetValue<string>() == "test:class:umbra")!
            ["rules"]!.AsArray().Single()!["requirement"] = JsonNode.Parse("""
            {"subject":"character","abilityInput":"intelligence","atLeast":12}
            """);
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key]));
        var rules = new BuildRules(pack, key.Content, policy);
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy,
            DndMechanicRegistry.CreateDefault());
        var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int> { ["intelligence"] = 16, ["constitution"] = 8, ["dexterity"] = 10 },
            [], null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };
        var before = new CharacterComposition(new BuildPart("awaiting-choices"), facts);
        const string decision = "test:character:one/class";
        var selected = rules.RecordChoice(before, decision, ["test:class:umbra"]);
        var saved = (CharacterComposition)provider.Reconcile(before, selected,
            new(CompositionEditKind.Choice, decision, EditAcceptanceCandidate.Create(Guid.NewGuid(), 0)));
        var retained = saved.Facts!.AuthoredAdvancement!;
        var envelope = provider.CreateLegacyEnvelope(saved);
        var envelopeLedger = envelope.Facts!.AuthoredAdvancement!;
        var inactive = new CharacterComposition(envelope.Build, envelope.Facts with
        {
            AuthoredAdvancement = new(2, envelopeLedger.Entries.Select(item => item with { Active = false }).ToArray(),
                envelopeLedger.Gains)
        });
        var inactiveView = rules.View(inactive);
        inactiveView.Occurrences.Select(item => item.Element.Id).Should().NotContain("test:class:umbra");
        inactiveView.Selections.Single(item => item.Id == decision).CandidateResults
            .Single(item => item.Element.Id == "test:class:umbra").Eligibility.State.Should().Be(EligibilityState.Eligible);
        provider.ReconcileSelectedSlots(inactive).Entries.Single().Active.Should().BeTrue();

        // act
        var proposed = rules.AssignAbilities(saved,
            new Dictionary<string, int> { ["intelligence"] = 8, ["constitution"] = 8, ["dexterity"] = 10 });
        var proposedFacts = ((CharacterComposition)proposed).Facts!;
        var unavailable = new CharacterComposition(saved.Build,
            proposedFacts with { AuthoredAdvancement = envelopeLedger });
        provider.ReconcileSelectedSlots(unavailable).Entries.Single().Active.Should().BeTrue();
        rules.View(unavailable).Occurrences.Select(item => item.Element.Id).Should().NotContain("test:class:umbra");
        var dormantGain = envelopeLedger.Gains.Single() with { ModifierAtGain = -1, AcceptedBase = 7 };
        provider.HasRealGainModifier(unavailable, envelopeLedger, dormantGain).Should().BeFalse();
        var lowered = (CharacterComposition)provider.Reconcile(saved, proposed,
            new(CompositionEditKind.AbilityInput, null, EditAcceptanceCandidate.Create(Guid.NewGuid(), 1)));

        // assert
        var loweredLedger = lowered.Facts!.AuthoredAdvancement!;
        loweredLedger.Version.Should().Be(2);
        loweredLedger.Entries.Single().OwnerEvidence!.Kind.Should().Be("legacy-validation-baseline");
        (loweredLedger.Entries.Single() with { OwnerEvidence = null }).Should().Be(retained.Entries.Single());
        loweredLedger.Gains.Should().Equal(retained.Gains);
        lowered.Facts.Choices[decision].Should().Equal("test:class:umbra");
        var view = rules.View(lowered);
        view.Selections.Single(item => item.Id == decision).AnswerStatuses.Single().State.Should().Be(AnswerState.Invalid);
        view.Occurrences.Select(item => item.Element.Id).Should().NotContain("test:class:umbra");
        provider.ValidatePersistedComposition(lowered);
        var reopened = (CharacterComposition)policy.DeserializePersistedComposition(
            System.Text.Json.JsonSerializer.Serialize(lowered));
        provider.ValidatePersistedComposition(reopened);
        var context = CharacterCompositionValidationContext.Persisted(Guid.NewGuid(), Guid.NewGuid(), "DND5E5",
            key.Content, 1, pack.RawPackSha256);
        var evidence = new CharacterOperationEvidenceSet(CharacterOperationEvidencePhase.DirectCandidate, []);
        provider.ValidateOperationTransition(saved, reopened, context, evidence);
        var raised = rules.AssignAbilities(reopened,
            new Dictionary<string, int> { ["intelligence"] = 16, ["constitution"] = 8, ["dexterity"] = 10 });
        var restored = (CharacterComposition)provider.Reconcile(reopened, raised,
            new(CompositionEditKind.AbilityInput, null, EditAcceptanceCandidate.Create(Guid.NewGuid(), 2)));
        restored.Facts!.AuthoredAdvancement!.Entries.Single().EntryId.Should().Be(retained.Entries.Single().EntryId);
        restored.Facts.AuthoredAdvancement.Gains.Should().Equal(retained.Gains);
        provider.ValidateOperationTransition(reopened, restored, context, evidence);
        rules.View(restored).Selections.Single(item => item.Id == decision).AnswerStatuses.Single().State
            .Should().Be(AnswerState.Active);
    }

    [TestMethod]
    public void ConditionalDecisionOwner_AbilityEditRetainsAndRestoresRealEntry()
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var root = elements.Single(item => item!["id"]!.GetValue<string>() == "test:character:one")!;
        var rulesArray = root["rules"]!.AsArray();
        var selection = rulesArray.Single(item => item!["id"]!.GetValue<string>() == "class")!.DeepClone();
        rulesArray.Remove(rulesArray.Single(item => item!["id"]!.GetValue<string>() == "class"));
        rulesArray.Add(JsonNode.Parse("""
            {"id":"class-owner","kind":"grant","target":"test:feature:class-owner",
             "requirement":{"subject":"character","abilityInput":"intelligence","atLeast":12}}
            """));
        var owner = JsonNode.Parse("""
            {"id":"test:feature:class-owner","name":"Class owner","type":"feature",
             "ruleset":"DND5E5","source":"test:source","rules":[]}
            """)!;
        owner["rules"]!.AsArray().Add(selection);
        elements.Add(owner);
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key]));
        var rules = new BuildRules(pack, key.Content, policy);
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy,
            DndMechanicRegistry.CreateDefault());
        var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int> { ["intelligence"] = 16, ["constitution"] = 8, ["dexterity"] = 10 },
            [], null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };
        var before = new CharacterComposition(new BuildPart("awaiting-choices"), facts);
        const string decision = "test:character:one/class-owner/class";
        var selected = rules.RecordChoice(before, decision, ["test:class:umbra"]);
        var saved = (CharacterComposition)provider.Reconcile(before, selected,
            new(CompositionEditKind.Choice, decision, EditAcceptanceCandidate.Create(Guid.NewGuid(), 0)));
        var retained = saved.Facts!.AuthoredAdvancement!;

        // act
        var proposed = rules.AssignAbilities(saved,
            new Dictionary<string, int> { ["intelligence"] = 8, ["constitution"] = 8, ["dexterity"] = 10 });
        var lowered = (CharacterComposition)provider.Reconcile(saved, proposed,
            new(CompositionEditKind.AbilityInput, null, EditAcceptanceCandidate.Create(Guid.NewGuid(), 1)));

        // assert
        var loweredLedger = lowered.Facts!.AuthoredAdvancement!;
        loweredLedger.Version.Should().Be(2);
        loweredLedger.Entries.Single().Active.Should().BeFalse();
        loweredLedger.Entries.Single().EntryId.Should().Be(retained.Entries.Single().EntryId);
        loweredLedger.Entries.Single().OwnerEvidence!.Kind.Should().Be("legacy-validation-baseline");
        loweredLedger.Gains.Should().Equal(retained.Gains);
        lowered.Facts.Choices[decision].Should().Equal("test:class:umbra");
        rules.View(lowered).Occurrences.Select(item => item.Element.Id).Should().NotContain("test:class:umbra");
        provider.ValidatePersistedComposition(lowered);
        var reopened = (CharacterComposition)policy.DeserializePersistedComposition(
            System.Text.Json.JsonSerializer.Serialize(lowered));
        provider.ValidatePersistedComposition(reopened);
        var context = CharacterCompositionValidationContext.Persisted(Guid.NewGuid(), Guid.NewGuid(), "DND5E5",
            key.Content, 1, pack.RawPackSha256);
        var evidence = new CharacterOperationEvidenceSet(CharacterOperationEvidencePhase.DirectCandidate, []);
        provider.ValidateOperationTransition(saved, reopened, context, evidence);
        var raised = rules.AssignAbilities(reopened,
            new Dictionary<string, int> { ["intelligence"] = 16, ["constitution"] = 8, ["dexterity"] = 10 });
        var restored = (CharacterComposition)provider.Reconcile(reopened, raised,
            new(CompositionEditKind.AbilityInput, null, EditAcceptanceCandidate.Create(Guid.NewGuid(), 2)));
        restored.Facts!.AuthoredAdvancement!.Entries.Single().Active.Should().BeTrue();
        restored.Facts.AuthoredAdvancement.Entries.Single().EntryId.Should().Be(retained.Entries.Single().EntryId);
        restored.Facts.AuthoredAdvancement.Gains.Should().Equal(retained.Gains);
        provider.ValidateOperationTransition(reopened, restored, context, evidence);
    }

    [TestMethod]
    [DataRow(0, EligibilityState.Unresolved)]
    [DataRow(8, EligibilityState.Unmet)]
    [DataRow(16, EligibilityState.Eligible)]
    public void ConditionalDirectHitPointGrant_IsQualifiedBeforeOfferingClass(int intelligence, EligibilityState expected)
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        var classElement = document["elements"]!.AsArray()
            .Single(item => item!["id"]!.GetValue<string>() == "test:class:umbra")!;
        classElement["rules"]!.AsArray().Single()!["requirement"] = JsonNode.Parse("""
            {"subject":"character","abilityInput":"intelligence","atLeast":12}
            """);
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key]));
        var rules = new BuildRules(pack, key.Content, policy);
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy,
            DndMechanicRegistry.CreateDefault());
        var inputs = new Dictionary<string, int> { ["constitution"] = 8, ["dexterity"] = 10 };
        if (intelligence > 0)
        {
            inputs["intelligence"] = intelligence;
        }
        var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(), inputs, [], null, null,
            new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };
        var before = new CharacterComposition(new BuildPart("awaiting-choices"), facts);
        const string decision = "test:character:one/class";
        const string candidate = "test:class:umbra";

        // act and assert
        var selection = rules.View(before).Selections.Single(item => item.Id == decision);
        var result = selection.CandidateResults.Single(item => item.Element.Id == candidate).Eligibility;
        result.State.Should().Be(expected);
        if (expected == EligibilityState.Eligible)
        {
            var selected = rules.RecordChoice(before, decision, [candidate]);
            var saved = (CharacterComposition)provider.Reconcile(before, selected,
                new(CompositionEditKind.Choice, decision, EditAcceptanceCandidate.Create(Guid.NewGuid(), 0)));
            saved.Facts!.AuthoredAdvancement!.Entries.Should().ContainSingle(entry => entry.Active);
        }
        else
        {
            result.Reasons.Should().Contain(item => item.Subject.Id == candidate
                && item.Dependencies.Any(subject => subject.Kind == "rule" && subject.Id == "vitality"));
            result.Reasons.Should().Contain(item => item.Code == (intelligence == 0
                ? "requirement.input-missing" : "requirement.unmet"));
            rules.Invoking(value => value.RecordChoice(before, decision, [candidate])).Should().Throw<ArgumentException>();
            var forged = new CharacterComposition(before.Build, new BuildFacts(
                new Dictionary<string, IReadOnlyList<string>> { [decision] = [candidate] },
                inputs, [], null, null, facts.AbilityGeneration, sourceIds: ["test:source"])
                { AuthoredAdvancement = AuthoredAdvancementFacts.Empty });
            provider.Invoking(value => value.Reconcile(before, forged,
                new(CompositionEditKind.Choice, decision, EditAcceptanceCandidate.Create(Guid.NewGuid(), 0))))
                .Should().Throw<ArgumentException>();
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ConditionalDirectHitPointGrant_UsesRealClassSiblingsWithoutItsOwnEffects(bool independentSibling)
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var classElement = elements.Single(item => item!["id"]!.GetValue<string>() == "test:class:umbra")!;
        var hp = elements.Single(item => item!["id"]!.GetValue<string>() == "test:feature:vitality")!;
        classElement["rules"]!.AsArray().Single()!["requirement"] = JsonNode.Parse("""
            {"subject":"character","statistic":"test.unlock","atLeast":1}
            """);
        var statistic = JsonNode.Parse("""
            {"id":"unlock","kind":"statistic","target":{"subject":"character","statistic":"test.unlock"},
             "operation":"increase","value":1}
            """);
        (independentSibling ? classElement : hp)["rules"]!.AsArray().Add(statistic);
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var rules = new BuildRules(pack, key.Content, new Ruleset(new AuthoredCapabilityKeys([key])));
        var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int> { ["intelligence"] = 16, ["constitution"] = 8, ["dexterity"] = 10 },
            [], null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };

        // act and assert
        var selection = rules.View(new CharacterComposition(new BuildPart("awaiting-choices"), facts))
            .Selections.Single(item => item.Id == "test:character:one/class");
        var state = selection.CandidateResults.Single(item => item.Element.Id == "test:class:umbra").Eligibility.State;
        if (independentSibling)
        {
            state.Should().Be(EligibilityState.Eligible);
        }
        else
        {
            state.Should().NotBe(EligibilityState.Eligible);
        }
    }

    [TestMethod]
    [DataRow("""{"subject":"character-level","atLeast":0}""", EligibilityState.Eligible)]
    [DataRow("""{"subject":"character-level","atLeast":1}""", EligibilityState.Unmet)]
    [DataRow("""{"subject":"current-or-nearest","progression":"class-level","atLeast":1}""", EligibilityState.Unresolved)]
    public void ConditionalDirectHitPointGrant_UsesRealLevelEvidence(string requirement, EligibilityState expected)
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        var classElement = document["elements"]!.AsArray()
            .Single(item => item!["id"]!.GetValue<string>() == "test:class:umbra")!;
        classElement["rules"]!.AsArray().Single()!["requirement"] = JsonNode.Parse(requirement);
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var rules = new BuildRules(pack, key.Content, new Ruleset(new AuthoredCapabilityKeys([key])));
        var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int> { ["intelligence"] = 16, ["constitution"] = 8, ["dexterity"] = 10 },
            [], null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };

        // act and assert
        var selection = rules.View(new CharacterComposition(new BuildPart("awaiting-choices"), facts))
            .Selections.Single(item => item.Id == "test:character:one/class");
        selection.CandidateResults.Single(item => item.Element.Id == "test:class:umbra")
            .Eligibility.State.Should().Be(expected);
    }

    [TestMethod]
    public void CandidateElementCharacterLevelRequirement_AtZeroDoesNotCrashOrOfferCandidate()
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        var candidate = document["elements"]!.AsArray()
            .Single(element => element!["id"]!.GetValue<string>() == "test:class:umbra")!;
        candidate["requirement"] = JsonNode.Parse("""{"subject":"character-level","atLeast":1}""");
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var rules = new BuildRules(pack, key.Content, new Ruleset(new AuthoredCapabilityKeys([key])));
        var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int>(), [], null, null, new AbilityGeneration("physical-dice", []),
            sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };

        // act
        var selection = rules.View(new CharacterComposition(new BuildPart("awaiting-choices"), facts))
            .Selections.Single(item => item.Id == "test:character:one/class");

        // assert
        selection.Options.Should().NotContain(item => item.Id == "test:class:umbra");
        var evaluation = selection.CandidateResults.Single(item => item.Element.Id == "test:class:umbra");
        evaluation.Eligibility.State.Should().Be(EligibilityState.Unmet);
        evaluation.Eligibility.Reasons.Should().Contain(item => item.Code == "requirement.unmet");

        // The class cannot satisfy its own requirement from its excluded occurrence.
        var entry = Guid.NewGuid();
        var retained = new BuildFacts(
            new Dictionary<string, IReadOnlyList<string>> { ["test:character:one/class"] = ["test:class:umbra"] },
            new Dictionary<string, int>(), [], null, null, new AbilityGeneration("physical-dice", []),
            sourceIds: ["test:source"])
        {
            AuthoredAdvancement = new(1, [new(entry, "test:class:umbra", "test:character:one/class", 1, true)],
            [new(Guid.NewGuid(), entry, "vitality", "test:feature:vitality", 1,
                "automatic-starting", null, null, "pending", null, null)])
        };
        var retainedView = rules.View(new CharacterComposition(new BuildPart("awaiting-choices"), retained));
        var status = retainedView.Selections.Single(item => item.Id == "test:character:one/class")
            .AnswerStatuses.Single();
        status.State.Should().Be(AnswerState.Invalid);
        status.Reasons.Should().Contain(item => item.Code == "requirement.level-unresolved");
        retainedView.Occurrences.Should().NotContain(item => item.Element.Id == "test:class:umbra");
    }

    [TestMethod]
    public void CandidateShape_DoesNotTreatAConditionalRecursiveBackEdgeAsAnotherGrant()
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var vitality = elements.Single(item => item!["id"]!.GetValue<string>() == "test:feature:vitality")!;
        vitality["rules"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"wrapper","kind":"grant","target":"test:feature:wrapper"}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"test:feature:wrapper","name":"Wrapper","type":"feature",
             "ruleset":"DND5E5","source":"test:source","rules":[
               {"id":"back","kind":"grant","target":"test:feature:vitality",
                "requirement":{"subject":"character","abilityInput":"intelligence","atLeast":20}}
             ]}
            """));
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var rules = new BuildRules(pack, key.Content, new Ruleset(new AuthoredCapabilityKeys([key])));
        var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int> { ["intelligence"] = 16 }, [], null, null,
            new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
            { AuthoredAdvancement = AuthoredAdvancementFacts.Empty };

        // act
        var selection = rules.View(new CharacterComposition(new BuildPart("awaiting-choices"), facts))
            .Selections.Single(item => item.Id == "test:character:one/class");

        // assert
        selection.Options.Should().Contain(item => item.Id == "test:class:umbra");
        selection.CandidateResults.Single(item => item.Element.Id == "test:class:umbra")
            .Eligibility.State.Should().Be(EligibilityState.Eligible);
    }

    [TestMethod]
    public void CandidateElementLevelRequirements_UseActualDecisionOwnerAndRevalidateRetainedChoices()
    {
        // arrange
        var document = JsonNode.Parse(_content)!;
        var elements = document["elements"]!.AsArray();
        var root = elements.Single(item => item!["id"]!.GetValue<string>() == "test:character:one")!;
        root["rules"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"root-options","kind":"selection","options":{"ids":[
              "test:feature:zero","test:feature:character-two","test:feature:root-nearest-two","test:feature:free"]}}
            """));
        var classElement = elements.Single(item => item!["id"]!.GetValue<string>() == "test:class:umbra")!;
        classElement["rules"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"class-options","kind":"selection","options":{"ids":[
              "test:feature:character-two","test:feature:nearest-two","test:feature:free"]}}
            """));
        foreach (var (name, requirement) in new[]
        {
            ("zero", """{"subject":"character-level","atLeast":0}"""),
            ("character-two", """{"subject":"character-level","atLeast":2}"""),
            ("nearest-two", """{"subject":"current-or-nearest","progression":"class-level","atLeast":2}"""),
            ("root-nearest-two", """{"subject":"current-or-nearest","progression":"class-level","atLeast":2}"""),
            ("free", "null")
        })
        {
            var feature = JsonNode.Parse($$"""
                {"id":"test:feature:{{name}}","name":"{{name}}","type":"feature",
                 "ruleset":"DND5E5","source":"test:source","rules":[]}
                """)!;
            if (requirement != "null")
            {
                feature["requirement"] = JsonNode.Parse(requirement);
            }
            elements.Add(feature);
        }
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var rules = new BuildRules(pack, key.Content, new Ruleset(new AuthoredCapabilityKeys([key])));
        var entry = Guid.NewGuid();
        const string rootSelection = "test:character:one/root-options";
        const string classSelection = "test:character:one/class/test:class:umbra/class-options";
        BuildView Evaluate(int level, bool retain)
        {
            var choices = new Dictionary<string, IReadOnlyList<string>>();
            var entries = new List<AuthoredClassEntry>();
            var gains = new List<AuthoredHitPointGain>();
            if (level > 0)
            {
                choices["test:character:one/class"] = ["test:class:umbra"];
                entries.Add(new(entry, "test:class:umbra", "test:character:one/class", level, true));
                gains.Add(new(Guid.NewGuid(), entry, "vitality", "test:feature:vitality", 1,
                    "automatic-starting", null, null, "accepted", 3, 11));
                if (level > 1)
                {
                    gains.Add(new(Guid.NewGuid(), entry, "vitality", "test:feature:vitality", 2,
                        "fixed", 5, null, "accepted", 3, 8));
                }
                if (retain)
                {
                    choices[classSelection] = ["test:feature:nearest-two"];
                }
            }
            var facts = new BuildFacts(choices,
                new Dictionary<string, int> { ["intelligence"] = 16, ["constitution"] = 8, ["dexterity"] = 10 },
                [], null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
                { AuthoredAdvancement = new(1, entries, gains) };
            return rules.View(new CharacterComposition(new BuildPart("awaiting-choices"), facts));
        }
        static EligibilityState State(Selection selection, string name)
        {
            return selection.CandidateResults.Single(item => item.Element.Id == $"test:feature:{name}").Eligibility.State;
        }

        // act and assert - Character Level zero does not invent a class origin.
        var zero = Evaluate(0, false).Selections.Single(item => item.Id == rootSelection);
        State(zero, "zero").Should().Be(EligibilityState.Eligible);
        State(zero, "character-two").Should().Be(EligibilityState.Unmet);
        State(zero, "root-nearest-two").Should().Be(EligibilityState.Unresolved);
        State(zero, "free").Should().Be(EligibilityState.Eligible);

        // act and assert - a real class owner supplies its own level.
        var first = Evaluate(1, true);
        var firstRoot = first.Selections.Single(item => item.Id == rootSelection);
        State(firstRoot, "root-nearest-two").Should().Be(EligibilityState.Unresolved);
        var firstClass = first.Selections.Single(item => item.Id == classSelection);
        State(firstClass, "character-two").Should().Be(EligibilityState.Unmet);
        State(firstClass, "nearest-two").Should().Be(EligibilityState.Unmet);
        State(firstClass, "free").Should().Be(EligibilityState.Eligible);
        firstClass.AnswerStatuses.Single().State.Should().Be(AnswerState.Invalid);
        first.Occurrences.Should().NotContain(item => item.Element.Id == "test:feature:nearest-two");

        // act and assert - the same retained answer becomes active when its level returns.
        var second = Evaluate(2, true);
        var secondRoot = second.Selections.Single(item => item.Id == rootSelection);
        State(secondRoot, "character-two").Should().Be(EligibilityState.Eligible);
        State(secondRoot, "root-nearest-two").Should().Be(EligibilityState.Unresolved);
        State(secondRoot, "free").Should().Be(EligibilityState.Eligible);
        var secondClass = second.Selections.Single(item => item.Id == classSelection);
        State(secondClass, "character-two").Should().Be(EligibilityState.Eligible);
        State(secondClass, "nearest-two").Should().Be(EligibilityState.Eligible);
        secondClass.AnswerStatuses.Single().State.Should().Be(AnswerState.Active);
        second.Occurrences.Should().Contain(item => item.Element.Id == "test:feature:nearest-two");
    }

    [TestMethod]
    public void ActualGrantedMechanic_UsesDeclaredIntelligenceAndRetainedBases()
    {
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(_content));
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "test:character:one",
            "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key]));
        var rules = new BuildRules(pack, key.Content, policy);
        var entryId = Guid.NewGuid();
        var facts = new BuildFacts(
            new Dictionary<string, IReadOnlyList<string>> { ["test:character:one/class"] = ["test:class:umbra"] },
            new Dictionary<string, int> { ["intelligence"] = 16, ["constitution"] = 8, ["dexterity"] = 10 },
            [], null, null, new AbilityGeneration("physical-dice", []), sourceIds: ["test:source"])
        {
            AuthoredAdvancement = new(1, [new(entryId, "test:class:umbra", "test:character:one/class", 2, true)],
            [
                new(Guid.NewGuid(), entryId, "vitality", "test:feature:vitality", 1,
                    "automatic-starting", null, null, "accepted", 3, 11),
                new(Guid.NewGuid(), entryId, "vitality", "test:feature:vitality", 2,
                    "fixed", 5, null, "accepted", 3, 8)
            ])
        };
        var composition = new CharacterComposition(new BuildPart("awaiting-choices"), facts);
        var provider = new AuthoredAdvancementCapabilityProvider(key, pack.RawPackSha256, pack, policy,
            DndMechanicRegistry.CreateDefault());
        provider.ValidatePersistedComposition(composition);
        var invalidDigest = () => new AuthoredAdvancementCapabilityProvider(key, new string('A', 64), pack,
            policy, DndMechanicRegistry.CreateDefault());
        invalidDigest.Should().Throw<InvalidOperationException>();
        var saved = facts.AuthoredAdvancement!;
        var forged = facts with { AuthoredAdvancement = new(saved.Version, saved.Entries,
            saved.Gains.Select(gain => gain.AttainedLevel == 1 ? gain with { AcceptedBase = 99 } : gain).ToArray()) };
        provider.Invoking(value => value.ValidatePersistedComposition(
            new CharacterComposition(new BuildPart("awaiting-choices"), forged)))
            .Should().Throw<InvalidSavedBuildCompositionException>();
        rules.Validate(composition);
        rules.View(composition).Statistics.Single(item => item.Id == "hit-points").Value.Should().Be(19);

        var changed = new BuildFacts(facts.Choices,
            new Dictionary<string, int> { ["intelligence"] = 18, ["constitution"] = 8, ["dexterity"] = 10 },
            [], null, null, facts.AbilityGeneration, sourceIds: ["test:source"])
            { AuthoredAdvancement = facts.AuthoredAdvancement };
        var current = rules.View(new CharacterComposition(new BuildPart("awaiting-choices"), changed));
        current.Statistics.Single(item => item.Id == "hit-points").Value.Should().Be(21);
        var unresolvedFacts = new BuildFacts(facts.Choices,
            new Dictionary<string, int> { ["constitution"] = 8, ["dexterity"] = 10 },
            [], null, null, facts.AbilityGeneration, sourceIds: ["test:source"])
            { AuthoredAdvancement = facts.AuthoredAdvancement };
        var unresolved = rules.View(new CharacterComposition(new BuildPart("awaiting-choices"), unresolvedFacts));
        var hitPoints = unresolved.Statistics.Single(item => item.Id == "hit-points");
        hitPoints.Value.Should().BeNull();
        hitPoints.CalculationIssues.Should().Contain(issue => issue.Code == "calculation.unresolved"
            && issue.Dependencies.Any(subject => subject.Kind == "ability" && subject.Id == "intelligence"));
        unresolved.Statistics.Single(item => item.Id == "constitution.modifier").Value.Should().Be(-1);
        unresolvedFacts.AuthoredAdvancement!.Gains.Select(gain => gain.AcceptedBase).Should().Equal(11, 8);
    }

    private const string _content = """
        {
          "format":"starlights-content/1","id":"test-pack","version":"1.0.0",
          "name":"Test","licence":"MIT","attribution":"Original synthetic test content.",
          "sources":[{"id":"test:source","name":"Test source"}],
          "elements":[
            {"id":"test:character:one","name":"Character","type":"character","ruleset":"DND5E5","source":"test:source",
             "rules":[
               {"id":"int","kind":"grant","target":"test:ability:intelligence"},
               {"id":"con","kind":"grant","target":"test:ability:constitution"},
               {"id":"dex","kind":"grant","target":"test:ability:dexterity"},
               {"id":"class","kind":"selection","options":{"ids":["test:class:umbra"]}}
             ]},
            {"id":"test:ability:intelligence","name":"Intelligence","type":"ability","ruleset":"DND5E5","source":"test:source",
             "ability":{"prefix":"intelligence","modifier":"floor((intelligence.score - 10) / 2)"},"rules":[]},
            {"id":"test:ability:constitution","name":"Constitution","type":"ability","ruleset":"DND5E5","source":"test:source",
             "ability":{"prefix":"constitution","modifier":"floor((constitution.score - 10) / 2)"},"rules":[]},
            {"id":"test:ability:dexterity","name":"Dexterity","type":"ability","ruleset":"DND5E5","source":"test:source",
             "ability":{"prefix":"dexterity","modifier":"floor((dexterity.score - 10) / 2)"},"rules":[]},
            {"id":"test:class:umbra","name":"Umbra","type":"class","ruleset":"DND5E5","source":"test:source",
             "properties":{"progression":{"key":"class-level","minimum":1,"maximum":4}},
             "rules":[{"id":"vitality","kind":"grant","target":"test:feature:vitality"}]},
            {"id":"test:feature:vitality","name":"Vitality","type":"feature","ruleset":"DND5E5","source":"test:source",
             "properties":{"hitPointGain":{"mechanic":{"id":"DND5E5.hit-point-gain","version":1},
               "scope":{"kind":"per-attained-level","progression":"class-level","subject":"current-or-nearest"},
               "target":"hit-points","die":8,"fixed":5,"modifier":"intelligence.modifier","starting":"maximum-die"}},
             "rules":[]}
          ]
        }
        """;
}
