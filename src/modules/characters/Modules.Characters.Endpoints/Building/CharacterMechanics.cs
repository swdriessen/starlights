using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.Modules.Characters.Endpoints.Building;

internal sealed class CharacterMechanics
{
    private const string ReferencePackId = "srd-5.2.1";
    private const string ReferencePackVersion = "0.2.0";
    private const string ReferencePackSha256 = "D31736058749597DBFB94BD9D7EFFDC56D19E8E56BC002E1E7450A0AA934518C";

    private readonly Dictionary<CharacterContentBinding, BuildRules> _rules = [];
    private readonly CharacterContentCatalog _catalog;

    public CharacterMechanics(CharacterContentCatalog catalog,
        IEnumerable<IRulesetContentInterpreter<ContentPack>> interpreters)
    {
        _catalog = catalog;
        var options = catalog.AvailableOptions
            .Where(option => option.RulesetId == "DND5E5")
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
            var document = catalog.GetContentPackDocument(option.Content);
            var hasSupportedSourceMetadata = document.Sources.Count > 0
                || document.Id == ReferencePackId && document.Version == ReferencePackVersion
                    && document.RawPackSha256 == ReferencePackSha256;
            if (!hasSupportedSourceMetadata)
            {
                // Source-less legacy packs remain readable/initializable, but do not support F04 build actions.
                continue;
            }

            var pack = registered[0].Interpret(document);
            _rules.Add(option.Content, new(pack, option.Content));
        }
    }

    public bool Supports(CharacterContentBinding content) => _rules.ContainsKey(content);

    public BuildRules Required(string rulesetId, CharacterContentBinding content)
    {
        if (!_catalog.AvailableOptions.Any(option => option.RulesetId == rulesetId && option.Content == content))
        {
            throw new CharacterContentUnavailableException();
        }

        return _rules.GetValueOrDefault(content) ?? throw new CharacterBuildUnsupportedException();
    }

    public BuildRules Required(CharacterContentBinding content)
        => Required("DND5E5", content);

    public BuildRules ValidatePinnedState(string rulesetId, CharacterContentBinding content,
        ICharacterComposition composition)
    {
        // Resolve the exact pin before classifying persisted Facts; missing content keeps its approved precedence.
        var rules = Required(rulesetId, content);
        rules.Validate(composition);
        return rules;
    }

    public BuildView View(BuildRules rules, ICharacterComposition composition)
        => rules.View(composition);

    public bool SheetReady(BuildView view, BuildFacts facts)
        => view.SheetReady && !HasUnresolvedAdvancement(view, facts);

    public bool CanExposeSheet(BuildView view, BuildFacts facts)
        => facts.Advancement is null || SheetReady(view, facts);

    public bool CanCacheSheet(BuildView view, BuildFacts facts)
        => CanExposeSheet(view, facts);

    public IReadOnlyList<CharacterReasonResponse> AdditionalReadinessIssues(BuildView view, BuildFacts facts)
        => HasUnresolvedAdvancement(view, facts)
            ? [new("constitution-unresolved", "Constitution is needed to calculate starting Hit Points.",
                new("statistic", "hit-points", null), [new("ability", "constitution", null)])]
            : [];

    private static bool HasUnresolvedAdvancement(BuildView view, BuildFacts facts)
    {
        var advancement = facts.Advancement;
        if (advancement is null || !advancement.Entries.Any(entry => entry.Active))
        {
            return false;
        }

        var constitution = view.Abilities.SingleOrDefault(ability => ability.Id == "constitution");
        return constitution is not { IsFallback: false, Issue: null, Modifier: not null, CalculationIssues.Count: 0 }
            || advancement.HitPointGains.Any(gain =>
                gain.State == FighterAdvancementFacts.HitPointGainState.Pending
                && advancement.Entries.Any(entry => entry.Active && entry.EntryId == gain.EntryId
                    && gain.ClassLevel <= entry.ClassLevel));
    }
}
