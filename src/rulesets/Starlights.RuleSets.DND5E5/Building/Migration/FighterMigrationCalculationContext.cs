using System.Text.Json;
using System.Text.Json.Serialization;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building.Migration;

[JsonConverter(typeof(FighterMigrationCalculationContext.Converter))]
internal sealed class FighterMigrationCalculationContext
{
    private FighterMigrationCalculationContext(FighterMigrationArtifacts artifacts, PreparedFighterMigrationIntent intent,
        ValidatedFighterRootContext root, ConstitutionEvaluation evaluation)
    {
        Artifacts = artifacts;
        Intent = intent;
        Root = root;
        Evaluation = evaluation;
    }

    internal FighterMigrationArtifacts Artifacts { get; }
    internal PreparedFighterMigrationIntent Intent { get; }
    internal ValidatedFighterRootContext Root { get; }
    internal ConstitutionEvaluation Evaluation { get; }

    internal static FighterMigrationCalculationContext Create(FighterMigrationArtifacts artifacts,
        PreparedFighterMigrationIntent intent)
    {
        var root = ValidatedFighterRootContext.Create(artifacts, intent);
        var rules = new BuildRules(artifacts.Target, FighterMigrationArtifacts.TargetBinding);
        var view = rules.EvaluateInitialMigration(intent, root);
        // The separately reference-validated initial class intent is root mastery only.
        // It contains no class feats or numeric child intent that could conceal an
        // unresolved Constitution-capable class dependency.
        if (intent.ClassChoices.SelectMany(choice => choice.Answers).Any(answer =>
                artifacts.Target.Elements[answer].Property<FeatDefinitionProperty>() is not null))
        {
            throw new InvalidOperationException("The initial class intent contains an unsupported numeric dependency.");
        }
        return new(artifacts, intent, root,
            ConstitutionEvaluation.FromView(root, BuildEvaluationIntent.FromPrepared(intent), view, []));
    }

    internal sealed class Converter : JsonConverter<FighterMigrationCalculationContext>
    {
        /// <summary>Creates the rejecting calculation-context converter.</summary>
        public Converter()
        {
        }

        /// <inheritdoc />
        public override FighterMigrationCalculationContext? Read(ref Utf8JsonReader reader, Type typeToConvert,
            JsonSerializerOptions options)
        {
            throw new JsonException("A calculation context is not composition authority.");
        }

        /// <inheritdoc />
        public override void Write(Utf8JsonWriter writer, FighterMigrationCalculationContext value, JsonSerializerOptions options)
        {
            throw new JsonException("A calculation context cannot be persisted.");
        }
    }
}
