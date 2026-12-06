using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Content.Rules;

namespace Starlights.RuleSets.Core.Tests.Content.Rules;

internal static class RuleTestContent
{
    internal static ContentElementDocument ReadElement(string rules)
    {
        var json = $$"""
            {
              "format": "starlights-content/1",
              "id": "demo",
              "version": "1.0.0",
              "name": "Rule parsing demo",
              "licence": "MIT",
              "attribution": "Original synthetic rule fixture.",
              "elements": [
                {
                  "id": "demo:feature:example",
                  "name": "Example",
                  "type": "feature",
                  "ruleset": "DEMO",
                  "rules": {{rules}}
                }
              ]
            }
            """;
        var reader = new ContentPackReader(new RulesetContentRegistry([new DemoRegistration()]));
        return reader.Read(json).Elements.Values.Single();
    }

    internal static T ReadRule<T>(string rule) where T : ContentRuleDefinition
    {
        var element = ReadElement($"[{rule}]");
        return new ContentRuleReaders().Read(element).Rules.OfType<T>().Single();
    }

    private sealed class DemoRegistration : IRulesetContentRegistration
    {
        public string RulesetId => "DEMO";
    }
}
