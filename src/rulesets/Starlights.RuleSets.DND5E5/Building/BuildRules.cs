using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Computation;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Content.Rules.Selection;
using Starlights.RuleSets.Core.Progression;
using Starlights.RuleSets.Core.Computation;
using Starlights.RuleSets.DND5E5.Abilities;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;
using AnswerIdentity = Starlights.RuleSets.DND5E5.Building.ChoiceQualificationEngine.AnswerIdentity;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Direct reference-build policies and a rebuildable evaluation over player facts and typed JSON content.
/// </summary>
/// <param name="pack">The typed DND5E5 interpretation.</param>
/// <param name="content">The exact Character-owned content binding.</param>
public sealed partial class BuildRules(ContentPack pack, CharacterContentBinding content) : ICharacterAbilityGenerationRules
{
    private readonly ContentPack _pack = ValidatePack(pack, content);
    private readonly Ruleset _ruleset = new();
    private readonly DndMechanicRegistry _mechanics = DndMechanicRegistry.CreateDefault();

    /// <summary>
    /// Creates build rules using the host's exact-binding policy.
    /// </summary>
    public BuildRules(ContentPack pack, CharacterContentBinding content, Ruleset ruleset) : this(pack, content)
    {
        _ruleset = ruleset ?? throw new ArgumentNullException(nameof(ruleset));
    }

    /// <summary>Creates build rules with the host's exact policy and registered mechanics.</summary>
    public BuildRules(ContentPack pack, CharacterContentBinding content, Ruleset ruleset,
        DndMechanicRegistry mechanics) : this(pack, content, ruleset)
    {
        _mechanics = mechanics ?? throw new ArgumentNullException(nameof(mechanics));
    }

    private sealed record QualificationRun(
        IReadOnlyDictionary<string, IReadOnlyList<string>> Choices,
        IReadOnlySet<AnswerIdentity> Cycles);

    private sealed record FeatQualificationContext(
        int? CharacterLevel,
        IReadOnlyDictionary<string, int?> Abilities,
        IReadOnlyDictionary<string, bool?> Features,
        IReadOnlyList<FeatQualification.AcquiredFeat> OtherFeats,
        IReadOnlyDictionary<string, BuildOccurrenceGraph.DecisionOrigin> Decisions,
        IReadOnlySet<OccurrenceKey> Occurrences);

    /// <summary>
    /// Reads the pinned, validated definition for a retained possession.
    /// </summary>
    public ContentElement Element(string id)
    {
        return _pack.Elements[id];
    }

    /// <inheritdoc />
    public string Id => "DND5E5";

    /// <inheritdoc />
    public string RulesetId => Id;

    /// <inheritdoc />
    public CharacterContentBinding Content => content;

    /// <inheritdoc />
    public bool RequiresCompositionReconciliation =>
        _ruleset.RequiredValidatorFor(content) is { ContractVersion: 2 };

    /// <inheritdoc />
    public Type CompositionType => typeof(CharacterComposition);

    /// <inheritdoc />
    public ICharacterComposition Initialize(CharacterContentBinding content)
    {
        var defaults = new BuildFacts(BuildFacts.Empty.Choices, BuildFacts.Empty.Inputs, BuildFacts.Empty.Receipts,
            null, null, sourceIds: _pack.Sources.Keys.Order(StringComparer.Ordinal).ToArray(),
            weaponAllocations: _ruleset.SupportsWeaponAllocations(content)
                ? new WeaponAllocationFacts(1, []) : null)
        {
            AuthoredAdvancement = _ruleset.RequiredValidatorFor(content) is { ContractVersion: 2 }
                ? _ruleset.RequiresNumericFeatDecisions(content)
                    ? new AuthoredAdvancementFacts(2, [], [])
                    : AuthoredAdvancementFacts.Empty
                : null,
            FeatAbilityDecisions = _ruleset.RequiresNumericFeatDecisions(content) ? new([]) : null
        };
        return InitializeAbilityAssignments(Compose(defaults));
    }

    /// <inheritdoc />
    public void Validate(ICharacterComposition composition)
    {
        if (composition is not CharacterComposition { Build.Stage: "awaiting-choices", Facts: { } })
        {
            throw new InvalidSavedBuildCompositionException("The saved D&D build composition is invalid.");
        }

        var facts = Facts(composition);
        _ruleset.Validate(Content, composition);
        var sourceIds = ResolveSourceIds(facts);
        var ownedItems = facts.Receipts.SelectMany(receipt => receipt.Items).ToArray();
        if (facts.Receipts.Select(receipt => receipt.SelectionId).Distinct(StringComparer.Ordinal).Count() != facts.Receipts.Count
            || ownedItems.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != ownedItems.Length
            || ownedItems.Any(item => !_pack.Elements.ContainsKey(item.ElementId))
            || sourceIds.Distinct(StringComparer.Ordinal).Count() != sourceIds.Length
            || sourceIds.Any(sourceId => !_pack.Sources.ContainsKey(sourceId))
            || facts.OptionOverrides.Keys.Any(offerId => !RootOffers().Any(offer => offer.Offer.Id == offerId)))
        {
            throw new InvalidSavedBuildCompositionException("The saved D&D build composition is invalid.");
        }
    }

    /// <inheritdoc />
    public ICharacterComposition RecordChoice(ICharacterComposition composition, string selectionId, IReadOnlyList<string> answers)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Build.DND5E5.RecordChoice");
        var facts = Facts(composition);
        var current = View(composition);
        var selection = current.Selections.SingleOrDefault(candidate => candidate.Id == selectionId);
        if (selection is null)
        {
            throw new ArgumentException("The Selection is unavailable.");
        }
        if (facts.AuthoredAdvancement is { Version: 2 } authored
            && authored.Entries.Any(entry => entry.SelectionId == selectionId)
            && !authored.AllowsClassOwner(selectionId, current.CaptureOwner(selectionId, Content.CharacterElementId)))
        {
            throw new ArgumentException("This retained class choice has a different decision owner.");
        }
        // A replacement discards old answers not included in the requested answer set.
        var without = facts.Choices.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        without.Remove(selectionId);
        if ((selection.Count is null && answers.Count > 0) || answers.Count > selection.Count || answers.Distinct(StringComparer.Ordinal).Count() != answers.Count
            || answers.Any(answer => !_pack.Elements.TryGetValue(answer, out var option)
                || !ContentPack.Matches(selection.SelectionRule!, option)))
        {
            throw new ArgumentException("The Selection answers are invalid.");
        }

        var priorAnswers = facts.Choices.GetValueOrDefault(selectionId) ?? [];
        var retainedPrior = priorAnswers.Where(answer => answers.Contains(answer, StringComparer.Ordinal)).ToArray();
        foreach (var answer in answers)
        {
            var candidateChoices = without.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            var contextAnswers = retainedPrior.Where(existing => existing != answer).ToArray();
            if (contextAnswers.Length > 0)
            {
                candidateChoices[selectionId] = Array.AsReadOnly(contextAnswers);
            }

            var candidateFacts = WithFacts(facts, choices: candidateChoices);
            var resolved = ResolveQualifiedChoices(candidateFacts);
            candidateFacts = WithFacts(candidateFacts, choices: resolved.Choices);
            var candidateComposition = Compose(candidateFacts);
            var decisionPreviewFacts = WithoutDecisionAnswers(candidateFacts, selectionId);
            var decisionPreview = EvaluateSnapshot(Compose(decisionPreviewFacts), decisionPreviewFacts);
            var ruleEligibility = EvaluateRequirement(selection.RuleRequirement, decisionPreview, decisionPreviewFacts,
                new("selection", selectionId, selection.OriginId));
            var answerPreview = EvaluateSnapshot(candidateComposition, candidateFacts);
            var candidate = _pack.Elements[answer];
            var eligibility = EvaluateCandidate(candidate, selection, answerPreview, candidateFacts,
                ruleEligibility, includeAlreadyApplied: true);
            if (eligibility.State != EligibilityState.Eligible)
            {
                throw new ArgumentException("The Selection answers are invalid.");
            }
            if (!priorAnswers.Contains(answer, StringComparer.Ordinal)
                && candidate.Property<FeatDefinitionProperty>() is not null && !HasImplementedFeat(candidate))
            {
                throw new CharacterDependencyUnavailableException();
            }
        }

