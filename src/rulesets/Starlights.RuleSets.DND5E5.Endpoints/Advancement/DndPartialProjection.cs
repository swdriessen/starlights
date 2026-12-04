using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.DndPartialResults;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

// Projects only from the same state and view used for the enclosing F05 response.
internal static class DndPartialProjection
{
    internal static DndPartialResults Project(
        CharacterEditState state, BuildRules rules, BuildView view,
        CharacterAdvancementCapabilityProvider provider)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Advancement.DND5E5.ProjectPartialResults");
        var advancement = DndAdvancementProjection.Project(state, rules, view, provider);
        var status = state.Status switch
        {
            "pending" => ProcessingStatus.Pending,
            "ready" => ProcessingStatus.Ready,
            "failed" => ProcessingStatus.Failed,
            _ => throw new CharacterCapabilityEditConflictException("character.calculation-unavailable")
        };
        if (status != ProcessingStatus.Ready)
        {
            return new(state.Revision, status, null, null)
            {
                IncludeWeaponFields = rules.Content.PackVersion is "1.2.0" or "1.3.0",
                IncludeFeatSenseFields = rules.Content.PackId == "srd-5.2.1-f05"
                    && rules.Content.PackVersion == "1.3.0"
            };
        }

        var composition = state.Character.Build!.Composition;
        var facts = BuildRules.Facts(composition).Advancement!;
        // These paths are not yet qualified in production. Keep independent level and
        // gain values, but do not label baseline-dependent values as current.
        var baselineUnverified = provider.HasUnverifiedClassChoices(composition, view)
            || rules.Content.PackVersion == "1.0.0" && facts.Entries.Any(entry => entry.Active && entry.ClassLevel > 1);
        var hasFighter = advancement.CharacterLevel is not null;
        if (hasFighter && (view.Statistics.Count(statistic => statistic.Id == "level") != 1
            || view.Statistics.Count(statistic => statistic.Id == "hit-points") != 1))
        {
            throw new CharacterCapabilityEditConflictException("character.calculation-unavailable");
        }

