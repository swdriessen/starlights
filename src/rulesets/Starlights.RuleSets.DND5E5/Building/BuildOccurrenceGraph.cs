using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Computation;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Progression;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

// Shared declaration traversal over non-HP intent. A class host is supplied separately
// by the validated composition and authored entry boundary.
internal sealed class BuildOccurrenceGraph(
    ContentPack pack, BuildEvaluationIntent intent,
    IReadOnlySet<BuildOccurrenceGraph.RuleIdentity>? disabledRules,
    Func<ContentElement, bool> repeatableTraining,
    Func<ContentElement, bool> supportedFeat,
    AuthoredAdvancementFacts? authoredAdvancement = null)
{
    internal sealed record DecisionOrigin(OccurrenceKey Owner, string LocalId, int? GrantingClassLevel = null);
    // The path is an opaque graph-local occurrence discriminator, never
    // parsed as provenance: option and Grant edges can share OccurrenceKey.
    internal readonly record struct RuleIdentity(OccurrenceKey Owner, string OwnerPath, string RuleId);
    internal enum EdgeKind { Grant, Option }
    private readonly Dictionary<OccurrenceKey, EdgeKind?> _edgeProvenance = [];
    internal IReadOnlyDictionary<OccurrenceKey, EdgeKind?> EdgeProvenances => _edgeProvenance;
    internal List<(string Path, ContentElement Element, string? Decision)> Occurrences { get; } = [];
    internal Dictionary<string, OccurrenceKey> OccurrenceKeys { get; } = new(StringComparer.Ordinal);
    internal HashSet<OccurrenceKey> Keys { get; } = [];
    internal Dictionary<string, DecisionOrigin> DecisionOrigins { get; } = new(StringComparer.Ordinal);
    internal List<(string Id, ContentElement Element, SelectionContentRule Rule, string OriginId)> Decisions { get; } = [];
    internal HashSet<string> Excluded { get; } = new(StringComparer.Ordinal);
    internal List<(string ElementId, string RuleId, OccurrenceKey Origin)> RecursiveEdges { get; } = [];
    internal List<(string Path, string ElementId)> UnsupportedMechanics { get; } = [];
    internal List<(string Path, string ElementId)> UnsupportedFeats { get; } = [];

    internal void Clear()
    {
        Occurrences.Clear();
        OccurrenceKeys.Clear();
        Keys.Clear();
        DecisionOrigins.Clear();
        Decisions.Clear();
        RecursiveEdges.Clear();
        UnsupportedMechanics.Clear();
        UnsupportedFeats.Clear();
        _edgeProvenance.Clear();
    }

    internal EdgeKind EdgeProvenance(OccurrenceKey key)
    {
        return _edgeProvenance.TryGetValue(key, out var kind) && kind is not null
            ? kind.Value
            : throw new InvalidOperationException("The occurrence edge provenance is missing or ambiguous.");
    }

    internal AuthoredOwnerPath CaptureOwner(string decisionId, string expectedRootElementId)
    {
        if (!DecisionOrigins.TryGetValue(decisionId, out var decision))
        {
            throw new InvalidOperationException("The authored decision origin is missing.");
        }
        return CaptureOwner(decision, expectedRootElementId, Keys, _edgeProvenance);
    }

    // Capture only keys actually established by this graph; the entry edge is a
    // persisted advancement identity, not an authored Grant or Selection.
    internal NumericFeatDecisionFacts.Owner CaptureNumericOwner(OccurrenceKey occurrence, string expectedRootElementId)
    {
        return CaptureNumericOwner(occurrence, expectedRootElementId, Keys, _edgeProvenance);
    }

    internal static NumericFeatDecisionFacts.Owner CaptureNumericOwner(OccurrenceKey occurrence,
        string expectedRootElementId, IReadOnlySet<OccurrenceKey> keys,
        IReadOnlyDictionary<OccurrenceKey, EdgeKind?> edgeProvenance)
    {
        ArgumentNullException.ThrowIfNull(occurrence);
        var edges = new List<NumericFeatDecisionFacts.Edge>();
        var current = occurrence;
        while (current.Kind != OccurrenceKind.Root)
        {
            if (!keys.Contains(current) || current.Parent is null || edges.Count >= 30)
            {
                throw new InvalidOperationException("The numeric feat owner path is invalid or too deep.");
            }

            if (current.Kind == OccurrenceKind.Entry)
            {
                if (current.Second is not null || !Guid.TryParseExact(current.First, "D", out var entryId)
                    || entryId == Guid.Empty)
                {
                    throw new InvalidOperationException("The numeric feat entry identity is invalid.");
                }
                edges.Add(new("entry", null, null, entryId));
            }
            else
            {
                var kind = current.Kind switch
                {
                    OccurrenceKind.SelectionAnswer => "answer",
                    OccurrenceKind.Grant when edgeProvenance.TryGetValue(current, out var origin) && origin is not null
                        => origin == EdgeKind.Option ? "option" : "grant",
                    _ => throw new InvalidOperationException("The numeric feat owner edge is unsupported or ambiguous.")
                };
                if (current.Second is null)
                {
                    throw new InvalidOperationException("The numeric feat content edge is incomplete.");
                }
                edges.Add(new(kind, current.First, current.Second, null));
            }
            current = current.Parent;
        }
        if (current.Parent is not null || !keys.Contains(current) || current.First != expectedRootElementId)
        {
            throw new InvalidOperationException("The numeric feat owner has an invalid root.");
        }
        edges.Reverse();
        return new(current.First, Array.AsReadOnly(edges.ToArray()));
    }

    internal static AuthoredOwnerPath CaptureOwner(DecisionOrigin decision, string expectedRootElementId,
        IReadOnlySet<OccurrenceKey> keys, IReadOnlyDictionary<OccurrenceKey, EdgeKind?> edgeProvenance)
    {
        var edges = new List<AuthoredOwnerEdge>();
        var current = decision.Owner;
        while (current.Kind != OccurrenceKind.Root)
        {
            if (current.Kind is OccurrenceKind.Entry or OccurrenceKind.AdapterGrant)
            {
                throw new InvalidOperationException("The authored decision owner uses unsupported entry nesting.");
            }
            if (!keys.Contains(current) || current.Parent is null || current.Second is null || edges.Count >= 30)
            {
                throw new InvalidOperationException("The authored decision owner path is invalid or exceeds supported depth.");
            }
            var kind = current.Kind switch
            {
                OccurrenceKind.Grant => edgeProvenance.TryGetValue(current, out var origin) && origin is not null
                    ? origin == EdgeKind.Option ? "option" : "grant"
                    : throw new InvalidOperationException("The occurrence edge provenance is missing or ambiguous."),
                OccurrenceKind.SelectionAnswer => "answer",
                _ => throw new InvalidOperationException("The authored decision owner uses unsupported entry nesting.")
            };
            edges.Add(new(kind, current.First, current.Second));
            current = current.Parent;
        }
        if (current.Parent is not null || !keys.Contains(current) || current.First != expectedRootElementId)
        {
            throw new InvalidOperationException("The authored decision has an invalid root.");
        }
        edges.Reverse();
        return new AuthoredOwnerPath(current.First, edges, decision.LocalId);
    }

    internal void RegisterDecision(string id, OccurrenceKey owner, string localId, int? level = null)
    {
        if (!Keys.Contains(owner) || !DecisionOrigins.TryAdd(id, new(owner, localId, level)))
        {
            throw new InvalidOperationException("The decision origin is missing or ambiguous.");
        }
    }

    internal OccurrenceKey Register(OccurrenceKey key)
    {
        if (key.Parent is not null && !Keys.Contains(key.Parent))
        {
            throw new InvalidOperationException("The occurrence parent is unavailable.");
        }
        Keys.Add(key);
        return key;
    }

    internal void Apply(string id, string path, int depth, string? decision = null, OccurrenceKey? key = null,
        bool isCharacterOption = false)
    {
        if (Excluded.Contains(path))
        {
            return;
        }
        if (key?.Parent is { } parent && HasAncestorElement(parent, id))
        {
            RecursiveEdges.Add((id, key.First, parent));
            return;
        }
        if (depth > 30 || Occurrences.Count > 500)
        {
            throw new InvalidOperationException("The content graph exceeds supported limits.");
        }
        var element = pack.Elements[id];
        if (element.Property<FeatDefinitionProperty>() is not null && !supportedFeat(element))
        {
            UnsupportedFeats.Add((path, id));
            return;
        }
        key ??= OccurrenceKey.Root(id);
        Register(key);
        if (!OccurrenceKeys.TryAdd(path, key))
        {
            throw new InvalidOperationException("The occurrence path is ambiguous.");
        }
        if (isCharacterOption && (key.Kind != OccurrenceKind.Grant || key.Parent?.Kind != OccurrenceKind.Root))
        {
            throw new InvalidOperationException("The Character Option origin is invalid.");
        }
        if (key.Kind == OccurrenceKind.Grant)
        {
            var kind = isCharacterOption ? EdgeKind.Option : EdgeKind.Grant;
            if (!_edgeProvenance.TryAdd(key, kind) && _edgeProvenance[key] != kind)
            {
                _edgeProvenance[key] = null;
            }
        }
        Occurrences.Add((path, element, decision));
        if (element.Property<HitPointGainComponent>() is not null)
        {
            // Until the registered mechanic has been bound and compiled, never
            // silently treat an applied declaration as an ordinary feature.
            UnsupportedMechanics.Add((path, id));
        }
        var authoredEntry = element.Type == "class" && decision is not null
            ? authoredAdvancement?.Entries.SingleOrDefault(entry =>
                entry.Active && entry.SelectionId == decision && entry.ClassElementId == element.Id)
            : null;
        var ruleOwner = authoredEntry is null ? key
            : Register(OccurrenceKey.Entry(key, authoredEntry.EntryId.ToString("D")));
        foreach (var rule in element.Rules)
        {
            var origin = $"{path}/{rule.Id}";
            if (rule.Kind == "grant" && disabledRules?.Contains(new(key, path, rule.Id)) != true && InputRequirement(rule.Requirement))
            {
                Apply(rule.Target!, origin, depth + 1, key: OccurrenceKey.Grant(ruleOwner, rule.Id, rule.Target!));
            }
            if (rule is SelectionContentRule selection)
            {
                if (selection.CountByProgression is { } count)
                {
                    var bindings = Occurrences.Where(item => item.Element.GetComponent<ProgressionComponent>() is not null)
                        .Select(item =>
                        {
                            var occurrence = OccurrenceKeys[item.Path];
                            var entry = authoredAdvancement?.Entries.SingleOrDefault(value => value.Active
                                && value.SelectionId == item.Decision && value.ClassElementId == item.Element.Id);
                            var level = entry is not null && occurrence.Kind == OccurrenceKind.SelectionAnswer
                                && occurrence.Second == entry.ClassElementId
                                && Keys.Contains(OccurrenceKey.Entry(occurrence, entry.EntryId.ToString("D")))
                                    ? entry.Level : (int?)null;
                            return new ProgressionBinding(occurrence,
                                item.Element.GetComponent<ProgressionComponent>()!.Declaration, level);
                        }).ToArray();
                    selection = selection with { CountResolution = CharacterProgressionSelectionCountEvaluator.Resolve(count, ruleOwner, Keys, bindings) };
                }
                RegisterDecision(origin, ruleOwner, rule.Id);
                Decisions.Add((origin, element, selection, path));
                if (intent.Choices.TryGetValue(origin, out var answers))
                {
                    foreach (var answer in (selection.EffectiveCount is { } capacity && answers.Count <= capacity ? answers : [])
                        .Where(answer => pack.Elements.TryGetValue(answer, out var candidate) && ContentPack.Matches(rule, candidate)))
                    {
                        if (pack.Elements[answer].Type == "class"
                            && authoredAdvancement is { Version: 2 } authored
                            && authored.Entries.Any(entry => entry.SelectionId == origin))
                        {
                            var root = ruleOwner;
                            while (root.Parent is not null)
                            {
                                root = root.Parent;
                            }
                            var owner = CaptureOwner(origin, root.First);
                            if (!authored.AllowsClassOwner(origin, owner))
                            {
                                continue;
                            }
                            var retained = authored.Entries.SingleOrDefault(entry =>
                                entry.SelectionId == origin && entry.ClassElementId == answer);
                            if (retained is { Active: false })
                            {
                                continue;
                            }
                        }
                        Apply(answer, $"{origin}/{answer}", depth + 1, origin, OccurrenceKey.Answer(ruleOwner, rule.Id, answer));
                    }
                }
            }
        }
        if (element.Property<FeatDefinitionProperty>() is { Prerequisite.Kind: "none", AbilityIncrease: null } feat
            && feat.Effects.All(effect => effect is FeatDefinitionProperty.ProficiencyChoice))
        {
            foreach (var effect in feat.Effects.OfType<FeatDefinitionProperty.ProficiencyChoice>())
            {
                var origin = ProficiencyChoiceIdentity(path, effect.Id);
                var ids = pack.Elements.Values.Where(candidate =>
                        effect.Types.Contains("skill", StringComparer.Ordinal) && candidate.Type == "skill"
                        || effect.Types.Contains("tool", StringComparer.Ordinal) && candidate.Property<ToolProficiencyProperty>() is not null)
                    .Select(candidate => candidate.Id).ToArray();
                var rule = new SelectionContentRule(effect.Id, null, Array.AsReadOnly(ids),
                    effect.Count)
                {
                    IsProficiencyChoice = true,
                    Expression = Starlights.RuleSets.Core.Content.Rules.Selection.SelectionExpression.FromGeneratedIds(ids)
                };
                RegisterDecision(origin, key, effect.Id);
                Decisions.Add((origin, element, rule, path));
                if (intent.Choices.TryGetValue(origin, out var answers))
                {
                    foreach (var answer in (answers.Count <= rule.Count ? answers : [])
                        .Where(answer => pack.Elements.TryGetValue(answer, out var candidate) && ContentPack.Matches(rule, candidate)))
                    {
                        Apply(answer, $"{origin}/{answer}", depth + 1, origin,
                            OccurrenceKey.Answer(key, effect.Id, answer));
                    }
                }
            }
        }
    }

    private static bool HasAncestorElement(OccurrenceKey occurrence, string id)
    {
        for (var current = occurrence; current is not null; current = current.Parent)
        {
            if (current.Kind == OccurrenceKind.Root && current.First == id
                || current.Kind is OccurrenceKind.Grant or OccurrenceKind.SelectionAnswer && current.Second == id)
            {
                return true;
            }
        }
        return false;
    }

    internal void ExcludeDuplicateOccurrences()
    {
        foreach (var occurrence in Occurrences.Where(item => item.Decision is not null))
        {
            if (occurrence.Element.Property<ToolProficiencyProperty>() is null && !repeatableTraining(occurrence.Element)
                && Occurrences.Any(other => other.Element.Id == occurrence.Element.Id && other.Path != occurrence.Path))
            {
                Excluded.Add(occurrence.Path);
            }
        }
    }

    private bool InputRequirement(RequirementDeclaration? requirement)
    {
        return requirement is not AbilityInputRequirement ability
            || intent.Inputs.TryGetValue(ability.AbilityPrefix, out var input) && input >= ability.AtLeast;
    }

    internal static string ProficiencyChoiceIdentity(string path, string effect)
    {
        static string Encode(string value)
        {
            return Convert.ToBase64String(new System.Text.UTF8Encoding(false, true).GetBytes(value))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
        return $"dnd5e5-p1.{Encode(path)}.{Encode(effect)}";
    }
}