        without[selectionId] = answers;
        return Compose(new(without, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, ResolveSourceIds(facts), facts.WeaponAllocations)
            { AuthoredAdvancement = facts.AuthoredAdvancement, FeatAbilityDecisions = facts.FeatAbilityDecisions });
    }

    /// <inheritdoc />
    public ICharacterComposition SetSourceRestrictions(ICharacterComposition composition, IReadOnlyList<string> sourceIds)
    {
        ArgumentNullException.ThrowIfNull(sourceIds);
        if (sourceIds.Distinct(StringComparer.Ordinal).Count() != sourceIds.Count
            || sourceIds.Any(sourceId => !_pack.Sources.ContainsKey(sourceId)))
        {
            throw new ArgumentException("Source restrictions must contain distinct Sources in the pinned content.", nameof(sourceIds));
        }

        var facts = Facts(composition);
        return Compose(new(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, sourceIds.Order(StringComparer.Ordinal).ToArray(),
            facts.WeaponAllocations)
            { AuthoredAdvancement = facts.AuthoredAdvancement, FeatAbilityDecisions = facts.FeatAbilityDecisions });
    }

    /// <inheritdoc />
    public ICharacterComposition SetCharacterOptionOverride(ICharacterComposition composition, string offerId, bool? enabled)
    {
        var offer = RootOffers().SingleOrDefault(candidate => candidate.Offer.Id == offerId);
        if (offer.Offer is null)
        {
            throw new ArgumentException("The Character Option is not offered by the pinned Character Element.", nameof(offerId));
        }

        var facts = Facts(composition);
        var overrides = facts.OptionOverrides.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        if (enabled is null)
        {
            overrides.Remove(offerId);
        }
        else
        {
            overrides[offerId] = enabled.Value;
        }

        return Compose(new(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, overrides, ResolveSourceIds(facts), facts.WeaponAllocations)
            { AuthoredAdvancement = facts.AuthoredAdvancement, FeatAbilityDecisions = facts.FeatAbilityDecisions });
    }

    /// <inheritdoc />
    public ICharacterComposition AssignAbilities(ICharacterComposition composition, IReadOnlyDictionary<string, int> inputs)
    {
        var facts = Facts(composition);
        var abilities = View(composition).Abilities.Select(ability => ability.Id).ToArray();
        var issue = InputIssue(facts.AbilityGeneration, inputs, abilities);
        if (issue is not null)
        {
            throw new ArgumentException(issue);
        }

        return Compose(new(facts.Choices, inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, ResolveSourceIds(facts), facts.WeaponAllocations)
            { AuthoredAdvancement = facts.AuthoredAdvancement, FeatAbilityDecisions = facts.FeatAbilityDecisions });
    }

    /// <inheritdoc />
    public ICharacterComposition ChangeAbilityGeneration(ICharacterComposition composition, string method, bool reroll)
    {
        var facts = Facts(composition);
        if (method is not ("standard-array" or "point-buy" or "application-rolls" or "physical-dice")
            || reroll && (method != "application-rolls" || facts.AbilityGeneration.Method != method))
        {
            throw new ArgumentException("Select a supported method; reroll only the active application-roll method.");
        }

        if (method == facts.AbilityGeneration.Method && !reroll)
        {
            return composition;
        }

        var rolls = method == "application-rolls" && (reroll || facts.AbilityGeneration.Rolls.Count == 0)
            ? AbilityGeneration.Roll() : facts.AbilityGeneration.Rolls;
        return InitializeAbilityAssignments(Compose(new(facts.Choices, new Dictionary<string, int>(), facts.Receipts,
            facts.ArmorId, facts.WeaponId, new(method, rolls), facts.OptionOverrides, ResolveSourceIds(facts),
            facts.WeaponAllocations)
            { AuthoredAdvancement = facts.AuthoredAdvancement, FeatAbilityDecisions = facts.FeatAbilityDecisions }));
    }

    private ICharacterComposition InitializeAbilityAssignments(ICharacterComposition composition)
    {
        var generation = Facts(composition).AbilityGeneration;
        if (generation.Method == "physical-dice")
        {
            return composition;
        }

        var view = View(composition);
        IReadOnlyList<int> values = generation.Method == "point-buy"
            ? Enumerable.Repeat(8, view.Abilities.Count).ToArray() : view.AbilityInputOptions;
        if (values.Count != view.Abilities.Count)
        {
            throw new InvalidOperationException("The generation results must match the number of offered abilities.");
        }

        return AssignAbilities(composition, view.Abilities.Select((ability, index) => (ability.Id, Value: values[index]))
            .ToDictionary(pair => pair.Id, pair => pair.Value, StringComparer.Ordinal));
    }

    private string? InputIssue(AbilityGeneration generation, IReadOnlyDictionary<string, int> inputs, IReadOnlyList<string> abilities)
    {
        if (inputs.Keys.Any(key => !abilities.Contains(key, StringComparer.Ordinal)))
        {
            return "Assign scores only to offered abilities.";
        }

        if (generation.Method == "point-buy")
        {
            if (inputs.Values.Any(value => value is < 8 or > 15))
            {
                return "Point-buy scores must be from 8 through 15.";
            }

            if (inputs.Values.Sum(AbilityGeneration.PointCost) > 27)
            {
                return "Point-buy assignments cannot exceed the 27-point budget.";
            }
        }
        else if (generation.Method == "physical-dice")
        {
            if (inputs.Values.Any(value => value is < 3 or > 18))
            {
                return "Physical dice totals must be from 3 through 18.";
            }
        }
        else
        {
            var available = generation.Method == "application-rolls" ? generation.Rolls.Select(roll => roll.Total).ToArray()
                : _pack.Elements[Content.CharacterElementId].Property<StandardArrayProperty>()?.Values
                    ?? throw new InvalidOperationException("The ability method is unavailable.");
            if (inputs.Values.GroupBy(value => value).Any(group => group.Count() > available.Count(value => value == group.Key)))
            {
                return "Assign each available result at most once; duplicate rolled totals may be used as often as rolled.";
            }
        }
        return null;
    }

    /// <inheritdoc />
    public ICharacterComposition ClaimEquipment(ICharacterComposition composition, string selectionId)
    {
        var facts = Facts(composition);
        if (facts.Receipts.Any(receipt => receipt.SelectionId == selectionId))
        {
            return composition;
        }

        var view = View(composition);
        var selection = view.Selections.SingleOrDefault(candidate => candidate.Id == selectionId);
        if (selection is not { IsPackage: true, Answers.Count: 1 })
        {
            throw new ArgumentException("Choose an available starting package before claiming it.");
        }

        var option = _pack.Elements[selection.Answers[0]];
        var package = option.Property<PackageProperty>() ?? throw new ArgumentException("The selected package is unavailable.");
        var items = ResolvePackageItems(selectionId, view, package);
        var receipt = new EquipmentReceipt(selectionId, option.Id, package.Gold, items);
        return Compose(new(facts.Choices, facts.Inputs, [.. facts.Receipts, receipt], facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, ResolveSourceIds(facts), facts.WeaponAllocations)
            { AuthoredAdvancement = facts.AuthoredAdvancement, FeatAbilityDecisions = facts.FeatAbilityDecisions });
    }

    private static OwnedItem[] ResolvePackageItems(string selectionId, BuildView view, PackageProperty package)
    {
        return package.Items.Select((item, index) =>
        {
            var target = item.Target;
            if (target is null)
            {
                var decision = view.Selections.SingleOrDefault(candidate => candidate.Id == item.TargetSelection);
                if (decision?.Answers.Count != 1)
                {
                    throw new ArgumentException("Complete the package's item choice before claiming it.");
                }

                target = decision.Answers[0];
            }
            return new OwnedItem($"{selectionId}/item-{index}", target, item.Quantity);
        }).ToArray();
    }

    /// <inheritdoc />
    public ICharacterComposition Equip(ICharacterComposition composition, string? armorId, string? weaponId)
    {
        var facts = Facts(composition);
        if (_ruleset.SupportsWeaponAllocations(Content) && weaponId != facts.WeaponId)
        {
            throw new CharacterDependencyUnavailableException();
        }
        var weapons = facts.Receipts.SelectMany(receipt => receipt.Items)
            .Where(item => item.Id == weaponId).Take(2).ToArray();
        var priorWeapons = facts.Receipts.SelectMany(receipt => receipt.Items)
            .Where(item => item.Id == facts.WeaponId).Take(2).ToArray();
        var priorIsProfileBacked = priorWeapons is [var prior]
            && _pack.Elements.TryGetValue(prior.ElementId, out var priorElement)
            && priorElement.Property<WeaponProfileProperty>() is not null;
        var nextIsProfileBacked = weapons is [var allocated]
            && _pack.Elements.TryGetValue(allocated.ElementId, out var allocation)
            && allocation.Property<WeaponProfileProperty>() is not null;
        if (weaponId != facts.WeaponId && (priorIsProfileBacked || nextIsProfileBacked))
        {
            // A profile describes a weapon kind, not authority to wield it.
            throw new CharacterDependencyUnavailableException();
        }
        if (armorId is not null && ArmorEquipmentAuthority.Resolve(_pack, facts.Receipts, armorId) is null
            || weaponId is not null && (weapons is not [var weapon] || weapon.Quantity < 1
                || !_pack.Elements.TryGetValue(weapon.ElementId, out var element)
                || element.Property<WeaponProperty>() is null && element.Property<WeaponProfileProperty>() is null))
        {
            throw new ArgumentException("Equipment must refer to owned items with the appropriate equipment property.");
        }

        return Compose(new(facts.Choices, facts.Inputs, facts.Receipts, armorId, weaponId, facts.AbilityGeneration,
            facts.OptionOverrides, ResolveSourceIds(facts), facts.WeaponAllocations)
            { AuthoredAdvancement = facts.AuthoredAdvancement, FeatAbilityDecisions = facts.FeatAbilityDecisions });
    }

    /// <summary>
    /// Evaluates accepted intent, independent candidate previews, retained answers and Ruleset-owned stages.
    /// </summary>
    public BuildView View(ICharacterComposition composition)
    {
        return BuildViewRequestCache.GetOrCreate(this, composition,
            () => ViewInternal(composition));
    }

    private BuildView ViewInternal(ICharacterComposition composition)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Build.DND5E5.View");
        var storedFacts = Facts(composition);
        activity?.SetTag("build.choice_count", storedFacts.Choices.Count);
        var sourceIds = ResolveSourceIds(storedFacts);
        var persistedFacts = WithFacts(storedFacts, sourceIds: sourceIds);
        var facts = persistedFacts;
        var evaluate = CreateChoiceSnapshotEvaluator(facts);
        var resolvedChoices = ResolveQualifiedChoices(facts, evaluate,
            count => activity?.SetTag("build.qualification_resolution_count", count));
        var cycleAnswers = resolvedChoices.Cycles;
        var activeChoices = resolvedChoices.Choices;
        var activeFacts = WithFacts(facts, choices: activeChoices);
        BuildView evaluation = evaluate(activeFacts.Choices);
        var projectedSelections = new List<Selection>();
        using (CharactersInstrumentation.StartActivity("Character.Build.DND5E5.ProjectSelections"))
        {
            foreach (var selection in evaluation.Selections)
            {
                var originalAnswers = facts.Choices.GetValueOrDefault(selection.Id) ?? [];
                var decisionPreview = EvaluateDecisionPreview((activeFacts, evaluation), selection.Id, evaluate);
                var ruleEligibility = EvaluateRequirement(selection.RuleRequirement, decisionPreview.View, decisionPreview.Facts,
                    new("selection", selection.Id, selection.OriginId));
                if (ruleEligibility.State != EligibilityState.Eligible)
                {
                    continue;
                }

                var replacingSelection = selection.Answers.Count >= selection.Count;
                var previewFacts = replacingSelection ? decisionPreview.Facts : activeFacts;
                var preview = replacingSelection ? decisionPreview.View : evaluation;
                var answerPreviews = new Dictionary<string, (BuildFacts Facts, BuildView View)>(StringComparer.Ordinal);
                (BuildFacts Facts, BuildView View) AnswerPreview(string answerId)
                {
                    if (!answerPreviews.TryGetValue(answerId, out var answerPreview))
                    {
                        answerPreview = EvaluateAnswerPreview((activeFacts, evaluation), decisionPreview,
                            selection.Id, answerId, evaluate);
                        answerPreviews.Add(answerId, answerPreview);
                    }
                    return answerPreview;
                }
                var candidates = _pack.Elements.Values
                    .Where(candidate => ContentPack.Matches(selection.SelectionRule!, candidate)
                        && candidate.SourceId is not null
                        && sourceIds.Contains(candidate.SourceId, StringComparer.Ordinal))
                    .Select(candidate =>
                    {
                        var candidatePreview = activeFacts.Choices.TryGetValue(selection.Id, out var selected)
                            && selected.Contains(candidate.Id, StringComparer.Ordinal)
                            ? AnswerPreview(candidate.Id)
                            : (previewFacts, preview);
                        var eligibility = EvaluateCandidate(candidate, selection, candidatePreview.Item2, candidatePreview.Item1,
                            ruleEligibility, includeAlreadyApplied: true);
                        if (selection.Count is null)
                        {
                            eligibility = Result(EligibilityState.Unresolved,
                                CapacityUnavailable(selection));
                        }
                        if (eligibility.State == EligibilityState.Eligible
                            && candidate.Property<FeatDefinitionProperty>() is not null && !HasImplementedFeat(candidate))
                        {
                            eligibility = Result(EligibilityState.Unresolved,
                                Reason("feat.dependencies-unavailable", "This feat's required mechanics are not available.",
                                    new("element", candidate.Id, selection.OriginId)));
                        }
                        return new CandidateEvaluation(candidate, eligibility);
                    })
                    .ToArray();

                var statuses = ProjectAnswerStatuses(selection, originalAnswers, ruleEligibility,
                    AnswerPreview, cycleAnswers);
                var selectable = ContentElement.SortSemantically(
                    candidates.Where(candidate => candidate.Eligibility.State == EligibilityState.Eligible)
                        .Select(candidate => candidate.Element)).ToArray();
                projectedSelections.Add(selection with
                {
                    Answers = Array.AsReadOnly(originalAnswers.ToArray()),
                    Options = Array.AsReadOnly(selectable),
                    IsPackage = selectable.Any(option => option.Property<PackageProperty>() is not null),
                    RecordedAnswers = statuses,
                    CandidateEvaluations = Array.AsReadOnly(candidates)
                });
            }
        }

        var retainedAnswers = Array.AsReadOnly(
            ProjectRetainedAnswers(facts, projectedSelections, cycleAnswers).ToArray());
        var completionIssues = CompletionIssues(projectedSelections, evaluation.Abilities);
        if (_ruleset.RequiresNumericFeatDecisions(Content) && facts.FeatAbilityDecisions is { } numericFacts)
        {
            var missingNumeric = evaluation.Occurrences.Where(occurrence =>
                    HasImplementedFeat(occurrence.Element)
                    && occurrence.Element.Property<FeatDefinitionProperty>()?.AbilityIncrease is not null)
                .Where(occurrence =>
                {
                    if (!evaluation.OccurrencePaths.TryGetValue(occurrence.Path, out var key))
                    {
                        return true;
                    }
                    var owner = BuildOccurrenceGraph.CaptureNumericOwner(
                        key, Content.CharacterElementId, evaluation.OccurrenceKeys, evaluation.EdgeProvenances);
                    var localId = occurrence.Element.Property<FeatDefinitionProperty>()!.AbilityIncrease!.Id;
                    return !numericFacts.Decisions.Any(item =>
                        item.DecisionId == localId && NumericFeatDecisionFacts.SameOwner(item.Owner, owner));
                })
                .Select(occurrence => Reason("decision.missing", "The feat's Ability increase is incomplete.",
                    new("element", occurrence.Element.Id, occurrence.Path)));
            completionIssues = Array.AsReadOnly(completionIssues.Concat(missingNumeric).ToArray());
        }
        var readinessIssues = ReadinessIssues(evaluation);
        {
            var unsupported = evaluation.Occurrences
                .Where(occurrence => occurrence.Element.Property<FeatDefinitionProperty>() is not null
                    && !HasImplementedFeat(occurrence.Element))
                .Select(occurrence => Reason("feat.dependencies-unavailable",
                    "This feat's required mechanics are not available.",
                    new("element", occurrence.Element.Id, occurrence.Path)))
                .Concat(projectedSelections.SelectMany(selection => selection.AnswerStatuses)
                    .SelectMany(answer => answer.Reasons)
                    .Where(reason => reason.Code == "feat.dependencies-unavailable"));
            readinessIssues = Array.AsReadOnly(readinessIssues.Concat(unsupported).ToArray());
        }
        var sources = _pack.Sources.Values.OrderBy(source => source.Id, StringComparer.Ordinal)
            .Select(source => new SourceView(source.Id, source.Name,
                sourceIds.Contains(source.Id, StringComparer.Ordinal))).ToArray();
        var optionGroups = ProjectCharacterOptions(facts, projectedSelections);
        var stages = ProjectStages(projectedSelections, evaluation.Abilities, completionIssues, readinessIssues);
        var unmappedRequired = stages.SelectMany(stage => stage.Reasons)
            .Where(reason => reason.Code == "stage.mapping-unavailable").ToArray();
        completionIssues = Array.AsReadOnly(completionIssues.Concat(unmappedRequired).ToArray());
        var isComplete = completionIssues.All(issue => issue.Code != "decision.missing"
            && issue.Code != "decision.invalid" && issue.Code != "decision.excess"
            && issue.Code != "input.missing" && issue.Code != "input.invalid");

        activity?.SetTag("build.selection_count", projectedSelections.Count);
        activity?.SetTag("build.occurrence_count", evaluation.Occurrences.Count);
        return evaluation with
        {
            Selections = Array.AsReadOnly(projectedSelections.ToArray()),
            BuildComplete = isComplete,
            SheetReady = readinessIssues.Count == 0,
            Sources = Array.AsReadOnly(sources),
            CharacterOptionGroups = optionGroups,
            RetainedAnswers = retainedAnswers,
            CompletionIssues = completionIssues,
            ReadinessIssues = readinessIssues,
            Stages = stages
        };
    }

    private BuildView EvaluateSnapshot(ICharacterComposition composition, BuildFacts facts,
        IReadOnlySet<BuildOccurrenceGraph.RuleIdentity>? forcedDisabledRules = null)
    {
        return BuildSnapshotQualification.Evaluate(BuildEvaluationIntent.FromCompositionFacts(facts, ResolveSourceIds(facts)),
            (disabled, requirement) => EvaluateCoreProjection(composition, facts, forcedDisabledRules is null ? disabled
                : new HashSet<BuildOccurrenceGraph.RuleIdentity>(forcedDisabledRules.Concat(disabled is null
                    ? Enumerable.Empty<BuildOccurrenceGraph.RuleIdentity>() : disabled)),
                projectLevelOnly: requirement is MinimumLevelRequirement),
            (requirement, view, subject) => EvaluateRequirement(requirement, view, facts, subject));
    }

    private QualificationRun SolveQualifications(BuildFacts facts,
        IReadOnlyDictionary<string, IReadOnlyList<string>> initialChoices,
        IReadOnlySet<AnswerIdentity> cycleAnswers,
        Func<IReadOnlyDictionary<string, IReadOnlyList<string>>, BuildView> evaluate)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Build.DND5E5.SolveQualifications");
        BuildFacts SnapshotFacts(IReadOnlyDictionary<string, IReadOnlyList<string>> choices)
        {
            return WithFacts(facts, choices: choices);
        }
        var run = ChoiceQualificationEngine.Solve(facts.Choices, initialChoices, cycleAnswers,
            evaluate,
            (selection, view, choices) => EvaluateRequirement(selection.RuleRequirement, view, SnapshotFacts(choices),
                new("selection", selection.Id, selection.OriginId)),
            (candidate, selection, view, choices, eligibility) => EvaluateCandidate(candidate, selection, view,
                SnapshotFacts(choices), eligibility, includeAlreadyApplied: true),
            candidate => candidate.Property<FeatDefinitionProperty>() is null || HasImplementedFeat(candidate),
            id => _pack.Elements.GetValueOrDefault(id));
        return new(run.Choices, run.Cycles);
    }

    private ChoiceQualificationEngine.Run ResolveQualifiedChoices(BuildFacts facts,
        Func<IReadOnlyDictionary<string, IReadOnlyList<string>>, BuildView>? evaluate = null,
        Action<long>? reportResolution = null)
    {
        evaluate ??= CreateChoiceSnapshotEvaluator(facts);
        return ChoiceQualificationEngine.Resolve(facts.Choices,
            (initial, excluded) =>
            {
                var run = SolveQualifications(facts, initial, excluded, evaluate);
                return new(run.Choices, run.Cycles);
            }, reportResolution);
    }

    private Func<IReadOnlyDictionary<string, IReadOnlyList<string>>, BuildView> CreateChoiceSnapshotEvaluator(
        BuildFacts facts)
    {
        // The fixed-point solver revisits identical choice sets from both its
        // recorded and independent starts, and projection revisits those sets.
        // Other facts, content and feat overrides are fixed for this evaluator.
        var snapshots = new Dictionary<string, BuildView>(StringComparer.Ordinal);
        BuildView Evaluate(IReadOnlyDictionary<string, IReadOnlyList<string>> choices)
        {
            var key = System.Text.Json.JsonSerializer.Serialize(choices.OrderBy(pair => pair.Key, StringComparer.Ordinal));
            if (snapshots.TryGetValue(key, out var cached))
            {
                return cached;
            }
            var snapshot = WithFacts(facts, choices: choices);
            var view = EvaluateSnapshot(Compose(snapshot), snapshot);
            if (snapshots.Count < 256)
            {
                snapshots.Add(key, view);
            }
            return view;
        }
        return Evaluate;
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> WithoutAnswers(
        IReadOnlyDictionary<string, IReadOnlyList<string>> choices,
        IReadOnlySet<AnswerIdentity> excluded)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var (decisionId, answers) in choices)
        {
            var retained = answers.Where(answer => !excluded.Contains(new(decisionId, answer))).ToArray();
            if (retained.Length > 0)
            {
                result[decisionId] = Array.AsReadOnly(retained);
            }
        }

        return result;
    }

    private EligibilityReason QualificationCycleReason(string decisionId, string answerId, string? originId,
        IReadOnlySet<AnswerIdentity> cycleAnswers)
    {
        var dependencies = cycleAnswers.OrderBy(answer => answer.DecisionId, StringComparer.Ordinal)
            .ThenBy(answer => answer.AnswerId, StringComparer.Ordinal)
            .Select(answer => new DiagnosticSubject("element", answer.AnswerId, answer.DecisionId))
            .ToArray();
        return Reason("requirement.cycle",
            "The recorded answer depends on a circular Selection qualification.",
            new("element", answerId, originId),
            dependencies.Length > 0 ? dependencies : [new("element", answerId, decisionId)]);
    }

    private EligibilityResult EvaluateCandidate(ContentElement candidate, Selection selection, BuildView preview,
        BuildFacts facts, EligibilityResult ruleEligibility, bool includeAlreadyApplied)
    {
        ContentRule? hitPointGrant = null;
        if (_ruleset.RequiredValidatorFor(Content) is { ContractVersion: 2 }
            && candidate.Type == "class")
        {
            if (facts.AuthoredAdvancement is { Version: 2 } authored
                && authored.Entries.Any(entry => entry.SelectionId == selection.Id)
                && (!preview.DecisionOrigins.ContainsKey(selection.Id)
                    || !authored.AllowsClassOwner(selection.Id, preview.CaptureOwner(selection.Id, Content.CharacterElementId))))
            {
                return Result(EligibilityState.Unmet, Reason("class.owner-conflict",
                    "This class decision conflicts with a retained choice owned by a different occurrence.",
                    new("element", candidate.Id, selection.OriginId),
                    [new("selection", selection.Id, selection.OriginId)]));
            }
            var shape = AuthoredHitPointGrantShape.Evaluate(_pack, candidate);
            if (shape.Eligibility.State != EligibilityState.Eligible)
            {
                return shape.Eligibility;
            }
            hitPointGrant = shape.Grant;
        }
        var qualification = BuildCandidateQualification.Evaluate(candidate, selection, preview,
            BuildEvaluationIntent.FromCompositionFacts(facts, ResolveSourceIds(facts)), ruleEligibility,
            (element, feat, snapshot, _) => QualifySuccessorFeat(element, feat, snapshot, facts, selection.Id),
            IsRepeatableTrainingFeat, includeAlreadyApplied,
            (requirement, subject) => EvaluateRequirement(requirement, preview, facts, subject, selection.Id));
        if (qualification.State != EligibilityState.Eligible || hitPointGrant?.Requirement is null)
        {
            return qualification;
        }
        return QualifyConditionalHitPointGrant(candidate, selection, preview, facts, hitPointGrant);
    }

    private EligibilityResult QualifyConditionalHitPointGrant(ContentElement candidate, Selection selection,
        BuildView preview, BuildFacts facts, ContentRule grant)
    {
        var subject = new DiagnosticSubject("element", candidate.Id, null);
        var dependency = new DiagnosticSubject("rule", grant.Id, candidate.Id);
        EligibilityResult unavailable(EligibilityState state, string message)
        {
            return Result(state, Reason("class.hit-point-grant-unavailable", message, subject, [dependency]));
        }
        if (!preview.DecisionOrigins.TryGetValue(selection.Id, out var decision))
        {
            return unavailable(EligibilityState.Unresolved, "The class decision origin is unavailable.");
        }
        var choices = facts.Choices.ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal);
        var answers = choices.GetValueOrDefault(selection.Id) ?? [];
        if (!answers.Contains(candidate.Id, StringComparer.Ordinal))
        {
            choices[selection.Id] = Array.AsReadOnly(answers.Append(candidate.Id).ToArray());
        }
        if (selection.Count is null || choices[selection.Id].Count > selection.Count)
        {
            return unavailable(EligibilityState.Unresolved, "The class decision cannot be evaluated.");
        }
        var proposed = WithFacts(facts, choices: choices);
        if (facts.AuthoredAdvancement is { Version: 2 } authored
            && authored.Entries.SingleOrDefault(entry => entry.SelectionId == selection.Id
                && entry.ClassElementId == candidate.Id) is { Active: false } retained)
        {
            // This candidate-only snapshot uses the already-matched real owner;
            // it is never persisted or used as a live class application.
            proposed = proposed with
            {
                AuthoredAdvancement = new(2, authored.Entries.Select(entry =>
                    entry with { Active = entry.EntryId == retained.EntryId }).ToArray(), authored.Gains)
            };
        }
        var composition = Compose(proposed);
        var classKey = OccurrenceKey.Answer(decision.Owner, decision.LocalId, candidate.Id);
        var initial = EvaluateSnapshot(composition, proposed);
        var classPath = initial.OccurrencePaths.FirstOrDefault(item => item.Value == classKey).Key;
        if (classPath is null)
        {
            return unavailable(EligibilityState.Unresolved, "The class occurrence is unavailable.");
        }
        var excludingGrant = EvaluateSnapshot(composition, proposed,
            forcedDisabledRules: new HashSet<BuildOccurrenceGraph.RuleIdentity>([new(classKey, classPath, grant.Id)]));
        var result = EvaluateRequirement(grant.Requirement, excludingGrant, proposed,
            new("occurrence", candidate.Id, classPath));
        return result.State == EligibilityState.Eligible ? result
            : new(result.State,
                Array.AsReadOnly(new[]
                {
                    Reason("class.hit-point-grant-unavailable",
                        "The class's required hit-point Grant condition is not satisfied.", subject, [dependency])
                }.Concat(result.Reasons).ToArray()));
    }

    private EligibilityResult QualifySuccessorFeat(ContentElement candidate, FeatDefinitionProperty feat,
        BuildView preview, BuildFacts facts, string decisionId)
    {
        var qualification = QualifySuccessorFeatCandidate(candidate, feat, "any", preview, facts, decisionId);
        if (qualification.State == FeatPrerequisiteEvaluator.State.Eligible)
        {
            return EligibilityResult.Eligible;
        }

        var state = qualification.State == FeatPrerequisiteEvaluator.State.Unmet
            ? EligibilityState.Unmet : EligibilityState.Unresolved;
        return new(state, Array.AsReadOnly(qualification.Reasons.Select(reason => Reason(reason.Code,
            reason.State == FeatPrerequisiteEvaluator.State.Unmet
                ? "The feat's requirements are not met."
                : "The feat's requirements cannot yet be verified.",
            new("element", candidate.Id, null))).ToArray()));
    }

    private FeatQualification.Result QualifySuccessorFeatCandidate(
        ContentElement candidate, FeatDefinitionProperty feat, string categoryScope,
        BuildView preview, BuildFacts facts, string decisionId)
    {
        return QualifySuccessorFeatCandidate(candidate, feat, categoryScope,
            CreateFeatQualificationContext(preview, facts), decisionId);
    }

    private static FeatQualification.Result QualifySuccessorFeatCandidate(
        ContentElement candidate, FeatDefinitionProperty feat, string categoryScope,
        FeatQualificationContext context, string decisionId)
    {
        var evidence = context.Decisions.TryGetValue(decisionId, out var origin)
            ? new FeatPrerequisiteEvaluator.DecisionEvidence(decisionId, candidate.Id, origin.Owner, context.Occurrences)
            : null;
        return FeatQualification.Evaluate(candidate.Id, feat, categoryScope, context.CharacterLevel,
            context.Abilities, context.Features, context.OtherFeats, evidence);
    }

    private FeatQualificationContext CreateFeatQualificationContext(BuildView preview, BuildFacts facts)
    {
        var characterLevel = CharacterLevel(facts, preview);
        var abilities = _pack.Elements.Values.Where(element => element.Property<AbilityProperty>() is not null)
            .ToDictionary(element => element.Id, element =>
            {
                var prefix = element.Property<AbilityProperty>()!.Prefix;
                var value = preview.Abilities.SingleOrDefault(ability => ability.Id == prefix);
                return value is { IsFallback: false, Issue: null, CalculationIssues.Count: 0 }
                    ? value.Score : null;
            }, StringComparer.Ordinal);
        var features = preview.Occurrences.Where(occurrence => occurrence.Element.Type == "feature")
            .Select(occurrence => occurrence.Element.Id).Distinct(StringComparer.Ordinal)
            .ToDictionary(id => id, _ => (bool?)true, StringComparer.Ordinal);
        var otherFeats = preview.Occurrences.Where(occurrence => occurrence.Element.Property<FeatDefinitionProperty>() is not null)
            .Select(occurrence => new FeatQualification.AcquiredFeat(occurrence.Element.Id, true)).ToList();
        return new(characterLevel, abilities, features, otherFeats, preview.DecisionOrigins, preview.OccurrenceKeys);
    }

    internal int? CharacterLevel(BuildFacts facts, BuildView view)
    {
        if (facts.AuthoredAdvancement is { } authored)
        {
            var active = authored.Entries.SingleOrDefault(entry => entry.Active);
            if (active is null)
            {
                if (authored.Version == 2 && facts.Choices.Values.SelectMany(answers => answers).Any(id =>
                    _pack.Elements.TryGetValue(id, out var item) && item.Type == "class"))
                {
                    return null;
                }
                return 0;
            }
            if (!view.DecisionOrigins.TryGetValue(active.SelectionId, out var decision))
            {
                return null;
            }
            var owner = OccurrenceKey.Answer(decision.Owner, decision.LocalId, active.ClassElementId);
            var anchor = OccurrenceKey.Entry(owner, active.EntryId.ToString("D"));
            return view.OccurrenceKeys.Contains(owner) && view.OccurrenceKeys.Contains(anchor)
                ? active.Level : null;
        }
        return null;
    }

    private EligibilityResult EvaluateRequirement(RequirementDeclaration? requirement, BuildView view,
        BuildFacts facts, DiagnosticSubject subject, string? decisionId = null)
    {
        if (requirement is MinimumLevelRequirement level)
        {
            var origin = decisionId is not null
                ? view.DecisionOrigins.GetValueOrDefault(decisionId)?.Owner
                : view.DecisionOrigins.GetValueOrDefault(subject.Id)?.Owner
                    ?? (subject.OriginId is null ? null : view.OccurrencePaths.GetValueOrDefault(subject.OriginId));
            if (origin is null)
            {
                return Result(EligibilityState.Unresolved,
                    Reason("requirement.level-unresolved", "The actual requirement origin is unavailable.", subject));
            }
            var active = facts.AuthoredAdvancement?.Entries.SingleOrDefault(entry => entry.Active);
            var bindings = view.Occurrences.Where(item => item.Element.GetComponent<ProgressionComponent>() is not null)
                .Select(item =>
                {
                    var owner = view.OccurrencePaths[item.Path];
                    var entry = active is not null && owner.Kind == OccurrenceKind.SelectionAnswer
                        && owner.Second == active.ClassElementId
                        && view.OccurrenceKeys.Contains(OccurrenceKey.Entry(owner, active.EntryId.ToString("D")))
                            ? active.Level : (int?)null;
                    return new ProgressionBinding(owner, item.Element.GetComponent<ProgressionComponent>()!.Declaration, entry);
                }).ToArray();
            var evaluated = CharacterLevelRequirementEvaluator.Evaluate(level.Requirement, origin,
                CharacterLevel(facts, view), view.OccurrenceKeys, bindings);
            return evaluated.State switch
            {
                LevelRequirementState.Satisfied => EligibilityResult.Eligible,
                LevelRequirementState.NotSatisfied => Result(EligibilityState.Unmet,
                    Reason("requirement.unmet", "The minimum level has not been reached.", subject)),
                _ => Result(EligibilityState.Unresolved,
                    Reason("requirement.level-unresolved", "The required level origin is unavailable.", subject))
            };
        }
        return BuildRequirementEvaluation.Evaluate(requirement, view, facts.Inputs, subject);
    }

    private IReadOnlyList<RecordedAnswer> ProjectAnswerStatuses(Selection selection,
        IReadOnlyList<string> answers, EligibilityResult decisionEligibility,
        Func<string, (BuildFacts Facts, BuildView View)> answerPreviewFor,
        IReadOnlySet<AnswerIdentity> cycleAnswers)
    {
        var result = new List<RecordedAnswer>(answers.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (selection.Count is null)
        {
            return Array.AsReadOnly(answers.Select(answerId => new RecordedAnswer(selection.Id, answerId,
                AnswerState.Invalid,
                [CapacityUnavailable(selection)])).ToArray());
        }
        if (answers.Count > selection.Count)
        {
            return Array.AsReadOnly(answers.Select(answerId => new RecordedAnswer(selection.Id, answerId,
                AnswerState.Invalid,
                [Reason("answer.excess", "This retained answer belongs to an over-capacity Selection.",
                    new("element", answerId, selection.OriginId))])).ToArray());
        }

        for (var index = 0; index < answers.Count; index++)
        {
            var answerId = answers[index];
            var subject = new DiagnosticSubject("element", answerId, selection.OriginId);
            if (cycleAnswers.Contains(new(selection.Id, answerId)))
            {
                result.Add(new(selection.Id, answerId, AnswerState.Invalid,
                    [QualificationCycleReason(selection.Id, answerId, selection.OriginId, cycleAnswers)]));
                continue;
            }

            if (decisionEligibility.State != EligibilityState.Eligible)
            {
                result.Add(new(selection.Id, answerId, AnswerState.Invalid, decisionEligibility.Reasons));
                continue;
            }

            if (!seen.Add(answerId))
            {
                result.Add(new(selection.Id, answerId, AnswerState.Invalid,
                    [Reason("answer.not-offered", "Duplicate answers are not offered by this Selection.", subject)]));
                continue;
            }

            var definition = _pack.Elements.GetValueOrDefault(answerId);
            if (definition is not null && ContentPack.Matches(selection.SelectionRule!, definition))
            {
                var answerPreview = answerPreviewFor(answerId);
                var eligibility = EvaluateCandidate(definition, selection, answerPreview.View, answerPreview.Facts,
                    decisionEligibility, includeAlreadyApplied: true);
                if (eligibility.State != EligibilityState.Eligible)
                {
                    result.Add(new(selection.Id, answerId, AnswerState.Invalid, eligibility.Reasons));
                }
                else if (definition.Property<FeatDefinitionProperty>() is not null
                    && !HasImplementedFeat(definition))
                {
                    result.Add(new(selection.Id, answerId, AnswerState.Invalid,
                        [Reason("feat.dependencies-unavailable",
                            "This feat's required mechanics are not available.", subject)]));
                }
                else
                {
                    result.Add(new(selection.Id, answerId, AnswerState.Active, []));
                }
            }
            else
            {
                result.Add(new(selection.Id, answerId, AnswerState.Invalid,
                    [Reason("answer.not-offered", "The retained answer is not offered by this Selection.", subject)]));
            }
        }

        return Array.AsReadOnly(result.ToArray());
    }

    private IReadOnlyList<RecordedAnswer> ProjectRetainedAnswers(BuildFacts facts,
        IReadOnlyList<Selection> selections, IReadOnlySet<AnswerIdentity> cycleAnswers)
    {
        var available = selections.ToDictionary(selection => selection.Id, StringComparer.Ordinal);
        var result = new List<RecordedAnswer>();
        foreach (var (decisionId, answers) in facts.Choices)
        {
            if (available.TryGetValue(decisionId, out var selection))
            {
                result.AddRange(selection.AnswerStatuses);
                continue;
            }

            foreach (var answerId in answers)
            {
                if (cycleAnswers.Contains(new(decisionId, answerId)))
                {
                    result.Add(new(decisionId, answerId, AnswerState.Invalid,
                        [QualificationCycleReason(decisionId, answerId, null, cycleAnswers)]));
                }
                else
                {
                    result.Add(new(decisionId, answerId, AnswerState.Dormant,
                        [Reason("decision.unavailable", "The answer's original decision is not currently offered.",
                            new("selection", decisionId, null))]));
                }
            }
        }

        return Array.AsReadOnly(result.ToArray());
    }

    private static IReadOnlyList<EligibilityReason> CompletionIssues(IReadOnlyList<Selection> selections,
        IReadOnlyList<AbilityResult> abilities)
    {
        var issues = new List<EligibilityReason>();
        foreach (var selection in selections)
        {
            var subject = new DiagnosticSubject("selection", selection.Id, selection.OriginId);
            if (selection.Count is null)
            {
                issues.Add(CapacityUnavailable(selection));
            }
            if (selection.ExcessCount > 0)
            {
                issues.Add(Reason("decision.excess", "The Selection has more recorded answers than allowed.", subject));
            }

            foreach (var answer in selection.AnswerStatuses.Where(answer => answer.State == AnswerState.Invalid))
            {
                issues.Add(Reason("decision.invalid", "A retained answer is not currently valid.", subject,
                    [new("element", answer.AnswerId, selection.OriginId)]));
            }

            if (selection.RemainingCount > 0)
            {
                issues.Add(Reason("decision.missing", "The required Selection is incomplete.", subject));
            }
        }

        foreach (var ability in abilities)
        {
            if (ability.Input is null)
            {
                issues.Add(Reason("input.missing", "The required ability input has not been assigned.",
                    new("ability-input", ability.Id, null)));
            }
            else if (ability.Issue is not null)
            {
                issues.Add(Reason("input.invalid", "The recorded ability input is invalid.",
                    new("ability-input", ability.Id, null)));
            }
        }

        return Array.AsReadOnly(issues.ToArray());
    }

    private static IReadOnlyList<EligibilityReason> ReadinessIssues(BuildView evaluation)
    {
        var issues = evaluation.Statistics.SelectMany(statistic => statistic.CalculationIssues)
            .Concat(evaluation.Abilities.SelectMany(ability => ability.CalculationIssues))
            .Concat(evaluation.OccurrenceIssues)
            .ToList();
        if (!evaluation.SheetReady && issues.Count == 0)
        {
            issues.Add(Reason("calculation.unresolved", "A required sheet presentation value is unresolved.",
                new("occurrence", "sheet-presentation", null)));
        }

        var distinct = issues.Distinct().ToArray();
        return Array.AsReadOnly(distinct);
    }

    private IReadOnlyList<CharacterOptionGroupView> ProjectCharacterOptions(BuildFacts facts,
        IReadOnlyList<Selection> selections)
    {
        var root = _pack.Elements[Content.CharacterElementId];
        return Array.AsReadOnly(root.CharacterOptions.Select(group =>
        {
            var offers = group.Offers.Select(offer =>
            {
                var target = _pack.Elements[offer.TargetElementId];
                var overrideValue = facts.OptionOverrides.GetValueOrDefault(offer.Id);
                var hasOverride = facts.OptionOverrides.ContainsKey(offer.Id);
                var source = hasOverride ? "override"
                    : offer.DefaultEnabled.HasValue ? "offer"
                    : target.OptionDefault.HasValue ? "element"
                    : "implicit";
                var enabled = hasOverride ? overrideValue
                    : offer.DefaultEnabled ?? target.OptionDefault ?? false;
                var origin = $"{Content.CharacterElementId}/option/{offer.Id}";
                var descendants = selections.Where(selection => selection.Id.StartsWith(origin + "/", StringComparison.Ordinal))
                    .ToArray();
                var mechanics = target.Rules.Select(rule => new MechanicSummary(rule.Id, rule.Kind,
                    rule switch
                    {
                        { Kind: "grant" } => $"Grant {rule.Target}.",
                        SelectionContentRule selection => $"Selection of {selection.Count} matching Element(s).",
                        { Kind: "statistic" } => $"A statistic Rule targets {rule.Target}.",
                        _ => "Validated Rule."
                    })).ToArray();
                return new CharacterOptionOfferView(offer.Id, offer.TargetElementId, target.Name, target.Description,
                    target.SourceId ?? string.Empty, offer.DefaultEnabled, target.OptionDefault,
                    hasOverride ? overrideValue : null, enabled, source, origin,
                    Array.AsReadOnly(descendants.Select(selection => new DecisionSummary(selection.Id, selection.Name, selection.Count)).ToArray()),
                    Array.AsReadOnly(mechanics));
            }).ToArray();
            return new CharacterOptionGroupView(group.Id, group.Name, Array.AsReadOnly(offers));
        }).ToArray());
    }

    private IReadOnlyList<BuildStage> ProjectStages(IReadOnlyList<Selection> selections,
        IReadOnlyList<AbilityResult> abilities, IReadOnlyList<EligibilityReason> completionIssues,
        IReadOnlyList<EligibilityReason> readinessIssues)
    {
        var stageIds = new[] { "concept", "origin", "class", "abilities", "equipment", "review" };
        var labels = new[] { "Concept", "Origin", "Class", "Abilities", "Equipment", "Review" };
        var sectionIds = new[]
        {
            new[] { ("concept.details", "details") },
            new[] { ("origin.decisions", "selections") },
            new[] { ("class.decisions", "selections"), ("class.options", "character-options") },
            new[] { ("abilities.inputs", "abilities") },
            new[] { ("equipment.decisions", "selections"), ("equipment.inventory", "equipment") },
            new[] { ("review.summary", "review") }
        };
        var stageDecisions = stageIds.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);
        var stageAbilities = stageIds.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);
        var stageOffers = stageIds.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);
        var decisionStages = new Dictionary<string, string>(StringComparer.Ordinal);
        stageOffers["class"].AddRange(RootOffers().Select(value => value.Offer.Id));
        var mappingReasons = new List<EligibilityReason>();
        foreach (var selection in selections)
        {
            var stageId = StageForDecision(selection.Id)
                ?? (selection.OriginId?.StartsWith("dnd5e5-a1.", StringComparison.Ordinal) == true ? "class" : null);
            if (stageId is null)
            {
                mappingReasons.Add(Reason("stage.mapping-unavailable",
                    "A required active decision has no Ruleset stage mapping.",
                    new("selection", selection.Id, selection.OriginId)));
                continue;
            }

            stageDecisions[stageId].Add(selection.Id);
            decisionStages[selection.Id] = stageId;
            if (selection.Id.Contains("/option/", StringComparison.Ordinal))
            {
                var parts = selection.Id.Split("/option/", StringSplitOptions.None);
                if (parts.Length == 2 && parts[1].Split('/')[0] is { Length: > 0 } offerId)
                {
                    stageOffers[stageId].Add(offerId);
                }
            }
        }

        foreach (var ability in abilities)
        {
            stageAbilities["abilities"].Add(ability.Id);
        }

        var allStageIssues = completionIssues.ToLookup(issue => issue.Subject.Kind == "selection"
            ? decisionStages.GetValueOrDefault(issue.Subject.Id) ?? "review"
            : issue.Subject.Kind == "ability-input" ? "abilities" : "review", StringComparer.Ordinal);
        return Array.AsReadOnly(stageIds.Select((stageId, index) =>
        {
            var sections = sectionIds[index].Select(section => new BuildSection(section.Item1,
                section.Item2,
                section.Item2 == "selections" ? Array.AsReadOnly(stageDecisions[stageId].ToArray()) : [],
                section.Item2 == "abilities" ? Array.AsReadOnly(stageAbilities[stageId].ToArray()) : [],
                section.Item2 == "character-options" ? Array.AsReadOnly(stageOffers[stageId].Distinct(StringComparer.Ordinal).ToArray()) : [])).ToArray();
            var stageIssues = allStageIssues[stageId].ToList();
            if (stageId == "review")
            {
                stageIssues.AddRange(completionIssues);
                stageIssues.AddRange(mappingReasons);
                stageIssues.AddRange(readinessIssues);
            }

            var status = stageId == "review" && (mappingReasons.Count > 0 || readinessIssues.Count > 0)
                ? "unavailable"
                : stageIssues.Count > 0 ? "incomplete" : "complete";
            return new BuildStage(stageId, labels[index], status,
                Array.AsReadOnly(stageIssues.Distinct().ToArray()), Array.AsReadOnly(sections));
        }).ToArray());
    }

    private string? StageForDecision(string id)
    {
        var root = Content.CharacterElementId;
        if (id.StartsWith(root + "/option/", StringComparison.Ordinal))
        {
            return "class";
        }

        var path = id.StartsWith(root + "/", StringComparison.Ordinal)
            ? id[(root.Length + 1)..].Split('/') : [];
        if (path.Length >= 3 && path[0] is "class" or "background" && path[2] == "equipment")
        {
            return "equipment";
        }

        var originPrefixes = new[] { "species", "background", "common", "languages", "origin", "browse" };
        if (originPrefixes.Any(prefix => id.StartsWith(root + "/" + prefix, StringComparison.Ordinal)))
        {
            return "origin";
        }

        if (id.StartsWith(root + "/class", StringComparison.Ordinal)
            || id.StartsWith(root + "/independent", StringComparison.Ordinal))
        {
            return "class";
        }

        return null;
    }

    private IEnumerable<(CharacterOptionGroupDefinition Group, CharacterOptionOfferDefinition Offer)> RootOffers()
    {
        return _pack.Elements[Content.CharacterElementId].CharacterOptions
            .SelectMany(group => group.Offers.Select(offer => (group, offer)));
    }

    private bool IsOfferEnabled(CharacterOptionOfferDefinition offer, BuildFacts facts)
    {
        if (facts.OptionOverrides.TryGetValue(offer.Id, out var overrideValue))
        {
            return overrideValue;
        }

        var target = _pack.Elements[offer.TargetElementId];
        return offer.DefaultEnabled ?? target.OptionDefault ?? false;
    }

    private static bool RuleInputRequirementIsSatisfied(RequirementDeclaration? requirement, BuildFacts facts)
    {
        return requirement switch
        {
            null => true,
            AbilityInputRequirement ability => facts.Inputs.TryGetValue(ability.AbilityPrefix, out var value)
                && value >= ability.AtLeast,
            _ => true
        };
    }

    private string[] ResolveSourceIds(BuildFacts facts)
    {
        if (facts.SourceIds is null)
        {
            if (content.PackId == "srd-5.2.1" && content.PackVersion == "0.2.0"
                && content.CharacterElementId == "srd521:character:default")
            {
                return ["source:srd-5.2.1"];
            }

            throw new InvalidSavedBuildCompositionException("The saved D&D build is missing explicit Source restrictions.");
        }

        if (facts.SourceIds.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidSavedBuildCompositionException("The saved D&D build composition is invalid.");
        }

        return facts.SourceIds.Order(StringComparer.Ordinal).ToArray();
    }

    private static BuildFacts WithFacts(BuildFacts facts,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? choices = null,
        IReadOnlyDictionary<string, int>? inputs = null,
        IReadOnlyList<EquipmentReceipt>? receipts = null,
        string? armorId = null, string? weaponId = null, AbilityGeneration? abilityGeneration = null,
        IReadOnlyDictionary<string, bool>? optionOverrides = null, IReadOnlyList<string>? sourceIds = null)
    {
        return new(choices ?? facts.Choices, inputs ?? facts.Inputs, receipts ?? facts.Receipts,
            armorId ?? facts.ArmorId, weaponId ?? facts.WeaponId, abilityGeneration ?? facts.AbilityGeneration,
            optionOverrides ?? facts.OptionOverrides, sourceIds ?? facts.SourceIds, facts.WeaponAllocations)
            { AuthoredAdvancement = facts.AuthoredAdvancement, FeatAbilityDecisions = facts.FeatAbilityDecisions };
    }

    private (BuildFacts Facts, BuildView View) EvaluateDecisionPreview(
        (BuildFacts Facts, BuildView View) active, string decisionId,
        Func<IReadOnlyDictionary<string, IReadOnlyList<string>>, BuildView> evaluate)
    {
        if (!active.Facts.Choices.ContainsKey(decisionId))
        {
            return active;
        }

        var facts = WithoutDecisionAnswers(active.Facts, decisionId);
        return (facts, evaluate(facts.Choices));
    }

    private (BuildFacts Facts, BuildView View) EvaluateAnswerPreview(
        (BuildFacts Facts, BuildView View) active, (BuildFacts Facts, BuildView View) decisionPreview,
        string decisionId, string answerId,
        Func<IReadOnlyDictionary<string, IReadOnlyList<string>>, BuildView> evaluate)
    {
        if (!active.Facts.Choices.TryGetValue(decisionId, out var answers)
            || !answers.Contains(answerId, StringComparer.Ordinal))
        {
            return active;
        }

        if (answers.Count == 1)
        {
            return decisionPreview;
        }

        var facts = WithoutAnswer(active.Facts, decisionId, answerId);
        return (facts, evaluate(facts.Choices));
    }

    private static BuildFacts WithoutDecisionAnswers(BuildFacts facts, string decisionId)
    {
        var choices = facts.Choices.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        choices.Remove(decisionId);
        return WithFacts(facts, choices: choices);
    }

    private static BuildFacts WithoutAnswer(BuildFacts facts, string decisionId, string answerId)
    {
        var choices = facts.Choices.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        if (choices.TryGetValue(decisionId, out var answers))
        {
            var answerIndex = Array.IndexOf(answers.ToArray(), answerId);
            if (answerIndex >= 0)
            {
                var withoutAnswer = answers.Where((_, index) => index != answerIndex).ToArray();
                if (withoutAnswer.Length == 0)
                {
                    choices.Remove(decisionId);
                }
                else
                {
                    choices[decisionId] = Array.AsReadOnly(withoutAnswer);
                }
            }
        }

        return WithFacts(facts, choices: choices);
    }

    private static bool ChoicesEqual(IReadOnlyDictionary<string, IReadOnlyList<string>> left,
        IReadOnlyDictionary<string, IReadOnlyList<string>> right)
    {
        return left.Count == right.Count && left.All(pair => right.TryGetValue(pair.Key, out var value)
            && pair.Value.SequenceEqual(value, StringComparer.Ordinal));
    }

    private static EligibilityResult Result(EligibilityState state, params EligibilityReason[] reasons)
    {
        return new(state, Array.AsReadOnly(reasons));
    }

    private static EligibilityReason Reason(string code, string message, DiagnosticSubject subject,
        IReadOnlyList<DiagnosticSubject>? dependencies = null)
    {
        return new(code, message, subject, dependencies ?? []);
    }

    internal static EligibilityReason CapacityUnavailable(Selection selection)
    {
        var (code, message) = selection.SelectionRule?.CountResolution?.Reason switch
        {
            ProgressionSelectionCountReason.MissingProgression =>
                ("decision.capacity-missing-progression", "The Selection's required progression is unavailable."),
            ProgressionSelectionCountReason.InvalidProgression =>
                ("decision.capacity-invalid-progression", "The Selection's required progression is invalid or ambiguous."),
            ProgressionSelectionCountReason.NoApplicableThreshold =>
                ("decision.capacity-no-threshold", "No Selection capacity threshold applies to the progression."),
            _ => ("decision.capacity-unresolved", "The Selection capacity cannot be resolved.")
        };
        return Reason(code, message, new("selection", selection.Id, selection.OriginId));
    }

    private BuildView EvaluateCore(ICharacterComposition composition, BuildFacts facts,
        IReadOnlySet<BuildOccurrenceGraph.RuleIdentity>? disabledRules = null)
    {
        return EvaluateCoreProjection(composition, facts, disabledRules, projectLevelOnly: false);
    }

    private BuildView EvaluateCoreProjection(ICharacterComposition composition, BuildFacts facts,
        IReadOnlySet<BuildOccurrenceGraph.RuleIdentity>? disabledRules, bool projectLevelOnly)
    {
        var intent = BuildEvaluationIntent.FromCompositionFacts(facts, ResolveSourceIds(facts));
        var graph = new BuildOccurrenceGraph(_pack,
            intent,
            disabledRules, IsRepeatableTrainingFeat, CanApplyFeatMechanics,
            facts.AuthoredAdvancement);
        var occurrences = graph.Occurrences;
        var decisions = graph.Decisions;
        var excluded = graph.Excluded;
        void Apply(string id, string path, int depth, string? decision = null, OccurrenceKey? key = null,
            bool isCharacterOption = false)
        {
            graph.Apply(id, path, depth, decision, key, isCharacterOption);
        }

        void ApplyAll()
        {
            Apply(Content.CharacterElementId, Content.CharacterElementId, 0);
            foreach (var offer in RootOffers())
            {
                if (IsOfferEnabled(offer.Offer, facts))
                {
                    var origin = $"{Content.CharacterElementId}/option/{offer.Offer.Id}";
                    Apply(offer.Offer.TargetElementId, origin, 1, key: OccurrenceKey.Grant(
                        graph.OccurrenceKeys[Content.CharacterElementId], offer.Offer.Id, offer.Offer.TargetElementId),
                        isCharacterOption: true);
                }
            }
        }
        ApplyAll();
        var excludedNumericGrants = ExcludeUnqualifiedNumericFeats(graph, facts);
        graph.ExcludeDuplicateOccurrences();

        if (excluded.Count > 0)
        {
            graph.Clear();
            ApplyAll();
        }
        graph.UnsupportedFeats.AddRange(excludedNumericGrants);

        var inputIssue = InputIssue(facts.AbilityGeneration, facts.Inputs,
            occurrences.Where(occurrence => occurrence.Element.Property<AbilityProperty>() is not null)
                .Select(occurrence => occurrence.Element.Property<AbilityProperty>()!.Prefix).ToArray());
        var collected = BuildContributionSet.Collect(intent,
            _pack, occurrences, inputIssue);
        HitPointProgressionContext? authoredBinding = null;
        IReadOnlyList<AuthoredHitPointGain> authoredGains = [];
        if (facts.AuthoredAdvancement is { } authored && graph.UnsupportedMechanics.Count == 1)
        {
            // Evaluation can inspect a tentative v2 snapshot. Persisted v2
            // remains closed until its full transaction boundary is enabled.
            if (authored.Version == 2)
            {
                authored.ValidateV2Structure();
            }
            else
            {
                authored.ValidateStructure();
            }
            var applied = graph.UnsupportedMechanics[0];
            var binding = AuthoredHitPointBinding.TryCreate(_pack, Content, graph, authored, applied.Path);
            if (binding is not null)
            {
                var gains = authored.Gains.Where(gain => gain.EntryId.ToString("D") == binding.Entry.First).ToArray();
                if (gains.Any(gain => gain.GrantId != binding.Origin.First
                    || gain.ElementId != binding.Origin.Second || gain.AttainedLevel > binding.Declaration.Maximum))
                {
                    throw new InvalidSavedBuildCompositionException("A saved authored gain does not match its actual Grant.");
                }
                var mechanic = binding.AuthoredMechanic!;
                foreach (var gain in gains)
                {
                    var raw = gain.Kind == "automatic-starting" ? mechanic.Die : gain.RawInput!.Value;
                    if (raw < 1 || raw > mechanic.Die || gain.Kind == "fixed" && raw != mechanic.Fixed
                        || gain.State == "accepted" && (gain.ModifierAtGain is < -5 or > 10
                            || gain.AcceptedBase != HitPointGainMechanic.AcceptedBase(raw, gain.ModifierAtGain!.Value,
                                gain.Kind is "physical-roll" or "application-roll")))
                    {
                        throw new InvalidSavedBuildCompositionException("A saved authored gain conflicts with its pinned declaration.");
                    }
                }
                // Persisted/generated provenance is validated at the Character-owned evidence boundary.
                authoredBinding = binding;
                authoredGains = Array.AsReadOnly(gains);
                var registered = _mechanics.Require<IHitPointGainMechanic>(mechanic.Mechanic);
                var inputs = Array.AsReadOnly(gains.Select(gain => new HitPointGainInput(
                    gain.EntryId.ToString("D"), gain.AttainedLevel, gain.AcceptedBase, gain.ModifierAtGain)).ToArray());
                var prefix = mechanic.Modifier[..^".modifier".Length];
                collected.Add(new(mechanic.Target, applied.Path, [mechanic.Modifier], calculate =>
                {
                    if (inputs.Count(gain => gain.AttainedLevel <= binding.Level) != binding.Level)
                    {
                        return null;
                    }
                    var current = inputIssue is null && facts.Inputs.ContainsKey(prefix)
                        ? calculate(mechanic.Modifier) : null;
                    return registered.Evaluate(new(binding, inputs, current)).Contribution;
                }));
                graph.UnsupportedMechanics.Clear();
            }
        }

        if (projectLevelOnly)
        {
            // This internal level preview retains independent graph and saved-gain
            // validation, but does not calculate unrelated options or presentation.
            return new([], [], [], [], [], false, false, [], null, [], [], [], [], [], [])
            {
                Occurrences = Array.AsReadOnly(occurrences.Select(occurrence => (occurrence.Path, occurrence.Element)).ToArray()),
                DecisionOrigins = graph.DecisionOrigins,
                OccurrenceKeys = graph.Keys,
                OccurrencePaths = graph.OccurrenceKeys,
                EdgeProvenances = graph.EdgeProvenances
            };
        }

        var selections = BuildSelectionProjection.Project(intent, _pack, graph, IsRepeatableTrainingFeat);
        var contributions = collected.Contributions;
        var abilityDefinitions = collected.AbilityDefinitions;

        var unresolvedAbilities = new HashSet<string>(StringComparer.Ordinal);
        var recursiveStatistics = RecursiveStatistics(graph);
        var authoredIncreases = CollectAuthoredNumericIncreases(graph, facts, unresolvedAbilities);
        var calculation = new BuildStatisticCalculation(contributions,
            abilityDefinitions.Select(occurrence => new BuildStatisticCalculation.Ability(
                occurrence.Element.Id, occurrence.Element.Property<AbilityProperty>()!.Prefix,
                occurrence.Element.Property<AbilityProperty>()!.Maximum,
                inputIssue is null && facts.Inputs.ContainsKey(occurrence.Element.Property<AbilityProperty>()!.Prefix))).ToArray(),
            [], unresolvedAbilities,
            authoredBinding is null ? new HashSet<string>() : new HashSet<string>(["hit-points"]),
            null, recursiveStatistics, authoredIncreases);
        int? Calculate(string id)
        {
            return calculation.Calculate(id);
        }
        var numericContributions = calculation.NumericContributions;
        IEnumerable<string> ProjectStatisticSource(string statistic, string source)
        {
            if (statistic == "hit-points" && authoredBinding is not null
                && graph.OccurrenceKeys.GetValueOrDefault(source) == authoredBinding.Origin)
            {
                return authoredGains.Where(gain => gain.AttainedLevel <= authoredBinding.Level)
                    .Select(gain => gain.GainId.ToString("D"));
            }
            return [source];
        }
        IEnumerable<DiagnosticSubject> UnresolvedSubjects(string statistic)
        {
            if (statistic == "hit-points" && authoredBinding is not null)
            {
                var modifier = authoredBinding.AuthoredMechanic!.Modifier;
                var prefix = modifier[..^".modifier".Length];
                if (inputIssue is not null || !facts.Inputs.ContainsKey(prefix))
                {
                    yield return new("ability", prefix, null);
                }
                foreach (var gain in authoredGains.Where(gain => gain.AttainedLevel <= authoredBinding.Level
                    && gain.State == "pending"))
                {
                    yield return new("gain", gain.GainId.ToString("D"), null);
                }
            }
        }
        var projectedCalculation = BuildCalculationProjection.Project(
            intent, collected,
            calculation, _pack, inputIssue, ProjectStatisticSource, UnresolvedSubjects);
        var statistics = projectedCalculation.Statistics.ToArray();
        var abilities = projectedCalculation.Abilities.ToArray();
        var attacks = new List<Attack>();
        var weaponItem = facts.Receipts.SelectMany(receipt => receipt.Items).SingleOrDefault(item => item.Id == facts.WeaponId);
        var unresolvedWeaponProfile = weaponItem is not null
            && _pack.Elements[weaponItem.ElementId].Property<WeaponProfileProperty>() is not null;
        if (weaponItem is not null && !unresolvedWeaponProfile
            && _pack.Elements[weaponItem.ElementId].Property<WeaponProperty>() is { } weapon)
        {
            var element = _pack.Elements[weaponItem.ElementId];
            var modifier = Calculate($"{weapon.Ability}.modifier");
            var proficiency = Calculate("weapon-proficiency");
            if (modifier.HasValue && proficiency.HasValue)
            {
                attacks.Add(new(element.Name, modifier.Value + proficiency.Value,
                    $"{weapon.Damage}{(modifier.Value < 0 ? "" : "+")}{modifier.Value} {weapon.DamageType}",
                    occurrences.Any(occurrence => occurrence.Element.Property<WeaponMasteryProperty>()?.WeaponId == weaponItem.ElementId)
                        ? weapon.Mastery : null));
            }
        }
        var presentationReady = !unresolvedWeaponProfile;
        var toolProficiencies = ProjectToolProficiencies(occurrences);
        var presentedTools = new HashSet<string>(StringComparer.Ordinal);
        var entries = occurrences.Where(occurrence => occurrence.Element.Property<ToolProficiencyProperty>() is null
                || presentedTools.Add(occurrence.Element.Id))
            .SelectMany(occurrence => occurrence.Element.Entries.Select(entry =>
        {
            var entryResolved = true;
            var nameDependsOnCalculation = false;
            var dependsOnCalculation = false;
            string? Replace(string? template, bool isName = false)
            {
                return template is null ? null : System.Text.RegularExpressions.Regex.Replace(template, @"\{\{([a-z][a-z0-9-]*)\}\}", match =>
            {
                var value = occurrence.Element.SheetValues[match.Groups[1].Value];
                if (value.Kind == "text")
                {
                    return Escape(value.Value);
                }

                if (value.Kind == "element-name")
                {
                    return Escape(_pack.Elements[value.Value].Name);
                }

                dependsOnCalculation = true;
                if (isName)
                {
                    nameDependsOnCalculation = true;
                }
                var number = NumericExpression.Parse(value.Value).Evaluate(reference => Calculate(reference));
                if (number.HasValue)
                {
                    return number.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                presentationReady = false;
                entryResolved = false;
                return "Unavailable";
            });
            }

            var id = $"{occurrence.Path}/sheet/{entry.Id}";
            var name = Replace(entry.Name, isName: true)!;
            var description = Replace(entry.Description);
            var usage = Replace(entry.Usage);
            return new SheetEntry(name, description, usage, id)
            {
                Sources = [occurrence.Path],
                NameDependsOnCalculation = nameDependsOnCalculation,
                DependsOnCalculation = dependsOnCalculation,
                CalculationIssues = entryResolved ? [] :
                    [Reason("calculation.unresolved", "The reminder depends on an unresolved current calculation.",
                        new("entry", id, occurrence.Path))]
            };
        })).Concat(toolProficiencies.Select(proficiency => new SheetEntry(proficiency.Name,
            "Tool proficiency", null, $"{proficiency.Sources[0]}/tool-proficiency")
            { Sources = proficiency.Sources })).ToArray();
        var complete = inputIssue is null && abilities.All(ability => ability.Input.HasValue) && selections.All(selection =>
            selection.Answers.Count == selection.Count && selection.Answers.All(answer => selection.Options.Any(option => option.Id == answer)));
        var ready = statistics.All(statistic => statistic.Value.HasValue) && presentationReady
            && graph.RecursiveEdges.Count == 0 && graph.UnsupportedMechanics.Count == 0
            && graph.UnsupportedFeats.Count == 0;
        IReadOnlyList<int> inputOptions = facts.AbilityGeneration.Method switch
        {
            "standard-array" => _pack.Elements[Content.CharacterElementId].Property<StandardArrayProperty>()?.Values ?? [],
            "application-rolls" => facts.AbilityGeneration.Rolls.Select(roll => roll.Total).ToArray(),
            "point-buy" => Enumerable.Range(8, 8).ToArray(),
            "physical-dice" => Enumerable.Range(3, 16).ToArray(),
            _ => throw new InvalidOperationException("Unsupported ability generation method.")
        };
        var pointsSpent = facts.AbilityGeneration.Method == "point-buy" && inputIssue is null
            ? facts.Inputs.Values.Sum(AbilityGeneration.PointCost) : (int?)null;
        return new(Array.AsReadOnly(selections), Array.AsReadOnly(abilities), Array.AsReadOnly(statistics),
            attacks.AsReadOnly(), Array.AsReadOnly(entries), complete, ready, inputOptions, pointsSpent,
            [], [], [], [], [], [])
        {
            Occurrences = Array.AsReadOnly(occurrences.Select(occurrence => (occurrence.Path, occurrence.Element)).ToArray()),
            DecisionOrigins = new System.Collections.ObjectModel.ReadOnlyDictionary<string, BuildOccurrenceGraph.DecisionOrigin>(
                new Dictionary<string, BuildOccurrenceGraph.DecisionOrigin>(graph.DecisionOrigins, StringComparer.Ordinal)),
            OccurrenceKeys = graph.Keys.ToHashSet(),
            OccurrencePaths = new System.Collections.ObjectModel.ReadOnlyDictionary<string, OccurrenceKey>(
                new Dictionary<string, OccurrenceKey>(graph.OccurrenceKeys, StringComparer.Ordinal)),
            EdgeProvenances = new System.Collections.ObjectModel.ReadOnlyDictionary<OccurrenceKey, BuildOccurrenceGraph.EdgeKind?>(
                new Dictionary<OccurrenceKey, BuildOccurrenceGraph.EdgeKind?>(graph.EdgeProvenances)),
            OccurrenceIssues = Array.AsReadOnly(graph.RecursiveEdges.Select(edge =>
                Reason("occurrence.recursion", "An active content occurrence recursively reaches an ancestor.",
                    new("element", edge.ElementId, null),
                    RecursionDependencies(edge.RuleId, edge.Origin)))
                .Concat(graph.UnsupportedFeats.Select(item =>
                    Reason("feat.dependencies-unavailable", "This feat's required mechanics are not available.",
                        new("element", item.ElementId, item.Path))))
                .Concat(graph.UnsupportedMechanics.Select(item =>
                    Reason("mechanic.unsupported", "The authored Hit Point mechanic is not available for this occurrence.",
                        new("element", item.ElementId, item.Path)))).ToArray()),
            ToolProficiencies = Array.AsReadOnly(toolProficiencies),
            FeatAbilityContributions = Array.AsReadOnly(numericContributions.ToArray())
        };
    }

    private static IReadOnlyList<DiagnosticSubject> RecursionDependencies(string ruleId, OccurrenceKey origin)
    {
        var chain = new List<DiagnosticSubject>();
        for (var current = origin; current is not null; current = current.Parent)
        {
            if (current.Kind == OccurrenceKind.Root)
            {
                chain.Add(new("element", current.First, null));
            }

            else if (current.Kind is OccurrenceKind.Grant or OccurrenceKind.SelectionAnswer)
            {
                chain.Add(new("element", current.Second!, null));
                chain.Add(new("rule", current.First, null));
            }
        }
        chain.Reverse();
        chain.Add(new("rule", ruleId, null));
        return Array.AsReadOnly(chain.ToArray());
    }

    private static IReadOnlySet<string> RecursiveStatistics(BuildOccurrenceGraph graph)
    {
        var affected = new HashSet<string>(StringComparer.Ordinal);
        foreach (var edge in graph.RecursiveEdges)
        {
            OccurrenceKey? ancestor = edge.Origin;
            while (ancestor is not null && !(ancestor.Kind == OccurrenceKind.Root && ancestor.First == edge.ElementId
                || ancestor.Kind is OccurrenceKind.Grant or OccurrenceKind.SelectionAnswer && ancestor.Second == edge.ElementId))
            {
                ancestor = ancestor.Parent;
            }
            if (ancestor is null)
            {
                continue;
            }
            foreach (var item in graph.Occurrences)
            {
                OccurrenceKey? current = graph.OccurrenceKeys[item.Path];
                while (current is not null && current != ancestor)
                {
                    current = current.Parent;
                }
                if (current is null)
                {
                    continue;
                }
                foreach (var rule in item.Element.Rules.Where(rule => rule.Kind == "statistic"))
                {
                    affected.Add(rule.Target!);
                }
                if (item.Element.Property<AbilityProperty>() is { } ability)
                {
                    affected.Add($"{ability.Prefix}.score");
                    affected.Add($"{ability.Prefix}.modifier");
                }
                if (item.Element.Property<HitPointGainComponent>() is { } hitPoints)
                {
                    affected.Add(hitPoints.Target);
                }
            }
        }
        return affected;
    }

    private bool IsRepeatableTrainingFeat(ContentElement element)
    {
        return element.Property<FeatDefinitionProperty>()?.Repeat.Kind == "repeatable";
    }

    internal static ToolProficiency[] ProjectToolProficiencies(
        IEnumerable<(string Path, ContentElement Element, string? Decision)> occurrences)
    {
        return occurrences
            .Where(occurrence => occurrence.Element.Property<ToolProficiencyProperty>() is not null)
            .GroupBy(occurrence => occurrence.Element.Id, StringComparer.Ordinal)
            .Select(group => new ToolProficiency(group.Key, group.First().Element.Name,
                Array.AsReadOnly(group.Select(occurrence => occurrence.Path).Distinct(StringComparer.Ordinal).ToArray())))
            .ToArray();
    }

    internal bool CanApplyFeatMechanics(ContentElement element)
    {
        return HasImplementedFeat(element);
    }

    private List<(string Path, string ElementId)> ExcludeUnqualifiedNumericFeats(
        BuildOccurrenceGraph graph, BuildFacts facts)
    {
        var directGrants = new List<(string Path, string ElementId)>();
        if (!_ruleset.RequiresNumericFeatDecisions(Content))
        {
            return directGrants;
        }

        int? level = null;
        if (facts.AuthoredAdvancement is { } authored)
        {
            var active = authored.Entries.SingleOrDefault(entry => entry.Active);
            if (active is null)
            {
                level = facts.Choices.Values.SelectMany(answers => answers).Any(id =>
                    _pack.Elements.TryGetValue(id, out var item) && item.Type == "class") ? null : 0;
            }
            else if (graph.DecisionOrigins.TryGetValue(active.SelectionId, out var decision))
            {
                var owner = OccurrenceKey.Answer(decision.Owner, decision.LocalId, active.ClassElementId);
                var entry = OccurrenceKey.Entry(owner, active.EntryId.ToString("D"));
                if (graph.Keys.Contains(owner) && graph.Keys.Contains(entry))
                {
                    level = active.Level;
                }
            }
        }

        foreach (var occurrence in graph.Occurrences.ToArray())
        {
            if (!NumericFeatOwnerValidation.Supports(occurrence.Element)
                || !HasImplementedFeat(occurrence.Element)
                || occurrence.Element.Property<FeatDefinitionProperty>() is not { } feat
                || !graph.OccurrenceKeys.TryGetValue(occurrence.Path, out var key))
            {
                continue;
            }
            var evidence = key.Parent is null ? null : new FeatPrerequisiteEvaluator.DecisionEvidence(
                occurrence.Decision ?? occurrence.Path, occurrence.Element.Id, key.Parent, graph.Keys);
            var state = FeatPrerequisiteEvaluator.Evaluate(feat.Prerequisite, level,
                new Dictionary<string, int?>(), new Dictionary<string, bool?>(), evidence);
            if (state != FeatPrerequisiteEvaluator.State.Eligible)
            {
                graph.Excluded.Add(occurrence.Path);
                if (occurrence.Decision is null)
                {
                    directGrants.Add((occurrence.Path, occurrence.Element.Id));
                }
            }
        }
        return directGrants;
    }

    private IReadOnlyList<NumericFeatAbilityCalculation.Increase> CollectAuthoredNumericIncreases(
        BuildOccurrenceGraph graph, BuildFacts facts, HashSet<string> unresolvedAbilities)
    {
        if (!_ruleset.RequiresNumericFeatDecisions(Content) || facts.FeatAbilityDecisions is not { } saved)
        {
            return [];
        }
        var result = new List<NumericFeatAbilityCalculation.Increase>();
        foreach (var occurrence in graph.Occurrences)
        {
            if (!HasImplementedFeat(occurrence.Element)
                || occurrence.Element.Property<FeatDefinitionProperty>()?.AbilityIncrease is not { } numeric
                || !graph.OccurrenceKeys.TryGetValue(occurrence.Path, out var key))
            {
                continue;
            }
            var owner = graph.CaptureNumericOwner(key, Content.CharacterElementId);
            var decision = saved.Decisions.SingleOrDefault(item =>
                item.DecisionId == numeric.Id && NumericFeatDecisionFacts.SameOwner(item.Owner, owner));
            if (decision is null
                || decision.Increases.Any(increase => !numeric.AbilityIds.Contains(increase.AbilityId, StringComparer.Ordinal))
                || !numeric.Options.Any(option => option.Count == decision.Increases.Count
                    && decision.Increases.All(increase => increase.Amount == option.Amount)))
            {
                continue;
            }
            var order = NumericFeatDecisionIdentity.OrderKey(owner, numeric.Id);
            var source = NumericFeatDecisionIdentity.Id(owner, numeric.Id);
            var attainedLevel = NumericFeatAttainedLevel(key);
            result.AddRange(decision.Increases.Select(increase => new NumericFeatAbilityCalculation.Increase(
                attainedLevel, order, source, increase.AbilityId, increase.Amount, numeric.Maximum)));
        }
        var mixedMaximums = result.GroupBy(item => item.AbilityId, StringComparer.Ordinal)
            .Where(group => group.Select(item => item.Maximum).Distinct().Count() > 1)
            .Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        unresolvedAbilities.UnionWith(mixedMaximums);
        return result.Where(item => !mixedMaximums.Contains(item.AbilityId)).ToArray();
    }

    private int NumericFeatAttainedLevel(OccurrenceKey occurrence)
    {
        var level = 0;
        for (var edge = occurrence; edge.Parent is not null; edge = edge.Parent)
        {
            var owner = edge.Parent.Kind == OccurrenceKind.Entry ? edge.Parent.Parent : edge.Parent;
            var ownerId = owner?.Kind == OccurrenceKind.Root ? owner.First : owner?.Second;
            if (ownerId is null || !_pack.Elements.TryGetValue(ownerId, out var element))
            {
                continue;
            }
            var requirement = element.Rules.SingleOrDefault(rule => rule.Id == edge.First)?.Requirement;
            if (requirement is MinimumLevelRequirement minimum)
            {
                level = Math.Max(level, minimum.Requirement.Minimum);
            }
        }
        return level;
    }

    private bool HasImplementedFeat(ContentElement element)
    {
        // Numeric declarations are enabled only for the exact capability binding.
        // Prerequisites depending on abilities/features remain unavailable until the
        // cross-graph dependency evaluator is connected; never guess eligibility.
        if (_ruleset.RequiresNumericFeatDecisions(Content)
            && NumericFeatOwnerValidation.Supports(element)
            && element.Requirement is null
            && element.Property<FeatDefinitionProperty>() is
            {
                Prerequisite.Kind: "none" or "character-level",
                Repeat.Kind: "once" or "repeatable"
            })
        {
            return true;
        }
        // The author must attest completeness; presentation is not executable.
        // Only classify the bounded statistic-only shape with inert markers.
        // Proficiency choices need generic non-stacking across independent origins
        // before they can be classified as supported for arbitrary packs.
        return IsSupportedFightingStyle(element)
            || element.Property<FeatDefinitionProperty>() is { BenefitsComplete: true, AbilityIncrease: null, Effects.Count: 0 }
            && element.Properties.Count == 1 && element.CharacterOptions.Count == 0
            && element.Rules.Any(rule => rule.Kind == "statistic")
            && element.Rules.All(rule => rule.Kind == "statistic"
                || rule.Kind == "grant" && rule.Target is not null
                    && _pack.Elements.TryGetValue(rule.Target, out var target)
                    && target.Type == "feature" && target.Description is null && target.Entries.Count == 0
                    && target.SheetValues.Count == 0 && target.CharacterOptions.Count == 0
                    && target.Properties.Count == 0 && target.Rules.Count == 0);
    }

    private bool IsSupportedFightingStyle(ContentElement element)
    {
        if (element.Property<FeatDefinitionProperty>() is not
            {
                BenefitsComplete: true,
                Category: "fighting-style",
                Repeat.Kind: "once",
                AbilityIncrease: null,
                Prerequisite.Kind: "feature"
            } feat
            || element.Properties.Count != 1 || element.CharacterOptions.Count != 0)
        {
            return false;
        }

        if (feat.Effects.Count == 0)
        {
            return element.Rules is
            [
                {
                    Kind: "statistic", Target: "armor-class", Value: "1",
                    RequiresArmor: true, Requirement: null
                }
            ];
        }

        if (!_ruleset.SupportsWeaponAllocations(Content) || element.Rules.Count != 0 || feat.Effects.Count != 1)
        {
            return false;
        }

        return feat.Effects[0] is FeatDefinitionProperty.RangedWeaponAttackBonus
            or FeatDefinitionProperty.MeleeTwoHandDamageDieMinimum
            or FeatDefinitionProperty.LightWeaponExtraDamageAbilityModifier;
    }

    /// <summary>
    /// Reports whether this exact offered option has an implemented choice path.
    /// Eligibility is evaluated independently in the current build view.
    /// </summary>
    public bool IsChoiceImplemented(string selectionId, string optionId)
    {
        var element = Element(optionId);
        if (element.Property<FeatDefinitionProperty>() is not null && !HasImplementedFeat(element))
        {
            return false;
        }
        return element.Property<FeatDefinitionProperty>() is null || HasImplementedFeat(element);
    }

    /// <summary>
    /// Reads protected facts from the supported composition.
    /// </summary>
    public static BuildFacts Facts(ICharacterComposition composition)
    {
        if (composition is not CharacterComposition { Facts: { } facts })
        {
            throw new InvalidOperationException("This pinned Character does not support reference mechanics.");
        }

        return ValidatePersistedFacts(facts);
    }

    private static BuildFacts ValidatePersistedFacts(BuildFacts facts)
    {
        if (facts.Choices is null
            || facts.Choices.Any(pair => string.IsNullOrWhiteSpace(pair.Key)
                || pair.Value is null || pair.Value.Any(string.IsNullOrWhiteSpace))
            || facts.Inputs is null
            || facts.Inputs.Keys.Any(string.IsNullOrWhiteSpace)
            || facts.Receipts is null
            || facts.Receipts.Any(receipt => receipt is null
                || string.IsNullOrWhiteSpace(receipt.SelectionId)
                || string.IsNullOrWhiteSpace(receipt.OptionId)
                || receipt.Gold < 0
                || receipt.Items is null
                || receipt.Items.Any(item => item is null || string.IsNullOrWhiteSpace(item.Id)
                    || string.IsNullOrWhiteSpace(item.ElementId) || item.Quantity < 1))
            || facts.SourceIds?.Any(string.IsNullOrWhiteSpace) == true
            || facts.OptionOverrides is null
            || facts.OptionOverrides.Keys.Any(string.IsNullOrWhiteSpace)
            || facts.ArmorId is not null && string.IsNullOrWhiteSpace(facts.ArmorId)
            || facts.WeaponId is not null && string.IsNullOrWhiteSpace(facts.WeaponId)
            || facts.AbilityGeneration is null
            || facts.AbilityGeneration.Rolls is null)
        {
            throw new InvalidSavedBuildCompositionException("The saved D&D build composition is invalid.");
        }

        return facts;
    }

    private static ContentPack ValidatePack(ContentPack pack, CharacterContentBinding content)
    {
        if (pack.PackId != content.PackId || pack.Version != content.PackVersion)
        {
            throw new InvalidOperationException("The D&D mechanics pack does not match the exact Character content pin.");
        }

        pack.ValidateCharacterRoot(content.CharacterElementId);
        return pack;
    }

    private static CharacterComposition Compose(BuildFacts facts)
    {
        return new(new("awaiting-choices"), facts);
    }

    private static string Escape(string text)
    {
        return System.Text.RegularExpressions.Regex.Replace(text, @"([\\`*_{}\[\]()#+.!<>-])", @"\$1");
    }
}