        var activeGains = advancement.Gains.Where(gain => gain.Activity == DndAdvancementResponse.GainActivity.Active).ToArray();
        var savedEntry = facts.Entries.SingleOrDefault(entry => entry.Active);
        var classHitPointSource = savedEntry is null
            ? null : $"{savedEntry.GrantOccurrence}/{savedEntry.ClassElementId}/hit-points";
        var gainSources = activeGains.Select(gain => gain.GainId.ToString("D")).ToArray();
        var hpStatistic = hasFighter ? view.Statistics.Single(statistic => statistic.Id == "hit-points") : null;
        var additionalHitPointSources = hpStatistic?.Sources
            .Where(source => source != classHitPointSource && !gainSources.Contains(source, StringComparer.Ordinal))
            .ToArray() ?? [];
        int? gainMaximum = hasFighter && activeGains.Length > 0
            && activeGains.All(gain => gain.CurrentContribution is not null)
                ? Math.Max(1, activeGains.Sum(gain => gain.CurrentContribution!.Value))
                : null;
        // Do not lose independent hit-point grants or reuse a level-one result when
        // a historical higher-level binding has not recalculated those grants.
        int? maxHitPoints = null;
        if (gainMaximum is not null)
        {
            if (additionalHitPointSources.Length == 0)
            {
                maxHitPoints = gainMaximum;
            }
            else if (!baselineUnverified && hpStatistic is { Value: not null, CalculationIssues.Count: 0 })
            {
                maxHitPoints = hpStatistic.Value;
            }
        }
        var statistics = view.Statistics.Select(statistic =>
        {
            SemanticRole? role = hasFighter ? statistic.Id switch
            {
                "level" => SemanticRole.CharacterLevel,
                "hit-points" => SemanticRole.MaximumHitPoints,
                _ => null
            } : null;
            var value = role switch
            {
                SemanticRole.CharacterLevel => advancement.CharacterLevel,
                SemanticRole.MaximumHitPoints => maxHitPoints,
                _ when baselineUnverified => null,
                _ => statistic.Value
            };
            CharacterReasonResponse[] issues;
            if (value is not null && (role is not null || statistic.CalculationIssues.Count == 0))
            {
                issues = [];
            }
            else
            {
                value = null;
                if (role == SemanticRole.MaximumHitPoints)
                {
                    issues = gainMaximum is null
                        ? [Issue("constitution-unresolved", "The current Hit Point gains could not be resolved.",
                            "statistic", statistic.Id, [new("ability", "constitution", null)])]
                        : [Issue("advancement.calculation-unavailable",
                            "Additional Hit Point contributions are not resolved.", "statistic", statistic.Id)];
                }
                else if (baselineUnverified && role is null)
                {
                    issues = [Issue("advancement.calculation-unavailable",
                        "This result depends on unverified advancement mechanics.", "statistic", statistic.Id)];
                }
                else
                {
                    issues = statistic.CalculationIssues.Select(Reason).ToArray();
                }
                if (issues.Length == 0)
                {
                    issues = [Issue("calculation.unresolved", "The current statistic is unresolved.", "statistic", statistic.Id)];
                }
            }
            var sources = role == SemanticRole.MaximumHitPoints
                ? gainSources.Concat(additionalHitPointSources).ToArray()
                : statistic.Sources;
            return new DndPartialResults.Statistic(statistic.Id, statistic.Name, role,
                value is null ? ResultState.Unresolved : ResultState.Resolved,
                value, null, sources, Array.AsReadOnly(issues));
        }).ToArray();
        var entries = view.Entries.Select(entry =>
        {
            var unresolved = baselineUnverified && entry.DependsOnCalculation || entry.CalculationIssues.Count != 0;
            // A calculated name cannot be safely presented when its calculation may be stale.
            if (unresolved && entry.NameDependsOnCalculation)
            {
                throw new CharacterCapabilityEditConflictException("character.calculation-unavailable");
            }

            var issues = baselineUnverified && entry.DependsOnCalculation
                ? new[] { Issue("advancement.calculation-unavailable",
                    "This reminder depends on unverified advancement mechanics.", "entry", entry.Id) }
                : entry.CalculationIssues.Select(Reason).ToArray();
            return new Entry(entry.Id, entry.Name, unresolved ? ResultState.Unresolved : ResultState.Resolved,
                unresolved ? null : entry.Description, unresolved ? null : entry.Usage,
                entry.Sources, Array.AsReadOnly(issues));
        }).ToArray();
        var sensePin = rules.Content.PackId == "srd-5.2.1-f05" && rules.Content.PackVersion == "1.3.0";
        var senses = sensePin ? ProjectFeatSenses(rules, BuildRules.Facts(composition), view) : null;
        var partial = new DndPartialResults(state.Revision, status, Array.AsReadOnly(statistics), Array.AsReadOnly(entries))
        {
            IncludeFeatSenseFields = sensePin,
            FeatSenses = senses
        };
        if (rules.Content.PackVersion is "1.2.0" or "1.3.0")
        {
            var weapons = DndWeaponProjection.Project(rules, composition, view);
            partial = partial with
            {
                IncludeWeaponFields = true,
                WeaponAttacks = weapons.Attacks,
                HandIntents = weapons.Intents,
                WieldOffers = weapons.Offers
            };
        }
        return partial;
    }

    internal static IReadOnlyList<DndPartialResults.FeatSense> ProjectFeatSenses(BuildRules rules, BuildFacts facts, BuildView view)
    {
        return rules.FeatSenses(facts, view).Select(sense =>
                new DndPartialResults.FeatSense(sense.EffectId, SenseKind.Truesight,
                    sense.RangeFeet.HasValue ? ResultState.Resolved : ResultState.Unresolved,
                    sense.RangeFeet, [sense.Source], sense.Issues.Select(Reason).ToArray())).ToArray();
    }

    private static CharacterReasonResponse Reason(EligibilityReason reason)
    {
        return new(reason.Code, reason.Message, new(reason.Subject.Kind, reason.Subject.Id, reason.Subject.OriginId),
                reason.Dependencies.Select(dependency => new CharacterReasonSubjectResponse(
                    dependency.Kind, dependency.Id, dependency.OriginId)).ToArray());
    }

    private static CharacterReasonResponse Issue(string code, string message, string kind, string id,
        IReadOnlyList<CharacterReasonSubjectResponse>? dependencies = null)
    {
        return new(code, message, new(kind, id, null), dependencies ?? []);
    }
}
