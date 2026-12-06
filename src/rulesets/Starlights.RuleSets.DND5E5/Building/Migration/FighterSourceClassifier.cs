using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.RuleSets.DND5E5.Building.Migration;

/// <summary>
/// Pure classifier for the frozen current-app 0.2.0 Fighter source. It neither persists
/// nor maps target facts. Projection dormancy is consulted only after finite declaration
/// checks, and is never proof that a historical writer accepted the saved instance.
/// </summary>
public static class FighterSourceClassifier
{
    /// <summary>
    /// Identifies this finite source policy, not a target schema or acceptance version.
    /// </summary>
    public const string PolicyVersion = "current-app-0.2.0-fighter-source-v1";

    private const string _root = "srd521:character:default";
    private const string _fighter = _root + "/class/srd521:class:fighter";
    private const string _human = _root + "/species/srd521:species:human";
    private const string _soldier = _root + "/background/srd521:background:soldier";
    private const string _digest = "D31736058749597DBFB94BD9D7EFFDC56D19E8E56BC002E1E7450A0AA934518C";
    private static readonly IReadOnlyDictionary<string, DecisionPolicy> _decisions = CreatePolicies();

    /// <summary>
    /// Checks scoped authority, exact binding/digest/policy, strict saved decoding, the
    /// source validator, finite origins and current source context. Authority must come
    /// from an owner-scoped orchestrator check outside this component. Invalid candidate
    /// eligibility or unprovable origins are unresolved, not automatically corrupt.
    /// A positive result is not full composition coverage, migration approval or AC-20.
    /// Diagnostics use finite reason codes and document-qualified RFC 6901 pointers;
    /// this replaces the earlier bracket-path diagnostic contract.
    /// </summary>
    public static FighterSourceClassification Classify(Guid ownerId, Guid characterId,
        SourceClassAuthority authority, CharacterContentBinding binding, ContentPackDocument document,
        string compositionJson, string policyVersion, string rulesetId)
    {
        var scoped = authority is not null && ownerId != Guid.Empty && characterId != Guid.Empty
            && authority.OwnerId == ownerId && authority.CharacterId == characterId;
        if (!scoped || authority!.Origin != SourceClassOrigin.CompositionOnly)
        {
            return Unresolved(scoped && authority!.Origin is SourceClassOrigin.Mixed or SourceClassOrigin.Legacy
                ? "source.class-authority-mixed" : "source.class-authority-unknown", "Source#/LegacyClassCount");
        }

        if (policyVersion != PolicyVersion || binding is null || document is null
            || rulesetId != "DND5E5" || binding.PackId != "srd-5.2.1"
            || binding.PackVersion != "0.2.0" || binding.CharacterElementId != _root
            || document.RulesetId != rulesetId || document.Id != binding.PackId
            || document.Version != binding.PackVersion || document.RawPackSha256 != _digest)
        {
            return Unresolved("source.policy-binding-unresolved", "Source#/Content");
        }

        try
        {
            var composition = new Ruleset().DeserializePersistedComposition(compositionJson);
            var rules = new BuildRules(new ContentPackInterpreter().Interpret(document), binding);
            rules.Validate(composition);
            var facts = BuildRules.Facts(composition);
            foreach (var (key, answers) in facts.Choices)
            {
                if (!_decisions.TryGetValue(key, out var policy))
                {
                    return Unresolved("source.origin-undeclared", FighterMigrationPath.Choice(key));
                }

                if (answers.Count > policy.Maximum)
                {
                    return Unresolved("source.answer-count-invalid", FighterMigrationPath.Choice(key));
                }

                for (var index = 0; index < answers.Count; index++)
                {
                    if (answers.Take(index).Contains(answers[index], StringComparer.Ordinal))
                    {
                        return Unresolved("source.answer-duplicate", FighterMigrationPath.Choice(key) + "/" + index);
                    }
                    if (!policy.Answers.Contains(answers[index], StringComparer.Ordinal))
                    {
                        return Unresolved("source.answer-undeclared", FighterMigrationPath.Choice(key) + "/" + index);
                    }
                }
            }

            // Root intent must be established by the exact root, not a child or a label.
            if (!facts.Choices.TryGetValue(_root + "/class", out var rootAnswers) || rootAnswers.Count == 0)
            {
                return new(FighterSourceDisposition.NotApplicableNoWrite, "source.fighter-root-absent",
                    FighterMigrationPath.Choice(_root + "/class"));
            }

            var view = rules.View(composition);
            var excluded = facts.SourceIds is { Count: 0 };
            var rootStatus = view.RetainedAnswers.SingleOrDefault(value =>
                value.DecisionId == _root + "/class" && value.AnswerId == "srd521:class:fighter");
            if (rootStatus is null || (excluded
                    ? !IsSourceExcludedAnswer(rootStatus)
                    : rootStatus.State != AnswerState.Active))
            {
                return Unresolved("source.fighter-context-unclassified", FighterMigrationPath.Choice(_root + "/class"));
            }

            foreach (var (key, answers) in facts.Choices)
            {
                var policy = _decisions[key];
                var parentPresent = policy.Parent is null
                    || facts.Choices.TryGetValue(policy.Parent, out var parents)
                        && parents.Contains(policy.ParentAnswer!, StringComparer.Ordinal);
                var selection = view.Selections.SingleOrDefault(value => value.Id == key);
                if (parentPresent && selection is null && !excluded)
                {
                    return Unresolved("source.parent-context-unclassified", FighterMigrationPath.Choice(key));
                }

                for (var index = 0; index < answers.Count; index++)
                {
                    var answer = answers[index];
                    var retained = view.RetainedAnswers.SingleOrDefault(value => value.DecisionId == key && value.AnswerId == answer);
                    var expectedDormant = !parentPresent || selection is null;
                    if (retained is null
                        || expectedDormant && (retained.State != AnswerState.Dormant
                            || retained.Reasons.Count == 0
                            || retained.Reasons.Any(reason => reason.Code != "decision.unavailable"))
                        || !expectedDormant && retained.State != AnswerState.Active
                            && !(excluded && IsSourceExcludedAnswer(retained)))
                    {
                        return Unresolved("source.parent-context-unclassified", FighterMigrationPath.Choice(key) + "/" + index);
                    }
                }
            }

            return new(FighterSourceDisposition.WriterCompatible, "source-writer-compatible", "Source.Composition#/Facts/Choices", facts, excluded);
        }
        catch (JsonException)
        {
            return new(FighterSourceDisposition.SourceInvalidNoWrite, "source.payload-malformed", "Source.Composition#");
        }
        catch (InvalidSavedBuildCompositionException)
        {
            return new(FighterSourceDisposition.SourceInvalidNoWrite, "source.contract-invalid", "Source.Composition#");
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            // Unsupported interpretation/evaluation must not become permission to write.
            return Unresolved("source.evaluation-unresolved", "Source.Composition#");
        }
    }

