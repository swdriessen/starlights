using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.RuleSets.DND5E5.Endpoints.Building;

internal sealed class DndBuildPolicyResolver : ICharacterBuildPolicyResolver
{
    private const string _referencePackId = "srd-5.2.1";
    private const string _referencePackVersion = "0.2.0";
    private const string _referencePackSha256 = "D31736058749597DBFB94BD9D7EFFDC56D19E8E56BC002E1E7450A0AA934518C";

    private readonly Dictionary<CharacterContentBinding, BuildRules> _rules = [];
    private readonly CharacterContentCatalog _catalog;

    public DndBuildPolicyResolver(CharacterContentCatalog catalog,
        IEnumerable<IRulesetContentInterpreter<ContentPack>> interpreters,
        CharacterRulesets rulesets, DndMechanicRegistry mechanics)
    {
        _catalog = catalog;
        var options = catalog.AvailableOptions.Where(option => option.RulesetId == "DND5E5").ToArray();
        var registered = interpreters.ToArray();
        if (options.Length == 0 && registered.Length == 0)
        {
            return;
        }

        if (registered.Length != 1 || registered[0].RulesetId != "DND5E5")
        {
            throw new InvalidOperationException("The DND5E5 typed content interpreter is missing or ambiguous.");
        }

        if (rulesets.GetRequired("DND5E5") is not Ruleset ruleset)
        {
            throw new InvalidOperationException("The configured DND5E5 Ruleset policy is unavailable.");
        }

        foreach (var option in options)
        {
            var document = catalog.GetContentPackDocument(option.Content);
            var hasSupportedSourceMetadata = document.Sources.Count > 0
                || document.Id == _referencePackId && document.Version == _referencePackVersion
                    && document.RawPackSha256 == _referencePackSha256;
            if (!hasSupportedSourceMetadata)
            {
                continue;
            }

            var pack = registered[0].Interpret(document);
            _rules.Add(option.Content, new(pack, option.Content, ruleset, mechanics));
        }
    }

    public bool Supports(CharacterContentBinding content)
    {
        return _rules.ContainsKey(content);
    }

    public ICharacterBuildRules Required(string rulesetId, CharacterContentBinding content)
    {
        if (!_catalog.AvailableOptions.Any(option => option.RulesetId == rulesetId && option.Content == content))
        {
            throw new CharacterContentUnavailableException();
        }

        return _rules.GetValueOrDefault(content)
            ?? throw new UnsupportedCharacterBuildException("The pinned binding has no supported build policy.");
    }

    public ICharacterBuildRules ValidatePinnedState(string rulesetId, CharacterContentBinding content,
        ICharacterComposition composition)
    {
        var rules = Required(rulesetId, content);
        rules.Validate(composition);
        return rules;
    }
}
