using System.Text.Json;
using Starlights.RuleSets.Core.Content.Rules.Grant;
using Starlights.RuleSets.Core.Content.Rules.Selection;
using Starlights.RuleSets.Core.Content.Rules.Statistic;

namespace Starlights.RuleSets.Core.Content.Rules;

/// <summary>
/// Dispatches strict Rule reading through built-in slices and registered extensions.
/// </summary>
public sealed class ContentRuleReaders
{
    private readonly IReadOnlyDictionary<string, IContentRuleReader> _readers;

    /// <summary>
    /// Creates readers for the shared Grant, Selection and Statistic contracts.
    /// </summary>
    public ContentRuleReaders() : this([])
    {
    }

    /// <summary>
    /// Creates the shared readers plus explicitly registered extensions.
    /// </summary>
    /// <param name="extensions">The additive Rule readers.</param>
    public ContentRuleReaders(IEnumerable<IContentRuleReader> extensions)
    {
        var readers = new Dictionary<string, IContentRuleReader>(StringComparer.Ordinal);
        IContentRuleReader[] builtIn = [new GrantRuleReader(), new SelectionRuleReader(), new StatisticRuleReader()];
        foreach (var reader in builtIn.Concat(extensions))
        {
            if (reader is null || string.IsNullOrWhiteSpace(reader.Kind) || !readers.TryAdd(reader.Kind, reader))
            {
                throw new ContentRuleReadException("Rule readers must claim distinct, nonblank kinds.");
            }
        }

        _readers = readers;
    }

    /// <summary>
    /// Reads an Element's required Rules when its interpreter requests strict validation.
    /// </summary>
    /// <param name="element">The common document retaining the unevaluated declarations.</param>
    /// <returns>The parsed Rules component.</returns>
    public ContentRulesComponent Read(ContentElementDocument element)
    {
        if (!element.RawElement.TryGetProperty("rules", out var rules))
        {
            throw RuleDeclaration.Invalid();
        }

        return Read(rules);
    }

    /// <summary>
    /// Reads a Rule array and validates exact local identity uniqueness.
    /// </summary>
    /// <param name="declarations">The ordered Rule array.</param>
    /// <returns>The parsed Rules component.</returns>
    public ContentRulesComponent Read(JsonElement declarations)
    {
        return Read(declarations, false);
    }

    internal ContentRulesComponent ReadCommon(JsonElement declarations)
    {
        return Read(declarations, true);
    }

    private ContentRulesComponent Read(JsonElement declarations, bool retainUnsupported)
    {
        if (declarations.ValueKind != JsonValueKind.Array)
        {
            throw RuleDeclaration.Invalid();
        }

        var rules = new List<ContentRuleDefinition>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var declaration in declarations.EnumerateArray())
        {
            if (declaration.ValueKind != JsonValueKind.Object)
            {
                throw RuleDeclaration.Invalid();
            }

            var kind = RuleDeclaration.Text(declaration, "kind");
            if (!_readers.TryGetValue(kind, out var reader))
            {
                if (!retainUnsupported)
                {
                    throw new ContentRuleReadException($"The Rule kind '{kind}' is not registered.");
                }

                var unsupported = new UnevaluatedContentRuleDefinition(
                    RuleDeclaration.Text(declaration, "id"), kind, declaration.Clone());
                if (!ids.Add(unsupported.Id))
                {
                    throw new ContentRuleReadException("The Element contains duplicate local Rule identities.");
                }

                rules.Add(unsupported);
                continue;
            }

            var rule = reader.Read(declaration);
            if (!ids.Add(rule.Id))
            {
                throw new ContentRuleReadException("The Element contains duplicate local Rule identities.");
            }

            rules.Add(rule);
        }

        return new(Array.AsReadOnly(rules.ToArray()));
    }
}