    private static FighterSourceClassification Unresolved(string code, string path)
    {
        return new(FighterSourceDisposition.UnresolvedNoWrite, code, path);
    }

    private static bool IsSourceExcludedAnswer(RecordedAnswer answer)
    {
        return answer.State == AnswerState.Invalid && answer.Reasons.Count > 0
            && answer.Reasons.All(reason => reason.Code == "candidate.source-excluded");
    }

    private static IReadOnlyDictionary<string, DecisionPolicy> CreatePolicies()
    {
        string[] skills = ["skill:acrobatics", "skill:animal-handling", "skill:athletics", "skill:history",
            "skill:insight", "skill:intimidation", "skill:persuasion", "skill:perception", "skill:survival"];
        return new Dictionary<string, DecisionPolicy>(StringComparer.Ordinal)
        {
            [_root + "/class"] = Policy(1, ["class:fighter"]),
            [_root + "/species"] = Policy(1, ["species:human"]),
            [_root + "/background"] = Policy(1, ["background:soldier"]),
            [_root + "/languages"] = Policy(2, ["language:dwarvish", "language:elvish"]),
            [_human + "/size"] = Policy(1, ["size:medium", "size:small"], "species", "species:human"),
            [_human + "/skillful"] = Policy(1, skills, "species", "species:human"),
            [_human + "/versatile"] = Policy(1, ["origin-feat:alert", "origin-feat:savage-attacker"], "species", "species:human"),
            [_soldier + "/ability-increases"] = Policy(1, ["soldier-increases:str-con", "soldier-increases:str-dex",
                "soldier-increases:dex-str", "soldier-increases:dex-con", "soldier-increases:con-str",
                "soldier-increases:con-dex", "soldier-increases:all"], "background", "background:soldier"),
            [_soldier + "/gaming-set"] = Policy(1, ["gaming-set:dice"], "background", "background:soldier"),
            [_soldier + "/equipment"] = Policy(1, ["soldier-package:a", "soldier-package:b"], "background", "background:soldier"),
            [_fighter + "/skills"] = Policy(2, skills, "class", "class:fighter"),
            [_fighter + "/fighting-style"] = Policy(1, ["fighting-style:defense"], "class", "class:fighter"),
            [_fighter + "/masteries"] = Policy(3, ["mastery:greatsword", "mastery:flail", "mastery:javelin"], "class", "class:fighter"),
            [_fighter + "/equipment"] = Policy(1, ["fighter-package:a", "fighter-package:c"], "class", "class:fighter")
        };
    }

    private static DecisionPolicy Policy(int maximum, string[] answers, string? parent = null, string? parentAnswer = null)
    {
        return new(maximum, answers.Select(value => "srd521:" + value).ToArray(),
            parent is null ? null : _root + "/" + parent, parentAnswer is null ? null : "srd521:" + parentAnswer);
    }

    private sealed record DecisionPolicy(int Maximum, string[] Answers, string? Parent, string? ParentAnswer);
}
