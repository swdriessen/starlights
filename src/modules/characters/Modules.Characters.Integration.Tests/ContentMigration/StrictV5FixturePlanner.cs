using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Starlights.Modules.Characters.Domain.Building.Migration;
using Starlights.RuleSets.DND5E5.Rules;

namespace Modules.Characters.Integration.Tests.ContentMigration;

/// <summary>
/// Test-only exact fixture planner for the real DND persistence boundary, not a source-classification implementation.
/// Accepts only the intentional fixture's complete source text and independently verified exact artifacts.
/// </summary>
internal sealed class StrictV5FixturePlanner(CharacterMigrationPair pair, string sourceJson, string targetJson)
    : ICharacterMigrationPlanner
{
    public CharacterMigrationPair Pair => pair;

    public Task<CharacterMigrationPlan> PlanAsync(CharacterMigrationPlanningContext context,
        ImmutableArray<byte> sourceArtifact, ImmutableArray<byte> targetArtifact, CancellationToken cancellationToken)
    {
        var json = JsonNode.Parse(targetJson)!;
        var approval = json["Facts"]!["Advancement"]!["MigrationBaseline"]!["Approval"]!;
        if (context.Source.Composition != sourceJson || context.Source.LegacyClassCount != 0
            || context.Source.RulesetId != Pair.RulesetId || context.Source.Content != Pair.Source
            || context.Source.CharacterId != PersistedFighterV5Fixture.SeedCharacterId
            || context.Source.OwnerId != approval["OwnerId"]!.GetValue<Guid>()
            || context.Source.Revision != 6
            || Convert.ToHexString(SHA256.HashData(sourceArtifact.AsSpan())) != PersistedFighterV5Fixture.SourceDigest
            || Convert.ToHexString(SHA256.HashData(targetArtifact.AsSpan())) != PersistedFighterV5Fixture.TargetDigest)
        {
            throw new InvalidOperationException("The test-only planner requires its exact owned source fixture.");
        }
        _ = new Ruleset().DeserializePersistedComposition(context.Source.Composition);
        approval["OperationId"] = context.OperationId;
        approval["SourceStateSha256"] = context.SourceStateSha256;
        var composition = new Ruleset().DeserializePersistedComposition(json.ToJsonString());
        return Task.FromResult(new CharacterMigrationPlan(composition, [],
            "strict-v5-fixture:" + context.SourceStateSha256, PersistedFighterV5Fixture.BaselineId.ToString("D"),
            JsonSerializer.Serialize(new { Version = 1, context.OperationId, context.SourceStateSha256 }))
        {
            Preview = new("applicable", "valid", "test-neutral", 1,
                JsonSerializer.SerializeToElement(new { Label = "strict v5 persistence fixture" }))
        });
    }
}
