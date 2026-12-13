using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Rules.Selection;

/// <summary>
/// An immutable, bounded predicate over Element identity, type and authored tags.
/// </summary>
public sealed class SelectionExpression
{
    private const int _maxDepth = 32;
    private readonly string _operator;
    private readonly string? _text;
    private readonly IReadOnlyList<string> _ids;
    private readonly IReadOnlyList<SelectionExpression> _children;

    private SelectionExpression(string operation, string? text = null, string[]? ids = null,
        SelectionExpression[]? children = null)
    {
        _operator = operation;
        _text = text;
        _ids = Array.AsReadOnly(ids ?? []);
        _children = Array.AsReadOnly(children ?? []);
    }

    /// <summary>
    /// Reads one strictly shaped expression. The maximum depth is 32 nodes.
    /// </summary>
    public static SelectionExpression Read(JsonElement value)
    {
        return Read(value, 1);
    }

    /// <summary>
    /// Adapts a valid legacy type or nonempty identity selector.
    /// </summary>
    public static SelectionExpression FromLegacy(string? type, IReadOnlyList<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (type is null && ids.Count == 0
            || type is not null && (string.IsNullOrWhiteSpace(type) || ids.Count != 0)
            || ids.Any(string.IsNullOrWhiteSpace))
        {
            throw RuleDeclaration.Invalid();
        }

        return type is not null ? new("type", type) : new("ids", ids: ids.ToArray());
    }

    /// <summary>
    /// Adapts an internally calculated identity set, which may contain no candidates.
    /// </summary>
    public static SelectionExpression FromGeneratedIds(IReadOnlyList<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Any(string.IsNullOrWhiteSpace))
        {
            throw RuleDeclaration.Invalid();
        }

        return new("ids", ids: ids.ToArray());
    }

    /// <summary>
    /// Enumerates every explicit identity, including in negated and short-circuited branches.
    /// </summary>
    public IEnumerable<string> ExplicitIds => _ids.Concat(_children.SelectMany(child => child.ExplicitIds));

    /// <summary>
    /// Matches a definition using ordinal, case-sensitive equality.
    /// </summary>
    public bool Matches(string id, string type, IReadOnlyList<string> tags)
    {
        return _operator switch
        {
            "type" => string.Equals(_text, type, StringComparison.Ordinal),
            "tag" => tags.Contains(_text!, StringComparer.Ordinal),
            "ids" => _ids.Contains(id, StringComparer.Ordinal),
            "all" => _children.All(child => child.Matches(id, type, tags)),
            "any" => _children.Any(child => child.Matches(id, type, tags)),
            "not" => !_children[0].Matches(id, type, tags),
            _ => throw RuleDeclaration.Invalid()
        };
    }

    private static SelectionExpression Read(JsonElement value, int depth)
    {
        if (depth > _maxDepth || value.ValueKind != JsonValueKind.Object)
        {
            throw RuleDeclaration.Invalid();
        }

        var properties = value.EnumerateObject().ToArray();
        if (properties.Length != 1)
        {
            throw RuleDeclaration.Invalid();
        }

        var property = properties[0];
        switch (property.Name)
        {
            case "type":
            case "tag":
                if (property.Value.ValueKind != JsonValueKind.String
                    || string.IsNullOrWhiteSpace(property.Value.GetString()))
                {
                    throw RuleDeclaration.Invalid();
                }

                return new(property.Name, property.Value.GetString());
            case "ids":
                if (property.Value.ValueKind != JsonValueKind.Array)
                {
                    throw RuleDeclaration.Invalid();
                }

                var ids = property.Value.EnumerateArray().ToArray();
                if (ids.Length == 0 || ids.Any(id => id.ValueKind != JsonValueKind.String
                    || string.IsNullOrWhiteSpace(id.GetString())))
                {
                    throw RuleDeclaration.Invalid();
                }

                return new("ids", ids: ids.Select(id => id.GetString()!).ToArray());
            case "all":
            case "any":
                if (property.Value.ValueKind != JsonValueKind.Array)
                {
                    throw RuleDeclaration.Invalid();
                }

                var children = property.Value.EnumerateArray().Select(child => Read(child, depth + 1)).ToArray();
                if (children.Length == 0)
                {
                    throw RuleDeclaration.Invalid();
                }

                return new(property.Name, children: children);
            case "not":
                return new("not", children: [Read(property.Value, depth + 1)]);
            default:
                throw RuleDeclaration.Invalid();
        }
    }
}
