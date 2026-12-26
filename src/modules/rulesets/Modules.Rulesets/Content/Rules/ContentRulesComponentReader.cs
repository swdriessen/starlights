using System.Text.Json;
using Starlights.RuleSets.Core.Content.Components;

namespace Starlights.RuleSets.Core.Content.Rules;

/// <summary>
/// Reads the shared structural Rule component while retaining unsupported kinds for strict interpretation.
/// </summary>
public sealed class ContentRulesComponentReader : IContentElementComponentReader
{
    /// <inheritdoc />
    public string FieldName => "rules";

    /// <inheritdoc />
    public IContentElementComponent Read(JsonElement value)
    {
        return new ContentRuleReaders().ReadCommon(value);
    }
}
