using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building.Migration;
using Starlights.RuleSets.TEST;

namespace Modules.Characters.Integration.Tests.ContentMigration;

// Test-only trusted planner, never registered by production composition.
internal sealed class NeutralMigrationPlanner(CharacterMigrationPair pair) : ICharacterMigrationPlanner
{
    public CharacterMigrationPair Pair => pair;
    internal int Calls { get; private set; }
    internal bool Blocking { get; set; }
    internal bool Fail { get; set; }
    internal bool OmitPreview { get; set; }
    internal string PreviewLabel { get; set; } = "neutral preview";
    internal string PreviewKind { get; set; } = "test-neutral";
    internal int PreviewVersion { get; set; } = 1;
    internal string? PreviewJson { get; set; }
    internal string Classification { get; set; } = "applicable";
    internal string Validation { get; set; } = "valid";
    internal Func<CancellationToken, Task>? OnPlan { get; set; }

    public async Task<CharacterMigrationPlan> PlanAsync(CharacterMigrationPlanningContext context,
        ImmutableArray<byte> sourceArtifact, ImmutableArray<byte> targetArtifact, CancellationToken cancellationToken)
    {
        Calls++;
        if (OnPlan is not null)
        {
            await OnPlan(cancellationToken);
        }
        if (Fail)
        {
            throw new InvalidOperationException("Injected planner failure.");
        }
        if (context.Source.LegacyClassCount != 0 || context.Source.Content != Pair.Source
            || context.Source.RulesetId != Pair.RulesetId
            || Encoding.UTF8.GetString(sourceArtifact.AsSpan()) != "neutral-source"
            || Encoding.UTF8.GetString(targetArtifact.AsSpan()) != "neutral-target")
        {
            throw new InvalidOperationException("Test planner requires its exact verified source/target.");
        }
        var composition = new TestRuleset().DeserializePersistedComposition(context.Source.Composition);
        return new(composition, Blocking ? [new("test-blocker", "Composition", true)] : [],
            "neutral-crosswalk-v1:" + context.SourceStateSha256,
            "neutral-entry:" + context.Source.CharacterId.ToString("D"),
            JsonSerializer.Serialize(new { Version = 1, context.OperationId, context.SourceStateSha256 }))
        {
            Preview = OmitPreview ? null : new(Classification, Validation, PreviewKind, PreviewVersion,
                PreviewJson is null
                    ? JsonSerializer.SerializeToElement(new { Label = PreviewLabel })
                    : JsonSerializer.Deserialize<JsonElement>(PreviewJson))
        };
    }
}
