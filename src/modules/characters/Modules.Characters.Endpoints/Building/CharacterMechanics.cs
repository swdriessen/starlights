using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.Modules.Characters.Endpoints.Building;

internal sealed class CharacterMechanics
{
    private readonly Dictionary<CharacterContentBinding, BuildRules> _rules = [];
    public CharacterMechanics(CharacterContentCatalog catalog,
        IEnumerable<IRulesetContentInterpreter<ContentPack>> interpreters)
    {
        var options = catalog.AvailableOptions
            .Where(option => option.RulesetId == "DND5E5" && option.Content.PackVersion == "0.2.0")
            .ToArray();
        var registered = interpreters.ToArray();
        if (options.Length == 0 && registered.Length == 0)
        {
            return;
        }

        if (registered.Length != 1 || registered[0].RulesetId != "DND5E5")
        {
            throw new InvalidOperationException("The DND5E5 typed content interpreter is missing or ambiguous.");
        }

        foreach (var option in options)
        {
            var pack = registered[0].Interpret(catalog.GetContentPackDocument(option.Content));
            _rules.Add(option.Content, new(pack, option.Content));
        }
    }
    public bool Supports(CharacterContentBinding content) => _rules.ContainsKey(content);
    public BuildRules Required(CharacterContentBinding content)
        => _rules.GetValueOrDefault(content) ?? throw new CharacterRequestException("This pinned Character does not support build actions.");
}
