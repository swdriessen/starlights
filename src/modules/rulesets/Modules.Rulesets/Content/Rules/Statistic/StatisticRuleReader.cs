using System.Globalization;
using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Rules.Statistic;

/// <summary>
/// Parses a shared Statistic declaration without imposing a game's expression or target vocabulary.
/// </summary>
public sealed class StatisticRuleReader : IContentRuleReader
{
    /// <inheritdoc />
    public string Kind => "statistic";

    /// <inheritdoc />
    public ContentRuleDefinition Read(JsonElement declaration)
    {
        RuleDeclaration.Fields(declaration, "id", "kind", "target", "options", "operation", "value", "requirement");
        RuleDeclaration.ValidateKind(declaration, Kind);
        var target = declaration.GetProperty("target");
        RuleDeclaration.Fields(target, "subject", "statistic");
        var number = declaration.GetProperty("value");
        var value = number.ValueKind == JsonValueKind.Number
            ? number.GetInt32().ToString(CultureInfo.InvariantCulture)
            : number.GetString() ?? throw RuleDeclaration.Invalid();
        return new StatisticRuleDefinition(RuleDeclaration.Text(declaration, "id"),
            RuleDeclaration.Text(target, "subject"), RuleDeclaration.Text(target, "statistic"),
            RuleDeclaration.Text(declaration, "operation"), value,
            RuleDeclaration.Requirement(declaration));
    }
}
