using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Abilities;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Direct reference-build policies and a rebuildable evaluation over player facts and typed JSON content.
/// </summary>
/// <param name="pack">The typed DND5E5 interpretation.</param>
/// <param name="content">The exact Character-owned content binding.</param>
public sealed class BuildRules(ContentPack pack, CharacterContentBinding content) : ICharacterAbilityGenerationRules
{
    private readonly ContentPack _pack = ValidatePack(pack, content);

    private readonly record struct AnswerIdentity(string DecisionId, string AnswerId);

    private sealed record QualificationRun(
        IReadOnlyDictionary<string, IReadOnlyList<string>> Choices,
        IReadOnlySet<AnswerIdentity> Cycles);

    private sealed record FeatQualificationContext(
        int? CharacterLevel,
        IReadOnlyDictionary<string, int?> Abilities,
        IReadOnlyDictionary<string, bool?> Features,
        IReadOnlyList<FighterFeatQualification.AcquiredFeat> OtherFeats);

    /// <summary>
    /// Reads the pinned, validated definition for a retained possession.
    /// </summary>
    public ContentElement Element(string id)
    {
        return _pack.Elements[id];
    }

    /// <summary>
    /// Evaluates an ordinary tool check. The caller supplies the applicable Ability and, if relevant,
    /// the skill; this does not infer a check from a tool's name or implement Expertise.
    /// </summary>
    internal ToolCheckResult EvaluateToolCheck(ICharacterComposition composition, string toolId,
        string abilityId, string? applicableSkillId = null)
    {
        if (!_pack.Elements.TryGetValue(toolId, out var tool)
            || tool.Property<ToolProficiencyProperty>() is null
            || !_pack.Elements.TryGetValue(abilityId, out var ability)
            || ability.Property<AbilityProperty>() is not { } abilityDefinition
            || (applicableSkillId is not null
                && (!_pack.Elements.TryGetValue(applicableSkillId, out var skill) || skill.Type != "skill")))
        {
            throw new ArgumentException("The check must reference pinned tool, Ability and applicable skill definitions.");
        }

        var view = View(composition);
        var toolSources = view.ToolProficiencies.SingleOrDefault(proficiency => proficiency.ElementId == toolId)?.Sources ?? [];
        var skillSources = applicableSkillId is null ? [] : view.Occurrences
            .Where(occurrence => occurrence.Element.Id == applicableSkillId)
            .Select(occurrence => occurrence.Path).Distinct(StringComparer.Ordinal).ToArray();
        var toolProficient = toolSources.Count > 0;
        var skillProficient = skillSources.Length > 0;
        var score = view.Abilities.SingleOrDefault(result => result.Id == abilityDefinition.Prefix);
        // Higher-level Ability and proficiency contributions have not yet been integrated into this snapshot.
        var activeEntries = Facts(composition).Advancement?.Entries.Where(entry => entry.Active).ToArray() ?? [];
        var advancementUnresolved = activeEntries.Length != 1 || activeEntries[0].ClassLevel != 1
            || !view.Occurrences.Any(occurrence => occurrence.Element.Id == activeEntries[0].ClassElementId
                && occurrence.Path == $"{activeEntries[0].GrantOccurrence}/{activeEntries[0].ClassElementId}");
        var modifier = !advancementUnresolved && score is { IsFallback: false } ? score.Modifier : null;
        var proficiency = view.Statistics.SingleOrDefault(statistic => statistic.Id == "proficiency-bonus")?.Value;
        int? bonus = modifier is null || ((toolProficient || skillProficient) && proficiency is null)
            ? null
            : modifier + (toolProficient || skillProficient ? proficiency : 0);
        return new(bonus, toolProficient, skillProficient, toolProficient && skillProficient,
            Array.AsReadOnly(toolSources.Concat(skillSources).ToArray()));
    }

    /// <inheritdoc />
    public string Id => "DND5E5";

    /// <inheritdoc />
    public string RulesetId => Id;

    /// <inheritdoc />
    public CharacterContentBinding Content => content;

    /// <inheritdoc />
    public bool RequiresCompositionReconciliation =>
        content.PackId == "srd-5.2.1-f05" && content.PackVersion == "1.3.0"
        && content.CharacterElementId == "srd521:character:default";

    /// <inheritdoc />
    public Type CompositionType => typeof(CharacterComposition);

    /// <inheritdoc />
    public ICharacterComposition Initialize(CharacterContentBinding content)
    {
        var defaults = new BuildFacts(BuildFacts.Empty.Choices, BuildFacts.Empty.Inputs, BuildFacts.Empty.Receipts,
            null, null, sourceIds: _pack.Sources.Keys.Order(StringComparer.Ordinal).ToArray(),
            advancement: F05FactVersion switch
            {
                1 => FighterAdvancementFacts.Empty,
                2 => FighterAdvancementFacts.EmptySuccessor,
                _ => null
            }, wieldIntents: content.PackVersion is "1.2.0" or "1.3.0" && content.PackId == "srd-5.2.1-f05" ? [] : null);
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
        ValidateAdvancementPin(facts);
        new Ruleset().Validate(Content, composition);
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

        if (facts.Advancement is { } advancement)
        {
            var classSelectionId = $"{Content.CharacterElementId}/class";
            if (F05FactVersion == 2 && facts.Choices.Keys.Any(key =>
                    key == $"{classSelectionId}/srd521:class:fighter/masteries"
                    || FighterChoiceIdentity.TryReadSelection(key, out _))
                || advancement.Entries.Any(entry => entry.ClassElementId != "srd521:class:fighter"
                    || entry.GrantOccurrence != classSelectionId
                    || entry.Order != 0
                    || !_pack.Elements.TryGetValue(entry.ClassElementId, out var element)
                    || element.Type != "class")
                || advancement.ClassChoices.Any(choice => choice.Answers.Any(answer => !_pack.Elements.ContainsKey(answer))))
            {
                throw new InvalidSavedBuildCompositionException("The saved D&D Fighter advancement references unavailable pinned content.");
            }

            AdvancementLifecycle().RevalidateClassChoices(advancement);
        }
    }

    /// <inheritdoc />
    public ICharacterComposition RecordChoice(ICharacterComposition composition, string selectionId, IReadOnlyList<string> answers)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Build.DND5E5.RecordChoice");
        var facts = Facts(composition);
        var current = View(composition);
        var selection = current.Selections.SingleOrDefault(candidate => candidate.Id == selectionId);
        // A migrated dormant decision has a durable tuple even when there is no
        // projected Selection (and an empty decision has no retained answer row).
        // Only clearing that exact authority is permitted without an offered decision.
        var dormantMasteryClear = selection is null && answers.Count == 0
            && IsMigratedAdvancement(facts.Advancement)
            && IsRootMasterySelection(facts, selectionId, includeInactive: true);
        if (selection is null && !dormantMasteryClear)
        {
            throw new ArgumentException("The Selection is unavailable.");
        }
        if (dormantMasteryClear)
        {
            Validate(composition);
        }
        if (F05FactVersion == 2 && FighterChoiceIdentity.TryReadSelection(selectionId, out _))
        {
            var rootMastery = IsRootMasterySelection(facts, selectionId, includeInactive: dormantMasteryClear);
            if (selection is not null && (answers.Count > selection.Count || answers.Distinct(StringComparer.Ordinal).Count() != answers.Count
                || answers.Any(answer => !selection.CandidateResults.Any(candidate =>
                    candidate.Element.Id == answer && candidate.Eligibility.State == EligibilityState.Eligible)
                    && !(rootMastery && selection.AnswerStatuses.Any(retained =>
                        retained.AnswerId == answer && retained.State == AnswerState.Active)))))
            {
                throw new ArgumentException("The Selection answers are invalid.");
            }

            if (answers.Any(answer => !IsImplementedNumericFeat(_pack.Elements[answer])
                && !IsImplementedClassFeat(_pack.Elements[answer])
                && !IsDeclaredSubclass(selectionId, answer)
                && !rootMastery))
            {
                throw new CharacterDependencyUnavailableException();
            }

            _ = FighterChoiceIdentity.TryReadSelection(selectionId, out var origin);
            var advancement = facts.Advancement!;
            var choices = advancement.ClassChoices.Where(choice =>
                choice.EntryId != origin!.EntryId.ToString("D") || choice.DecisionId != origin.DecisionId
                || !choice.GrantPath.SequenceEqual(origin.GrantPath, StringComparer.Ordinal)).ToList();
            if (answers.Count > 0 || rootMastery && advancement.Version == 5)
            {
                var retainedIndex = dormantMasteryClear ? advancement.ClassChoices.ToList().FindIndex(choice =>
                    choice.EntryId == origin!.EntryId.ToString("D") && choice.DecisionId == origin.DecisionId
                    && choice.GrantPath.SequenceEqual(origin.GrantPath, StringComparer.Ordinal)) : -1;
                choices.Insert(retainedIndex >= 0 ? retainedIndex : choices.Count,
                    new(origin!.EntryId.ToString("D"), origin.GrantPath, origin.DecisionId,
                        Array.AsReadOnly(answers.ToArray())));
            }
            var updated = advancement.With(classChoices: choices);
            return Compose(new(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, ResolveSourceIds(facts), updated, facts.WieldIntents));
        }
        // A missing Selection is allowed only by the class-authority branch above.
        if (selection is null)
        {
            throw new ArgumentException("The Selection is unavailable.");
        }
        // A replacement discards old answers not included in the requested answer set.
        var without = facts.Choices.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        without.Remove(selectionId);
        if (answers.Count > selection.Count || answers.Distinct(StringComparer.Ordinal).Count() != answers.Count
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
            if (F05FactVersion == 2 && !priorAnswers.Contains(answer, StringComparer.Ordinal)
                && candidate.Property<FeatDefinitionProperty>() is not null && !HasImplementedFeat(candidate))
            {
                throw new CharacterDependencyUnavailableException();
            }
        }

        without[selectionId] = answers;
        return Compose(new(without, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, ResolveSourceIds(facts), facts.Advancement, facts.WieldIntents));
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
            facts.Advancement, facts.WieldIntents));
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
            facts.AbilityGeneration, overrides, ResolveSourceIds(facts), facts.Advancement, facts.WieldIntents));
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
            facts.AbilityGeneration, facts.OptionOverrides, ResolveSourceIds(facts), facts.Advancement, facts.WieldIntents));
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
            facts.Advancement, facts.WieldIntents)));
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
            facts.AbilityGeneration, facts.OptionOverrides, ResolveSourceIds(facts), facts.Advancement, facts.WieldIntents));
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
        if (Content.PackId == "srd-5.2.1-f05" && Content.PackVersion is "1.2.0" or "1.3.0"
            && weaponId != facts.WeaponId)
        {
            throw new CharacterDependencyUnavailableException();
        }
        var items = facts.Receipts.SelectMany(receipt => receipt.Items).ToDictionary(item => item.Id, StringComparer.Ordinal);
        if (armorId is not null && (!items.TryGetValue(armorId, out var armor) || _pack.Elements[armor.ElementId].Property<ArmorProperty>() is null)
            || weaponId is not null && (!items.TryGetValue(weaponId, out var weapon)
                || _pack.Elements[weapon.ElementId].Property<WeaponProperty>() is null
                    && _pack.Elements[weapon.ElementId].Property<WeaponProfileProperty>() is null))
        {
            throw new ArgumentException("Equipment must refer to owned items with the appropriate equipment property.");
        }

        return Compose(new(facts.Choices, facts.Inputs, facts.Receipts, armorId, weaponId, facts.AbilityGeneration,
            facts.OptionOverrides, ResolveSourceIds(facts), facts.Advancement, facts.WieldIntents));
    }

    /// <summary>
    /// Evaluates accepted intent, independent candidate previews, retained answers and Ruleset-owned stages.
    /// </summary>
    public BuildView View(ICharacterComposition composition)
    {
        return ViewInternal(composition, includeClassChoices: true);
    }

    private BuildView ViewInternal(ICharacterComposition composition, bool includeClassChoices,
        bool includeClassFeatOccurrences = true)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Build.DND5E5.View");
        activity?.SetTag("build.include_class_choices", includeClassChoices);
        activity?.SetTag("build.include_class_feat_occurrences", includeClassFeatOccurrences);
        var storedFacts = Facts(composition);
        activity?.SetTag("build.choice_count", storedFacts.Choices.Count);
        activity?.SetTag("build.class_choice_count", storedFacts.Advancement?.ClassChoices.Count ?? 0);
        var sourceIds = ResolveSourceIds(storedFacts);
        var persistedFacts = WithFacts(storedFacts, sourceIds: sourceIds);
        IReadOnlyList<(string Path, ContentElement Element)> classFeats;
        using (CharactersInstrumentation.StartActivity("Character.Build.DND5E5.QualifyClassFeats"))
        {
            classFeats = includeClassFeatOccurrences ? QualifiedClassFeatOccurrences(persistedFacts) : [];
        }
        var facts = RootMasteryEvaluationFacts(persistedFacts);
        var cycleAnswers = new HashSet<AnswerIdentity>();
        var noChoices = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var activeChoices = facts.Choices;
        var answerCount = facts.Choices.Values.Sum(answers => (long)answers.Count);
        for (var resolution = 0L; resolution <= answerCount; resolution++)
        {
            activity?.SetTag("build.qualification_resolution_count", resolution + 1);
            var fromRecorded = SolveQualifications(facts, facts.Choices, cycleAnswers, classFeats);
            var fromIndependent = SolveQualifications(facts, noChoices, cycleAnswers, classFeats);
            var newlyCyclic = fromRecorded.Cycles.Concat(fromIndependent.Cycles)
                .Concat(SymmetricDifference(ChoiceIdentities(fromRecorded.Choices), ChoiceIdentities(fromIndependent.Choices)))
                .Where(answer => !cycleAnswers.Contains(answer))
                .ToHashSet();
            if (newlyCyclic.Count == 0)
            {
                activeChoices = fromRecorded.Choices;
                break;
            }

            cycleAnswers.UnionWith(newlyCyclic);
            activeChoices = WithoutAnswers(fromRecorded.Choices, cycleAnswers);
        }

        activeChoices = WithoutAnswers(activeChoices, cycleAnswers);
        var activeFacts = WithFacts(facts, choices: activeChoices);
        BuildView evaluation = EvaluateSnapshot(Compose(activeFacts), activeFacts, classFeatOverrides: classFeats);
        var projectedSelections = new List<Selection>();
        using (CharactersInstrumentation.StartActivity("Character.Build.DND5E5.ProjectSelections"))
        {
            foreach (var selection in evaluation.Selections)
            {
                var originalAnswers = facts.Choices.GetValueOrDefault(selection.Id) ?? [];
                var decisionPreview = EvaluateDecisionPreview((activeFacts, evaluation), selection.Id, classFeats);
                var ruleEligibility = EvaluateRequirement(selection.RuleRequirement, decisionPreview.View, decisionPreview.Facts,
                    new("selection", selection.Id, selection.OriginId));
                if (ruleEligibility.State != EligibilityState.Eligible)
                {
                    continue;
                }

                var replacingSelection = selection.Answers.Count >= selection.Count;
                var previewFacts = replacingSelection ? decisionPreview.Facts : activeFacts;
                var preview = replacingSelection ? decisionPreview.View : evaluation;
                var candidates = _pack.Elements.Values
                    .Where(candidate => ContentPack.Matches(selection.SelectionRule!, candidate)
                        && candidate.SourceId is not null
                        && sourceIds.Contains(candidate.SourceId, StringComparer.Ordinal))
                    .Select(candidate => new CandidateEvaluation(candidate,
                        EvaluateCandidate(candidate, selection, preview, previewFacts, ruleEligibility, includeAlreadyApplied: true)))
                    .ToArray();

                var statuses = ProjectAnswerStatuses(selection, originalAnswers, ruleEligibility,
                    (activeFacts, evaluation), decisionPreview, cycleAnswers, classFeats);
                var selectable = candidates.Where(candidate => candidate.Eligibility.State == EligibilityState.Eligible)
                    .Select(candidate => candidate.Element).ToArray();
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

        var classRetained = includeClassChoices && F05FactVersion == 2
            ? ProjectClassSelections(composition, persistedFacts, projectedSelections)
            : [];
        var retainedAnswers = Array.AsReadOnly(
            ProjectRetainedAnswers(facts, projectedSelections, cycleAnswers).Concat(classRetained).ToArray());
        var completionIssues = CompletionIssues(projectedSelections, evaluation.Abilities);
        if (includeClassChoices && F05FactVersion == 2 && facts.Advancement is { } classFacts)
        {
            var missingNumeric = AdvancementLifecycle().RevalidateClassChoices(classFacts)
                .Where(parent => parent.Choice.Answers.Count == 1
                    && IsContributingNumericFeat(persistedFacts, parent, parent.Choice.Answers[0]))
                .Where(parent => !classFacts.AbilityIncreases!.Any(child =>
                    child.EntryId == parent.Choice.EntryId && child.DecisionId == parent.Choice.DecisionId
                    && child.GrantPath.SequenceEqual(parent.Choice.GrantPath, StringComparer.Ordinal)
                    && child.FeatElementId == parent.Choice.Answers[0]))
                .Select(parent => Reason("decision.missing", "The feat's Ability increase is incomplete.",
                    new("selection", FighterChoiceIdentity.Selection(Guid.Parse(parent.Choice.EntryId),
                        parent.Choice.GrantPath, parent.Choice.DecisionId), null)));
            completionIssues = Array.AsReadOnly(completionIssues.Concat(missingNumeric).ToArray());
        }
        var readinessIssues = ReadinessIssues(evaluation);
        if (Content == new CharacterContentBinding("srd-5.2.1-f05", "1.3.0", "srd521:character:default")
            && _pack.RawPackSha256 == FighterMigrationBaseline.TargetPackDigest)
        {
            readinessIssues = Array.AsReadOnly(readinessIssues
                .Concat(FighterWeaponReadiness.Project(this, composition, evaluation))
                .Concat(MigrationReadinessIssues(persistedFacts, projectedSelections)).Distinct().ToArray());
        }
        if (F05FactVersion == 2)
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

        var classFeatEntries = projectedSelections.SelectMany(selection =>
        {
            if (!FighterChoiceIdentity.TryReadSelection(selection.Id, out var origin) || origin is null)
            {
                return Array.Empty<SheetEntry>();
            }

            return selection.AnswerStatuses.Where(answer => answer.State == AnswerState.Active
                    && _pack.Elements.TryGetValue(answer.AnswerId, out var element)
                    && (IsImplementedClassFeat(element) && !IsClassFeatOccurrence(element)
                        || IsImplementedNumericFeat(element)))
                .SelectMany(answer =>
                {
                    var element = _pack.Elements[answer.AnswerId];
                    var source = FighterChoiceIdentity.Answer(origin.EntryId, origin.GrantPath,
                        origin.DecisionId, answer.AnswerId);
                    return element.Entries.Select(entry => entry with
                    {
                        Id = $"{source}/sheet/{entry.Id}",
                        Sources = [source]
                    });
                }).ToArray();
        }).ToArray();
        activity?.SetTag("build.selection_count", projectedSelections.Count);
        activity?.SetTag("build.occurrence_count", evaluation.Occurrences.Count);
        return evaluation with
        {
            Selections = Array.AsReadOnly(projectedSelections.ToArray()),
            Entries = Array.AsReadOnly(evaluation.Entries.Concat(classFeatEntries).ToArray()),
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

    private bool IsImplementedTruesight(ContentElement element)
    {
        if (Content.PackId != "srd-5.2.1-f05" || Content.PackVersion != "1.3.0"
            || Content.CharacterElementId != "srd521:character:default"
            || element.Id != "srd521:epic-boon:truesight" || element.Rules.Count != 0
            || element.Property<FeatDefinitionProperty>() is not
            {
                Category: "epic-boon", Repeat.Kind: "once",
                Prerequisite: { Kind: "character-level", Minimum: 19 },
                AbilityIncrease: { Id: "ability-increase", Maximum: 30, Options: [{ Count: 1, Amount: 1 }] } ability,
                Effects: [FeatDefinitionProperty.Sense { Id: "truesight", Name: "truesight", RangeFeet: 60 }]
            })
        {
            return false;
        }

        return ability.AbilityIds.SequenceEqual(
            ["srd521:ability:strength", "srd521:ability:dexterity", "srd521:ability:constitution",
             "srd521:ability:intelligence", "srd521:ability:wisdom", "srd521:ability:charisma"],
            StringComparer.Ordinal);
    }

    internal IReadOnlyList<FeatSense> FeatSenses(BuildFacts facts, BuildView view)
    {
        const string featId = "srd521:epic-boon:truesight";
        if (!IsSuccessorAdvancement(facts.Advancement) || facts.Advancement is not { } advancement
            || !_pack.Elements.TryGetValue(featId, out var feat) || !IsImplementedTruesight(feat))
        {
            return [];
        }

        var choices = AdvancementLifecycle().RevalidateClassChoices(advancement);
        var live = choices.Where(item => item.State == FighterAdvancementLifecycle.ClassChoiceState.Unverified
            && item.Choice.Answers.Contains(featId, StringComparer.Ordinal)).ToArray();
        // A once-only duplicate has no winner, even if one occurrence is otherwise eligible.
        if (live.Length != 1 || facts.Choices.Values.Any(answers => answers.Contains(featId, StringComparer.Ordinal)))
        {
            return [];
        }
        var parent = live[0];
        if (parent.Capacity is not { DeclaredCount: 1, RecordedCount: 1, ExcessCount: 0 }
            || parent.Choice.DecisionId != "advancement" || parent.Choice.Answers.Count != 1)
        {
            return [];
        }
        var entryId = Guid.Parse(parent.Choice.EntryId);
        var selectionId = FighterChoiceIdentity.Selection(entryId, parent.Choice.GrantPath, parent.Choice.DecisionId);
        var selection = view.Selections.SingleOrDefault(item => item.Id == selectionId);
        var candidate = selection?.CandidateResults.SingleOrDefault(item => item.Element.Id == featId);
        if (selection is null || candidate is null || candidate.Eligibility.State == EligibilityState.Unmet)
        {
            return [];
        }
        var source = FighterChoiceIdentity.Answer(entryId, parent.Choice.GrantPath, parent.Choice.DecisionId, featId);
        if (candidate.Eligibility.State == EligibilityState.Eligible
            && selection.AnswerStatuses.Any(answer => answer.AnswerId == featId && answer.State == AnswerState.Active))
        {
            return [new("truesight", "truesight", 60, source, [])];
        }
        if (candidate.Eligibility.State == EligibilityState.Unresolved && candidate.Eligibility.Reasons.Count > 0)
        {
            return [new("truesight", "truesight", null, source, candidate.Eligibility.Reasons)];
        }
        return [];
    }
    private BuildView EvaluateSnapshot(ICharacterComposition composition, BuildFacts facts,
        bool includeClassFeatOccurrences = true,
        IReadOnlyList<(string Path, ContentElement Element)>? classFeatOverrides = null)
    {
        var classFeats = classFeatOverrides ?? (includeClassFeatOccurrences ? QualifiedClassFeatOccurrences(facts) : []);
        var baseline = EvaluateCore(composition, facts, classFeats: classFeats);
        var disabledRules = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (path, element) in baseline.Occurrences)
        {
            foreach (var rule in element.Rules.Where(rule => rule.Kind == "grant" && rule.Requirement is not null))
            {
                var rulePath = $"{path}/{rule.Id}";
                var preview = EvaluateCore(composition, facts, new HashSet<string>([rulePath], StringComparer.Ordinal), classFeats);
                var result = EvaluateRequirement(rule.Requirement, preview, facts,
                    new("occurrence", element.Id, path));
                if (result.State != EligibilityState.Eligible)
                {
                    disabledRules.Add(rulePath);
                }
            }
        }

        return disabledRules.Count == 0 ? baseline : EvaluateCore(composition, facts, disabledRules, classFeats);
    }

    // Class parents are qualified against a candidate-excluding snapshot that does not
    // apply class feat occurrences. Never bootstrap a feat from its own benefits.
    private IReadOnlyList<(string Path, ContentElement Element)> QualifiedClassFeatOccurrences(BuildFacts facts)
    {
        if (Content.PackVersion is not ("1.2.0" or "1.3.0")
            || !IsSuccessorAdvancement(facts.Advancement)
            || facts.Advancement is not { } advancement)
        {
            return [];
        }

        var lifecycle = AdvancementLifecycle();
        var result = new List<(string, ContentElement)>();
        foreach (var parent in lifecycle.RevalidateClassChoices(advancement))
        {
            if (parent.Choice.Answers is not { Count: 1 } answers
                || !_pack.Elements.TryGetValue(answers[0], out var element)
                || !IsClassFeatOccurrence(element)
                || !IsQualifiedClassFeatParent(facts, parent, element.Id)
                || element.SourceId is null || !ResolveSourceIds(facts).Contains(element.SourceId, StringComparer.Ordinal))
            {
                continue;
            }

            var selection = FighterChoiceIdentity.Selection(Guid.Parse(parent.Choice.EntryId),
                parent.Choice.GrantPath, parent.Choice.DecisionId);
            var opportunity = lifecycle.ProjectClassOpportunities(advancement)
                .SingleOrDefault(item => item.SelectionId == selection);
            if (opportunity?.FeatCategoryScope is not ("any" or "fighting-style"))
            {
                continue;
            }
            var previewAdvancement = advancement.With(
                classChoices: advancement.ClassChoices.Where(choice => !ReferenceEquals(choice, parent.Choice)).ToArray());
            var previewFacts = new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts,
                facts.ArmorId, facts.WeaponId, facts.AbilityGeneration, facts.OptionOverrides,
                facts.SourceIds, previewAdvancement, facts.WieldIntents);
            // This exact Skilled declaration has no prerequisite and is repeatable; unlike
            // once-only feats, its qualification cannot depend on other feat occurrences.
            var preview = element.Id == "srd521:origin-feat:skilled"
                ? EvaluateSnapshot(Compose(previewFacts), previewFacts, includeClassFeatOccurrences: false)
                : ViewInternal(Compose(previewFacts), includeClassChoices: false, includeClassFeatOccurrences: false);
            var entry = advancement.Entries.SingleOrDefault(item => item.Active && item.EntryId == parent.Choice.EntryId);
            if (entry is null || !preview.Occurrences.Any(occurrence =>
                    occurrence.Path == $"{entry.GrantOccurrence}/{entry.ClassElementId}"
                    && occurrence.Element.Id == entry.ClassElementId))
            {
                continue;
            }
            var qualification = QualifySuccessorFeatCandidate(element, element.Property<FeatDefinitionProperty>()!,
                opportunity.FeatCategoryScope, preview, previewFacts);
            if (qualification.State == FeatPrerequisiteEvaluator.State.Eligible)
            {
                result.Add((FighterChoiceIdentity.Answer(Guid.Parse(parent.Choice.EntryId),
                    parent.Choice.GrantPath, parent.Choice.DecisionId, element.Id), element));
            }
        }
        return result.AsReadOnly();
    }

    private QualificationRun SolveQualifications(BuildFacts facts,
        IReadOnlyDictionary<string, IReadOnlyList<string>> initialChoices,
        IReadOnlySet<AnswerIdentity> cycleAnswers, IReadOnlyList<(string Path, ContentElement Element)> classFeats)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Build.DND5E5.SolveQualifications");
        var choices = WithoutAnswers(initialChoices, cycleAnswers);
        var answerCount = facts.Choices.Values.Sum(answers => (long)answers.Count);
        var history = new List<IReadOnlyDictionary<string, IReadOnlyList<string>>>();

        for (var pass = 0L; pass <= answerCount; pass++)
        {
            activity?.SetTag("build.qualification_pass_count", pass + 1);
            history.Add(choices);
            var activeFacts = WithFacts(facts, choices: choices);
            var evaluation = EvaluateSnapshot(Compose(activeFacts), activeFacts, classFeatOverrides: classFeats);
            var nextChoices = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            foreach (var selection in evaluation.Selections)
            {
                var storedAnswers = facts.Choices.GetValueOrDefault(selection.Id) ?? [];
                if (storedAnswers.Count == 0 || storedAnswers.Count > selection.Count)
                {
                    continue;
                }

                var decisionPreview = EvaluateDecisionPreview((activeFacts, evaluation), selection.Id, classFeats);
                var ruleEligibility = EvaluateRequirement(selection.RuleRequirement, decisionPreview.View, decisionPreview.Facts,
                    new("selection", selection.Id, selection.OriginId));
                if (ruleEligibility.State != EligibilityState.Eligible)
                {
                    continue;
                }

                var accepted = new List<string>();
                foreach (var answerId in storedAnswers)
                {
                    if (cycleAnswers.Contains(new(selection.Id, answerId)))
                    {
                        continue;
                    }

                    var option = _pack.Elements.GetValueOrDefault(answerId);
                    if (option is null || !ContentPack.Matches(selection.SelectionRule!, option)
                        || accepted.Contains(answerId, StringComparer.Ordinal))
                    {
                        continue;
                    }

                    var answerPreview = EvaluateAnswerPreview((activeFacts, evaluation), decisionPreview,
                        selection.Id, answerId, classFeats);
                    var candidateEligibility = EvaluateCandidate(option, selection, answerPreview.View, answerPreview.Facts,
                        ruleEligibility, includeAlreadyApplied: true);
                    if (candidateEligibility.State == EligibilityState.Eligible
                        && (F05FactVersion != 2 || option.Property<FeatDefinitionProperty>() is null
                            || HasImplementedFeat(option)))
                    {
                        accepted.Add(answerId);
                    }
                }

                if (accepted.Count > 0)
                {
                    nextChoices[selection.Id] = Array.AsReadOnly(accepted.ToArray());
                }
            }

            if (ChoicesEqual(choices, nextChoices))
            {
                return new(nextChoices, new HashSet<AnswerIdentity>());
            }

            var repeatedAt = history.FindIndex(previous => ChoicesEqual(previous, nextChoices));
            if (repeatedAt >= 0)
            {
                var cycleStates = history.Skip(repeatedAt).Append(nextChoices);
                return new(nextChoices, ChangingAnswers(cycleStates));
            }

            choices = nextChoices;
        }

        var unresolved = ChangingAnswers(history.Append(choices));
        return new(choices, unresolved);
    }

    private static HashSet<AnswerIdentity> ChangingAnswers(
        IEnumerable<IReadOnlyDictionary<string, IReadOnlyList<string>>> states)
    {
        var snapshots = states.ToArray();
        if (snapshots.Length < 2)
        {
            return [];
        }

        var identities = snapshots.Select(ChoiceIdentities).ToArray();
        return identities.SelectMany(state => state).Distinct()
            .Where(answer => identities.Any(state => state.Contains(answer))
                && identities.Any(state => !state.Contains(answer)))
            .ToHashSet();
    }

    private static HashSet<AnswerIdentity> ChoiceIdentities(
        IReadOnlyDictionary<string, IReadOnlyList<string>> choices)
    {
        return choices.SelectMany(pair => pair.Value.Select(answer => new AnswerIdentity(pair.Key, answer))).ToHashSet();
    }

    private static HashSet<AnswerIdentity> SymmetricDifference(
        IReadOnlySet<AnswerIdentity> left, IReadOnlySet<AnswerIdentity> right)
    {
        var result = left.ToHashSet();
        result.SymmetricExceptWith(right);
        return result;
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
        if (ruleEligibility.State != EligibilityState.Eligible)
        {
            return ruleEligibility;
        }

        var sourceIds = ResolveSourceIds(facts);
        if (candidate.SourceId is null || !sourceIds.Contains(candidate.SourceId, StringComparer.Ordinal))
        {
            var sourceId = candidate.SourceId ?? "unknown";
            return Result(EligibilityState.Unmet, Reason("candidate.source-excluded",
                "The candidate's Source is not selected for optional choices.",
                new("source", sourceId, null)));
        }

        var existing = preview.Occurrences.FirstOrDefault(occurrence => occurrence.Element.Id == candidate.Id
            && !(F05FactVersion == 2 && candidate.Type == "skill"
                && (selection.SelectionRule?.IsProficiencyChoice == true || IsProficiencyChoiceOccurrence(occurrence.Path))));
        if (includeAlreadyApplied && candidate.Property<ToolProficiencyProperty>() is null
            && !IsRepeatableTrainingFeat(candidate)
            && !(F05FactVersion == 2 && candidate.Property<FeatDefinitionProperty>() is not null)
            && existing.Element is not null)
        {
            return Result(EligibilityState.Unmet, Reason("candidate.already-applied",
                "The candidate is already applied through another origin.",
                new("element", candidate.Id, existing.Path)));
        }

        var requirement = EvaluateRequirement(candidate.Requirement, preview, facts,
            new("element", candidate.Id, null));
        if (requirement.State != EligibilityState.Eligible
            || F05FactVersion != 2 || candidate.Property<FeatDefinitionProperty>() is not { } feat)
        {
            return requirement;
        }

        return QualifySuccessorFeat(candidate, feat, preview, facts);
    }

    private EligibilityResult QualifySuccessorFeat(ContentElement candidate, FeatDefinitionProperty feat,
        BuildView preview, BuildFacts facts)
    {
        var qualification = QualifySuccessorFeatCandidate(candidate, feat, "any", preview, facts);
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

    private FighterFeatQualification.Result QualifySuccessorFeatCandidate(
        ContentElement candidate, FeatDefinitionProperty feat, string categoryScope,
        BuildView preview, BuildFacts facts)
    {
        return QualifySuccessorFeatCandidate(candidate, feat, categoryScope,
            CreateFeatQualificationContext(preview, facts));
    }

    private static FighterFeatQualification.Result QualifySuccessorFeatCandidate(
        ContentElement candidate, FeatDefinitionProperty feat, string categoryScope,
        FeatQualificationContext context)
    {
        return FighterFeatQualification.Evaluate(candidate.Id, feat, categoryScope, context.CharacterLevel,
            context.Abilities, context.Features, context.OtherFeats);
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
            .Select(occurrence => new FighterFeatQualification.AcquiredFeat(occurrence.Element.Id, true)).ToList();
        if (facts.Advancement is { } advancement)
        {
            foreach (var choice in AdvancementLifecycle().RevalidateClassChoices(advancement)
                         .Where(choice => choice.State == FighterAdvancementLifecycle.ClassChoiceState.Unverified))
            {
                foreach (var answer in choice.Choice.Answers)
                {
                    if (!_pack.Elements.TryGetValue(answer, out var element)
                        || element.Property<FeatDefinitionProperty>() is not { } selected)
                    {
                        continue;
                    }

                    var verified = IsContributingNumericFeat(facts, choice, answer);
                    otherFeats.Add(new(answer, verified ? true : null));
                    if (verified)
                    {
                        continue;
                    }
                    foreach (var ability in selected.AbilityIncrease?.AbilityIds ?? [])
                    {
                        abilities[ability] = null;
                    }
                }
            }
        }

        return new(characterLevel, abilities, features, otherFeats);
    }

    internal int? CharacterLevel(BuildFacts facts, BuildView view)
    {
        var context = CharacterClassLevelContext.Resolve(facts, _pack, $"{Content.CharacterElementId}/class");
        var entry = context?.Advancement.Entries.Single(entry => entry.Active);
        return entry is not null && view.Occurrences.Any(occurrence => occurrence.Element.Id == entry.ClassElementId
            && occurrence.Path == $"{entry.GrantOccurrence}/{entry.ClassElementId}")
                ? context!.CharacterLevel : null;
    }

    internal bool HasUnverifiedClassChoices(ICharacterComposition composition, BuildView view)
    {
        var facts = Facts(composition);
        return AdvancementLifecycle().RevalidateClassChoices(facts.Advancement!)
            .Where(item => item.State == FighterAdvancementLifecycle.ClassChoiceState.Unverified
                && FighterAdvancementReferenceValidator.RootMasteryRule(_pack, item.Choice) is null)
            .Any(item =>
            {
                var selectionId = FighterChoiceIdentity.Selection(Guid.Parse(item.Choice.EntryId),
                    item.Choice.GrantPath, item.Choice.DecisionId);
                var selection = view.Selections.SingleOrDefault(value => value.Id == selectionId);
                return item.Capacity is not { DeclaredCount: 1, RecordedCount: 1, ExcessCount: 0 }
                    || item.Choice.Answers.Count != 1
                    || selection?.AnswerStatuses.SingleOrDefault(answer => answer.AnswerId == item.Choice.Answers[0])?.State
                        != AnswerState.Active;
            });
    }

    // Level-only feats cannot qualify themselves through their numeric children.
    // Grappler is evaluated against an occurrence-excluding preview instead.
    internal bool IsContributingNumericFeat(BuildFacts facts, FighterAdvancementLifecycle.ClassChoiceProjection parent, string featId)
    {
        if (F05FactVersion != 2 || parent.State != FighterAdvancementLifecycle.ClassChoiceState.Unverified
            || parent.Capacity is not { DeclaredCount: 1, RecordedCount: 1, ExcessCount: 0 }
            || parent.Choice.DecisionId != "advancement" || parent.Choice.Answers.Count != 1
            || parent.Choice.Answers[0] != featId || !_pack.Elements.TryGetValue(featId, out var element)
            || !IsImplementedNumericFeat(element) || element.SourceId is null
            || !ResolveSourceIds(facts).Contains(element.SourceId, StringComparer.Ordinal))
        {
            return false;
        }

        var entry = facts.Advancement!.Entries.SingleOrDefault(item => item.Active
            && item.EntryId == parent.Choice.EntryId);
        var classSelection = $"{Content.CharacterElementId}/class";
        if (entry is null || !facts.Choices.TryGetValue(classSelection, out var classes)
            || classes.Count != 1 || classes[0] != entry.ClassElementId)
        {
            return false;
        }

        var feat = element.Property<FeatDefinitionProperty>()!;
        if (feat.Repeat.Kind == "once")
        {
            var duplicate = AdvancementLifecycle().RevalidateClassChoices(facts.Advancement!)
                .Any(other => other.State == FighterAdvancementLifecycle.ClassChoiceState.Unverified
                    && (other.Choice.EntryId != parent.Choice.EntryId
                        || other.Choice.DecisionId != parent.Choice.DecisionId
                        || !other.Choice.GrantPath.SequenceEqual(parent.Choice.GrantPath, StringComparer.Ordinal))
                    && other.Choice.Answers.Contains(featId, StringComparer.Ordinal));
            if (duplicate || facts.Choices.Values.Any(answers => answers.Contains(featId, StringComparer.Ordinal)))
            {
                return false;
            }
        }

        if (featId == "srd521:general-feat:grappler")
        {
            var selection = FighterChoiceIdentity.Selection(Guid.Parse(parent.Choice.EntryId),
                parent.Choice.GrantPath, parent.Choice.DecisionId);
            return QualifyClassAdvancementCandidate(Compose(facts), selection, featId)
                is { State: FeatPrerequisiteEvaluator.State.Eligible, Reasons.Count: 0 };
        }

        var context = CharacterClassLevelContext.Resolve(facts, _pack, classSelection);
        var prerequisite = feat.Prerequisite;
        return FeatPrerequisiteEvaluator.Evaluate(prerequisite, context?.CharacterLevel,
            new Dictionary<string, int?>(), new Dictionary<string, bool?>()) == FeatPrerequisiteEvaluator.State.Eligible;
    }

    private bool IsImplementedNumericFeat(ContentElement element)
    {
        return element.Id == "srd521:general-feat:ability-score-improvement"
                && element.Rules.Count == 0
                && element.Property<FeatDefinitionProperty>() is
                {
                    Category: "general", Repeat.Kind: "repeatable",
                    Prerequisite.Kind: "character-level", AbilityIncrease.Maximum: 20,
                    Effects.Count: 0
                }
            || Content.PackId == "srd-5.2.1-f05" && Content.PackVersion == "1.3.0"
                && element.Id == "srd521:general-feat:grappler" && element.Rules.Count == 0
                && element.Property<FeatDefinitionProperty>() is
                {
                    Category: "general", Repeat.Kind: "once", Prerequisite.Kind: "all",
                    AbilityIncrease: { Maximum: 20, Options: [{ Count: 1, Amount: 1 }] },
                    Effects.Count: 0
                }
            || Content.PackId == "srd-5.2.1-f05" && Content.PackVersion == "1.3.0"
                && element.Id is ("srd521:epic-boon:combat-prowess" or "srd521:epic-boon:dimensional-travel"
                    or "srd521:epic-boon:fate" or "srd521:epic-boon:irresistible-offense"
                    or "srd521:epic-boon:night-spirit")
                && element.Rules.Count == 0
                && element.Property<FeatDefinitionProperty>() is
                {
                    Category: "epic-boon", Repeat.Kind: "once",
                    Prerequisite: { Kind: "character-level", Minimum: 19 },
                    AbilityIncrease: { Maximum: 30, Options: [{ Count: 1, Amount: 1 }] },
                    Effects.Count: 0
                }
            || IsImplementedTruesight(element);
    }

    internal FighterAdvancementLifecycle.ClassChoiceProjection? QualifiedNumericFeatParent(
        ICharacterComposition composition, string selectionId, string featId)
    {
        var facts = Facts(composition);
        if (!IsSuccessorAdvancement(facts.Advancement) || facts.Advancement is not { } advancement
            || !FighterChoiceIdentity.TryReadSelection(selectionId, out var origin) || origin is null)
        {
            return null;
        }

        var parent = AdvancementLifecycle().RevalidateClassChoices(advancement).SingleOrDefault(item =>
            item.Choice.EntryId == origin.EntryId.ToString("D") && item.Choice.DecisionId == origin.DecisionId
            && item.Choice.GrantPath.SequenceEqual(origin.GrantPath, StringComparer.Ordinal));
        if (parent is null || !IsContributingNumericFeat(facts, parent, featId))
        {
            return null;
        }

        var qualification = QualifyClassAdvancementCandidate(composition, selectionId, featId);
        return qualification is { State: FeatPrerequisiteEvaluator.State.Eligible, Reasons.Count: 0 }
            ? parent with
            {
                State = FighterAdvancementLifecycle.ClassChoiceState.Active,
                Reasons = [],
                ContributingAnswerIds = [featId]
            }
            : null;
    }

    // Qualifies an actual active advancement opportunity against a preview without the
    // candidate or the old answer at that occurrence. This does not claim implementation
    // support, promote a retained parent to contributing, or perform a write.
    internal FighterFeatQualification.Result? QualifyClassAdvancementCandidate(
        ICharacterComposition composition, string selectionId, string candidateId)
    {
        return QualifyClassAdvancementCandidate(composition, selectionId, candidateId, null);
    }

    private FighterFeatQualification.Result? QualifyClassAdvancementCandidate(
        ICharacterComposition composition, string selectionId, string candidateId,
        Dictionary<string, FeatQualificationContext>? previews)
    {
        ArgumentNullException.ThrowIfNull(composition);
        ArgumentException.ThrowIfNullOrWhiteSpace(selectionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(candidateId);
        var facts = Facts(composition);
        if (!IsSuccessorAdvancement(facts.Advancement) || facts.Advancement is not { } advancement
            || !FighterChoiceIdentity.TryReadSelection(selectionId, out var origin) || origin is null
            || !_pack.Elements.TryGetValue(candidateId, out var candidate)
            || candidate.Property<FeatDefinitionProperty>() is not { } feat
            || candidate.SourceId is null || !ResolveSourceIds(facts).Contains(candidate.SourceId, StringComparer.Ordinal))
        {
            return null;
        }

        var lifecycle = AdvancementLifecycle();
        var opportunity = lifecycle.ProjectClassOpportunities(advancement)
            .SingleOrDefault(item => item.SelectionId == selectionId
                && item.FeatCategoryScope is "any" or "fighting-style");
        var entry = advancement.Entries.SingleOrDefault(item => item.Active
            && item.EntryId == origin.EntryId.ToString("D"));
        var proposed = new FighterAdvancementFacts.ClassChoice(origin.EntryId.ToString("D"),
            origin.GrantPath, origin.DecisionId, [candidateId]);
        if (opportunity is null || entry is null
            || !FighterAdvancementReferenceValidator.IsChoiceReferenceSupported(_pack,
                _pack.Elements[entry.ClassElementId].Property<FighterAdvancementProperty>()!, proposed))
        {
            return null;
        }
        if (opportunity.ParentRequiringQualification is { } parentId)
        {
            var parent = lifecycle.RevalidateClassChoices(advancement).SingleOrDefault(item =>
                FighterChoiceIdentity.Selection(Guid.Parse(item.Choice.EntryId), item.Choice.GrantPath,
                    item.Choice.DecisionId) == parentId);
            if (parent?.Choice.Answers is not { Count: 1 } answers
                || !IsQualifiedSubclassParent(facts, parent, answers[0]))
            {
                return null;
            }
        }

        if (previews is null || !previews.TryGetValue(selectionId, out var cached))
        {
            var previewAdvancement = advancement.With(
                classChoices: advancement.ClassChoices.Where(choice => choice.EntryId != proposed.EntryId
                    || choice.DecisionId != proposed.DecisionId
                    || !choice.GrantPath.SequenceEqual(proposed.GrantPath, StringComparer.Ordinal)).ToArray());
            var previewFacts = new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts,
                facts.ArmorId, facts.WeaponId, facts.AbilityGeneration, facts.OptionOverrides,
                facts.SourceIds, previewAdvancement, facts.WieldIntents);
            var preview = ViewInternal(Compose(previewFacts), includeClassChoices: false, includeClassFeatOccurrences: false);
            cached = CreateFeatQualificationContext(preview, previewFacts);
            previews?.Add(selectionId, cached);
        }
        return QualifySuccessorFeatCandidate(candidate, feat, opportunity.FeatCategoryScope!, cached);
    }

    private EligibilityResult EvaluateRequirement(RequirementDeclaration? requirement, BuildView view,
        BuildFacts facts, DiagnosticSubject subject)
    {
        switch (requirement)
        {
            case null:
                return EligibilityResult.Eligible;
            case AbilityInputRequirement ability:
                if (!facts.Inputs.TryGetValue(ability.AbilityPrefix, out var input))
                {
                    return Result(EligibilityState.Unresolved, Reason("requirement.input-missing",
                        "The required explicit ability input has not been assigned.",
                        new("ability-input", ability.AbilityPrefix, null)));
                }

                return input >= ability.AtLeast
                    ? EligibilityResult.Eligible
                    : Result(EligibilityState.Unmet, Reason("requirement.unmet",
                        $"The required ability input is at least {ability.AtLeast}.", subject,
                        [new("ability-input", ability.AbilityPrefix, null)]));
            case StatisticValueRequirement statistic:
                var result = view.Statistics.SingleOrDefault(value => value.Id == statistic.StatisticId);
                if (result?.Value is null)
                {
                    var cycle = result?.CalculationIssues.FirstOrDefault(issue => issue.Code == "calculation.cycle");
                    var dependencies = cycle?.Dependencies ?? [new("statistic", statistic.StatisticId, null)];
                    var code = cycle is null ? "requirement.dependency-unresolved" : "requirement.cycle";
                    return Result(EligibilityState.Unresolved, Reason(code,
                        "A required statistic dependency is unresolved.", subject, dependencies));
                }

                return result.Value.Value >= statistic.AtLeast
                    ? EligibilityResult.Eligible
                    : Result(EligibilityState.Unmet, Reason("requirement.unmet",
                        $"The required statistic is at least {statistic.AtLeast}.", subject,
                        [new("statistic", statistic.StatisticId, null)]));
            default:
                throw new InvalidOperationException("The typed Requirement is not supported by this Ruleset.");
        }
    }

    private IReadOnlyList<RecordedAnswer> ProjectAnswerStatuses(Selection selection,
        IReadOnlyList<string> answers, EligibilityResult decisionEligibility,
        (BuildFacts Facts, BuildView View) active, (BuildFacts Facts, BuildView View) decisionPreview,
        IReadOnlySet<AnswerIdentity> cycleAnswers, IReadOnlyList<(string Path, ContentElement Element)> classFeats)
    {
        var result = new List<RecordedAnswer>(answers.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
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
                var answerPreview = EvaluateAnswerPreview(active, decisionPreview, selection.Id, answerId, classFeats);
                var eligibility = EvaluateCandidate(definition, selection, answerPreview.View, answerPreview.Facts,
                    decisionEligibility, includeAlreadyApplied: true);
                if (eligibility.State != EligibilityState.Eligible)
                {
                    result.Add(new(selection.Id, answerId, AnswerState.Invalid, eligibility.Reasons));
                }
                else if (F05FactVersion == 2 && definition.Property<FeatDefinitionProperty>() is not null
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

    private IReadOnlyList<RecordedAnswer> ProjectClassSelections(
        ICharacterComposition composition, BuildFacts facts, List<Selection> selections)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Build.DND5E5.ProjectClassSelections");
        if (!IsSuccessorAdvancement(facts.Advancement) || facts.Advancement is not { } advancement)
        {
            return [];
        }

        var lifecycle = AdvancementLifecycle();
        var entry = advancement.Entries.SingleOrDefault(item => item.Active);
        if (entry is null)
        {
            return Array.AsReadOnly(lifecycle.RevalidateClassChoices(advancement).SelectMany(item =>
            {
                var selectionId = FighterChoiceIdentity.Selection(Guid.Parse(item.Choice.EntryId),
                    item.Choice.GrantPath, item.Choice.DecisionId);
                return item.Choice.Answers.Select(answer => new RecordedAnswer(selectionId, answer,
                    item.State == FighterAdvancementLifecycle.ClassChoiceState.Invalid ? AnswerState.Invalid : AnswerState.Dormant,
                    [Reason("decision.unavailable", "The class decision is not currently offered.",
                        new("selection", selectionId, null))]));
            }).ToArray());
        }

        var declaration = _pack.Elements[entry.ClassElementId].Property<FighterAdvancementProperty>()!;
        var sourceIds = ResolveSourceIds(facts);
        var retained = lifecycle.RevalidateClassChoices(advancement);
        var projected = new List<RecordedAnswer>();
        var previews = new Dictionary<string, FeatQualificationContext>(StringComparer.Ordinal);
        foreach (var opportunity in lifecycle.ProjectClassOpportunities(advancement))
        {
            if (opportunity.ParentRequiringQualification is { } parentId
                && !selections.Any(selection => selection.Id == parentId
                    && selection.AnswerStatuses.Any(answer => answer.State == AnswerState.Active)))
            {
                continue;
            }
            var choice = retained.SingleOrDefault(item => item.Choice.EntryId == entry.EntryId
                && item.Choice.DecisionId == opportunity.DecisionId
                && item.Choice.GrantPath.SequenceEqual(opportunity.GrantPath, StringComparer.Ordinal));
            IEnumerable<ContentElement> candidates;
            if (opportunity.DecisionId == "subclass")
            {
                var subclassId = declaration.ClassLevels.Single(level =>
                    level.Level == opportunity.GrantingClassLevel).SubclassChoice!;
                candidates = [_pack.Elements[subclassId]];
            }
            else
            {
                candidates = _pack.Elements.Values.Where(element =>
                    element.Property<FeatDefinitionProperty>() is not null);
            }

            var evaluated = candidates.Where(candidate => candidate.SourceId is not null
                    && sourceIds.Contains(candidate.SourceId, StringComparer.Ordinal))
                .OrderBy(candidate => candidate.Id, StringComparer.Ordinal)
                .Select(candidate =>
                {
                    if (opportunity.DecisionId == "subclass")
                    {
                        return new CandidateEvaluation(candidate, EligibilityResult.Eligible);
                    }

                    var qualification = QualifyClassAdvancementCandidate(composition, opportunity.SelectionId, candidate.Id, previews);
                    if (qualification is null)
                    {
                        return new CandidateEvaluation(candidate, Result(EligibilityState.Unresolved,
                            Reason("feat.qualification-unavailable", "The feat cannot currently be qualified.",
                                new("element", candidate.Id, null))));
                    }

                    var state = qualification.State switch
                    {
                        FeatPrerequisiteEvaluator.State.Eligible => EligibilityState.Eligible,
                        FeatPrerequisiteEvaluator.State.Unmet => EligibilityState.Unmet,
                        _ => EligibilityState.Unresolved
                    };
                    return new CandidateEvaluation(candidate, new(state,
                        qualification.Reasons.Select(reason => Reason(reason.Code,
                            reason.State == FeatPrerequisiteEvaluator.State.Unmet
                                ? "The feat's requirements are not met."
                                : "The feat's requirements cannot yet be verified.",
                            new("element", candidate.Id, null))).ToArray()));
                }).ToArray();
            var answers = choice?.Choice.Answers ?? [];
            var statuses = answers.Select(answer =>
            {
                var result = evaluated.SingleOrDefault(item => item.Element.Id == answer)?.Eligibility;
                if (choice is not null && result?.State == EligibilityState.Eligible
                    && (IsContributingNumericFeat(facts, choice, answer)
                        || IsQualifiedClassFeatParent(facts, choice, answer)
                        || IsQualifiedSubclassParent(facts, choice, answer)))
                {
                    return new RecordedAnswer(opportunity.SelectionId, answer, AnswerState.Active, []);
                }

                var reasons = result is null
                    ? [Reason("answer.not-offered", "The retained answer is not offered by this Selection.",
                        new("element", answer, opportunity.SelectionId))]
                    : result.State != EligibilityState.Eligible
                        ? result.Reasons
                        : choice?.Capacity is { ExcessCount: > 0 }
                            ? [Reason("decision.excess", "The retained answers exceed this Selection's capacity.",
                                new("selection", opportunity.SelectionId, null))]
                        : [Reason("feat.dependencies-unavailable",
                        "This class-granted choice is not yet implemented.",
                        new("element", answer, opportunity.SelectionId))];
                return new RecordedAnswer(opportunity.SelectionId, answer, AnswerState.Invalid, reasons);
            }).ToArray();
            projected.AddRange(statuses);
            selections.Add(new Selection(opportunity.SelectionId,
                opportunity.DecisionId switch
                {
                    "subclass" => "Fighter: subclass",
                    "fighting-style" => "Champion: fighting style",
                    _ => "Fighter: advancement"
                },
                opportunity.Count, answers,
                evaluated.Where(item => item.Eligibility.State == EligibilityState.Eligible)
                    .Select(item => item.Element).ToArray(),
                false, entry.GrantOccurrence, statuses, evaluated));
        }

        // Root mastery is already projected from the calculation-only adapter,
        // including when its Selection is unavailable.
        foreach (var item in retained.Where(item =>
                     !IsRootMasterySelection(facts, FighterChoiceIdentity.Selection(Guid.Parse(item.Choice.EntryId),
                         item.Choice.GrantPath, item.Choice.DecisionId))
                     && !selections.Any(selection =>
                         selection.Id == FighterChoiceIdentity.Selection(Guid.Parse(item.Choice.EntryId),
                             item.Choice.GrantPath, item.Choice.DecisionId))))
        {
            var selectionId = FighterChoiceIdentity.Selection(Guid.Parse(item.Choice.EntryId),
                item.Choice.GrantPath, item.Choice.DecisionId);
            projected.AddRange(item.Choice.Answers.Select(answer => new RecordedAnswer(
                selectionId, answer, item.State == FighterAdvancementLifecycle.ClassChoiceState.Invalid
                    ? AnswerState.Invalid : AnswerState.Dormant,
                [Reason("decision.unavailable", "The class decision is not currently offered.",
                    new("selection", selectionId, null))])));
        }

        return Array.AsReadOnly(projected.ToArray());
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
            .ToList();
        if (!evaluation.SheetReady && issues.Count == 0)
        {
            issues.Add(Reason("calculation.unresolved", "A required sheet presentation value is unresolved.",
                new("occurrence", "sheet-presentation", null)));
        }

        var distinct = issues.Distinct().ToArray();
        return Array.AsReadOnly(distinct);
    }

    private IReadOnlyList<EligibilityReason> MigrationReadinessIssues(
        BuildFacts facts, IReadOnlyList<Selection> selections)
    {
        if (facts.Advancement is not { Version: 5, MigrationBaseline: { } baseline } advancement)
        {
            return [];
        }
        var issues = new List<EligibilityReason>();
        if (baseline.Status == FighterMigrationBaselineStatus.Pending)
        {
            issues.Add(Reason("migration.hp-pending",
                "The retained migration starting grant is pending; Hit Points are unresolved.",
                new("statistic", "hit-points", null)));
        }
        foreach (var choice in advancement.ClassChoices.Where(value => value.Answers.Count == 0))
        {
            var id = FighterChoiceIdentity.Selection(Guid.Parse(choice.EntryId), choice.GrantPath, choice.DecisionId);
            if (IsRootMasterySelection(facts, id, includeInactive: true)
                && !selections.Any(selection => selection.Id == id))
            {
                issues.Add(Reason("decision.unavailable",
                    "The retained empty mastery decision is unavailable in the current Fighter context.",
                    new("selection", id, null)));
            }
        }
        return Array.AsReadOnly(issues.ToArray());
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
                    rule.Kind switch
                    {
                        "grant" => $"Grant {rule.Target}.",
                        "selection" => $"Selection of {rule.Count} matching Element(s).",
                        "statistic" => $"A statistic Rule targets {rule.Target}.",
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
        if (F05FactVersion == 2 && FighterChoiceIdentity.TryReadSelection(id, out _))
        {
            return "class";
        }
        var root = Content.CharacterElementId;
        if (id.StartsWith(root + "/option/", StringComparison.Ordinal))
        {
            return "class";
        }

        var equipmentPaths = new[]
        {
            $"{root}/class/srd521:class:fighter/equipment",
            $"{root}/background/srd521:background:soldier/equipment"
        };
        if (equipmentPaths.Any(path => id.StartsWith(path, StringComparison.Ordinal)))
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
            optionOverrides ?? facts.OptionOverrides, sourceIds ?? facts.SourceIds, facts.Advancement, facts.WieldIntents);
    }

    private (BuildFacts Facts, BuildView View) EvaluateDecisionPreview(
        (BuildFacts Facts, BuildView View) active, string decisionId,
        IReadOnlyList<(string Path, ContentElement Element)> classFeats)
    {
        if (!active.Facts.Choices.ContainsKey(decisionId))
        {
            return active;
        }

        var facts = WithoutDecisionAnswers(active.Facts, decisionId);
        return (facts, EvaluateSnapshot(Compose(facts), facts, classFeatOverrides: classFeats));
    }

    private (BuildFacts Facts, BuildView View) EvaluateAnswerPreview(
        (BuildFacts Facts, BuildView View) active, (BuildFacts Facts, BuildView View) decisionPreview,
        string decisionId, string answerId,
        IReadOnlyList<(string Path, ContentElement Element)> classFeats)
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
        return (facts, EvaluateSnapshot(Compose(facts), facts, classFeatOverrides: classFeats));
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

    private BuildView EvaluateCore(ICharacterComposition composition, BuildFacts facts,
        IReadOnlySet<string>? disabledRules = null,
        IReadOnlyList<(string Path, ContentElement Element)>? classFeats = null)
    {
        var progression = F05FactVersion == 2 && facts.Advancement is not null
            ? AdvancementLifecycle().ProjectFighterProgression(facts.Advancement) : null;
        var fighterEntry = progression is null ? null
            : facts.Advancement!.Entries.Single(entry => entry.EntryId == progression.EntryId);
        var fighterPath = fighterEntry is null ? null : $"{fighterEntry.GrantOccurrence}/{fighterEntry.ClassElementId}";
        var occurrences = new List<(string Path, ContentElement Element, string? Decision)>();
        var decisions = new List<(string Id, ContentElement Element, ContentRule Rule, string OriginId)>();
        var excluded = new HashSet<string>(StringComparer.Ordinal);
        void Apply(string id, string path, int depth, string? decision = null)
        {
            if (excluded.Contains(path))
            {
                return;
            }

            if (depth > 30 || occurrences.Count > 500)
            {
                throw new InvalidOperationException("The content graph exceeds supported limits.");
            }

            var element = _pack.Elements[id];
            occurrences.Add((path, element, decision));
            foreach (var declaredRule in element.Rules)
            {
                if (F05FactVersion == 2 && element.Id == "srd521:class:fighter"
                    && declaredRule.Id == "masteries" && declaredRule.Kind == "selection"
                    && (fighterEntry is null || path != fighterPath))
                {
                    // A dormant or inconsistent class host must not expose a raw-path alternative.
                    continue;
                }

                var rule = progression is not null && path == fighterPath && declaredRule.Id == "masteries"
                    && declaredRule.Kind == "selection"
                    ? declaredRule with { Count = progression.WeaponMasteryChoices }
                    : declaredRule;
                var origin = progression is not null && path == fighterPath && rule.Id == "masteries"
                    && rule.Kind == "selection"
                    ? FighterChoiceIdentity.Selection(Guid.Parse(fighterEntry!.EntryId),
                        [fighterEntry.GrantOccurrence, fighterEntry.ClassElementId], rule.Id)
                    : $"{path}/{rule.Id}";
                if (rule.Kind == "grant" && disabledRules?.Contains(origin) != true
                    && RuleInputRequirementIsSatisfied(rule.Requirement, facts))
                {
                    Apply(rule.Target!, origin, depth + 1);
                }

                if (rule.Kind == "selection")
                {
                    decisions.Add((origin, element, rule, path));
                    if (facts.Choices.TryGetValue(origin, out var answers))
                    {
                        foreach (var answer in (answers.Count <= rule.Count ? answers : [])
                            .Where(answer => _pack.Elements.TryGetValue(answer, out var candidate) && ContentPack.Matches(rule, candidate)))
                        {
                            var answerPath = FighterChoiceIdentity.TryReadSelection(origin, out var classOrigin) && classOrigin is not null
                                ? FighterChoiceIdentity.Answer(classOrigin.EntryId, classOrigin.GrantPath, classOrigin.DecisionId, answer)
                                : $"{origin}/{answer}";
                            Apply(answer, answerPath, depth + 1, origin);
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
                    var optionIds = _pack.Elements.Values.Where(candidate =>
                            (effect.Types.Contains("skill", StringComparer.Ordinal) && candidate.Type == "skill")
                            || (effect.Types.Contains("tool", StringComparer.Ordinal)
                                && candidate.Property<ToolProficiencyProperty>() is not null))
                        .Select(candidate => candidate.Id).ToArray();
                    var rule = new ContentRule(effect.Id, "selection", null, null,
                        Array.AsReadOnly(optionIds), effect.Count, null, false) { IsProficiencyChoice = true };
                    decisions.Add((origin, element, rule, path));
                    if (facts.Choices.TryGetValue(origin, out var answers))
                    {
                        foreach (var answer in (answers.Count <= rule.Count ? answers : [])
                            .Where(answer => _pack.Elements.TryGetValue(answer, out var candidate)
                                && ContentPack.Matches(rule, candidate)))
                        {
                            Apply(answer, $"{origin}/{answer}", depth + 1, origin);
                        }
                    }
                }
            }
        }

        void ApplyFighterProgression()
        {
            if (F05FactVersion != 2 || facts.Advancement is null)
            {
                return;
            }

            if (progression is null)
            {
                return;
            }

            var entry = facts.Advancement.Entries.Single(candidate => candidate.EntryId == progression.EntryId);
            var classPath = $"{entry.GrantOccurrence}/{entry.ClassElementId}";
            if (!occurrences.Any(occurrence => occurrence.Path == classPath
                && occurrence.Element.Id == entry.ClassElementId))
            {
                return;
            }

            foreach (var grant in progression.Grants)
            {
                var path = $"{classPath}/progression/{progression.EntryId}/class-level:{grant.GrantingClassLevel}/{grant.ElementId}";
                Apply(grant.ElementId, path, 1);
            }
            var declaration = _pack.Elements[entry.ClassElementId].Property<FighterAdvancementProperty>()!;
            var choices = AdvancementLifecycle().RevalidateClassChoices(facts.Advancement);
            foreach (var subclass in declaration.Subclasses)
            {
                var parent = choices.SingleOrDefault(choice => choice.Choice.EntryId == entry.EntryId
                    && choice.Choice.DecisionId == "subclass"
                    && choice.Choice.GrantPath.SequenceEqual(
                        [entry.ClassElementId, $"class-level:{subclass.Level}"], StringComparer.Ordinal));
                if (parent is null || !IsQualifiedSubclassParent(facts, parent, subclass.Id))
                {
                    continue;
                }

                foreach (var level in subclass.Levels.Where(level => level.Level <= entry.ClassLevel))
                {
                    foreach (var grant in level.Grants)
                    {
                        Apply(grant, $"{classPath}/progression/{entry.EntryId}/{subclass.Id}/subclass-level:{level.Level}/{grant}", 1);
                    }
                }
            }
        }

        Apply(Content.CharacterElementId, Content.CharacterElementId, 0);
        ApplyFighterProgression();
        if (fighterPath is not null && occurrences.Any(occurrence => occurrence.Path == fighterPath))
        {
            foreach (var (path, element) in classFeats ?? [])
            {
                Apply(element.Id, path, 1);
            }
        }
        foreach (var offer in RootOffers())
        {
            if (IsOfferEnabled(offer.Offer, facts))
            {
                var origin = $"{Content.CharacterElementId}/option/{offer.Offer.Id}";
                Apply(offer.Offer.TargetElementId, origin, 1);
            }
        }
        foreach (var occurrence in occurrences.Where(occurrence => occurrence.Decision is not null))
        {
            if (occurrence.Element.Property<ToolProficiencyProperty>() is null
                && !IsRepeatableTrainingFeat(occurrence.Element)
                && occurrences.Any(other => other.Element.Id == occurrence.Element.Id && other.Path != occurrence.Path
                    && !(F05FactVersion == 2 && occurrence.Element.Type == "skill"
                        && (IsProficiencyChoiceOccurrence(occurrence.Path) || IsProficiencyChoiceOccurrence(other.Path)))))
            {
                excluded.Add(occurrence.Path);
            }
        }

        if (excluded.Count > 0)
        {
            occurrences.Clear();
            decisions.Clear();
            Apply(Content.CharacterElementId, Content.CharacterElementId, 0);
            ApplyFighterProgression();
            if (fighterPath is not null && occurrences.Any(occurrence => occurrence.Path == fighterPath))
            {
                foreach (var (path, element) in classFeats ?? [])
                {
                    Apply(element.Id, path, 1);
                }
            }
        }
        var selectedSources = ResolveSourceIds(facts).ToHashSet(StringComparer.Ordinal);
        var selections = decisions.Select(decision =>
        {
            var answers = facts.Choices.GetValueOrDefault(decision.Id) ?? [];
            var options = _pack.Elements.Values.Where(candidate => ContentPack.Matches(decision.Rule, candidate)
                && candidate.SourceId is not null && selectedSources.Contains(candidate.SourceId)
                && (candidate.Property<ToolProficiencyProperty>() is not null || IsRepeatableTrainingFeat(candidate)
                    || !occurrences.Any(occurrence => occurrence.Element.Id == candidate.Id
                        && !occurrence.Path.StartsWith(decision.Id + "/", StringComparison.Ordinal)
                        && !(F05FactVersion == 2 && candidate.Type == "skill"
                            && (decision.Rule.IsProficiencyChoice || IsProficiencyChoiceOccurrence(occurrence.Path)))))).ToArray();
            return new Selection(decision.Id, $"{decision.Element.Name}: {decision.Rule.Id.Replace('-', ' ')}",
                decision.Rule.Count, answers, Array.AsReadOnly(options), options.Any(option => option.Property<PackageProperty>() is not null),
                decision.OriginId)
            {
                Declaration = decision.Rule
            };
        }).ToArray();
        var contributions = new Dictionary<string, List<(string Value, string Source)>>(StringComparer.Ordinal);
        void Add(string target, string value, string source)
        {
            if (!contributions.TryGetValue(target, out var existing))
            {
                contributions[target] = existing = [];
            }

            existing.Add((value, source));
        }
        var abilityDefinitions = occurrences.Where(occurrence => occurrence.Element.Property<AbilityProperty>() is not null).ToArray();
        var inputIssue = InputIssue(facts.AbilityGeneration, facts.Inputs,
            abilityDefinitions.Select(occurrence => occurrence.Element.Property<AbilityProperty>()!.Prefix).ToArray());
        var abilityLimits = abilityDefinitions.ToDictionary(occurrence => occurrence.Element.Property<AbilityProperty>()!.Prefix + ".score",
            occurrence => occurrence.Element.Property<AbilityProperty>()!.Maximum, StringComparer.Ordinal);
        foreach (var occurrence in abilityDefinitions)
        {
            var ability = occurrence.Element.Property<AbilityProperty>()!;
            var assigned = facts.Inputs.TryGetValue(ability.Prefix, out var input);
            Add($"{ability.Prefix}.score", inputIssue is not null ? "invalid.input"
                : (assigned ? input : ability.DefaultInput ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture),
                assigned ? $"{occurrence.Path}/input/{facts.AbilityGeneration.Method}"
                    : $"{occurrence.Path}/fallback/{(ability.DefaultInput.HasValue ? "declared-default" : "zero")}");
            Add($"{ability.Prefix}.modifier", ability.Modifier, $"{occurrence.Path}/modifier");
        }
        var appliedSkillRules = new HashSet<(string ElementId, string RuleId)>();
        foreach (var occurrence in occurrences)
        {
            foreach (var rule in occurrence.Element.Rules.Where(rule => rule.Kind == "statistic" && (!rule.RequiresArmor || facts.ArmorId is not null)))
            {
                var duplicateSkill = F05FactVersion == 2 && occurrence.Element.Type == "skill"
                    && !appliedSkillRules.Add((occurrence.Element.Id, rule.Id));
                var value = rule.Value!;
                if (progression is not null && occurrence.Path == fighterPath)
                {
                    if (rule.Id == "level")
                    {
                        value = progression.ClassLevel.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    }
                    else if (rule.Id == "proficiency")
                    {
                        value = (2 + (progression.ClassLevel - 1) / 4)
                            .ToString(System.Globalization.CultureInfo.InvariantCulture);
                    }
                }
                else if (progression is not null && occurrence.Path == $"{fighterPath}/second-wind"
                    && rule.Id == "uses")
                {
                    value = progression.SecondWindUses.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
                Add(rule.Target!, duplicateSkill ? "0" : value, $"{occurrence.Path}/{rule.Id}");
            }
        }

        if (Content.PackVersion is "1.2.0" or "1.3.0" && progression is not null && fighterEntry is not null
            && occurrences.Any(occurrence => occurrence.Path == fighterPath
                && occurrence.Element.Id == fighterEntry.ClassElementId))
        {
            var levels = _pack.Elements[fighterEntry.ClassElementId]
                .Property<FighterAdvancementProperty>()!.ClassLevels
                .Where(level => level.Level <= progression.ClassLevel).ToArray();
            void AddProgressionCount(string statistic, string field,
                Func<FighterAdvancementProperty.FighterClassLevelDeclaration, int?> select)
            {
                var declaration = levels.LastOrDefault(level => select(level).HasValue);
                if (declaration is not null)
                {
                    Add(statistic, select(declaration)!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        $"{fighterPath}/progression/{progression.EntryId}/class-level:{declaration.Level}/{field}");
                }
            }

            AddProgressionCount("fighter-attack-action-on-own-turn-attacks", "extraAttackCount", level => level.ExtraAttackCount);
            AddProgressionCount("fighter-action-surge-uses", "actionSurgeUses", level => level.ActionSurgeUses);
            AddProgressionCount("fighter-indomitable-uses", "indomitableUses", level => level.IndomitableUses);
        }

        var armorItem = facts.Receipts.SelectMany(receipt => receipt.Items).SingleOrDefault(item => item.Id == facts.ArmorId);
        if (armorItem is not null)
        {
            var armor = _pack.Elements[armorItem.ElementId].Property<ArmorProperty>()!;
            Add("armor-class", armor.ArmorClass.ToString(System.Globalization.CultureInfo.InvariantCulture), $"{armorItem.Id}/armor");
        }
        else
        {
            Add("armor-class", "10 + dexterity.modifier", "unarmored");
        }

        var evaluated = new Dictionary<string, int?>(StringComparer.Ordinal);
        var ordinaryScores = new Dictionary<string, int?>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var evaluationStack = new List<string>();
        var cycleStatistics = new HashSet<string>(StringComparer.Ordinal);
        var numericIncreases = new List<FeatAbilityIncreaseCalculator.Increase>();
        var unresolvedAbilities = new HashSet<string>(StringComparer.Ordinal);
        if (progression is not null && IsSuccessorAdvancement(facts.Advancement)
            && facts.Advancement is { } advancement)
        {
            foreach (var parent in AdvancementLifecycle().RevalidateClassChoices(advancement)
                         .Where(item => item.State == FighterAdvancementLifecycle.ClassChoiceState.Unverified))
            {
                foreach (var answer in parent.Choice.Answers)
                {
                    if (!_pack.Elements.TryGetValue(answer, out var element)
                        || element.Property<FeatDefinitionProperty>()?.AbilityIncrease is not { } numeric)
                    {
                        continue;
                    }

                    if (!IsContributingNumericFeat(facts, parent, answer))
                    {
                        unresolvedAbilities.UnionWith(numeric.AbilityIds);
                        continue;
                    }

                    var intent = advancement.AbilityIncreases!.SingleOrDefault(item =>
                        item.EntryId == parent.Choice.EntryId && item.DecisionId == parent.Choice.DecisionId
                        && item.GrantPath.SequenceEqual(parent.Choice.GrantPath, StringComparer.Ordinal)
                        && item.FeatElementId == answer && item.ChildDecisionId == numeric.Id);
                    if (intent is not null)
                    {
                        var level = int.Parse(parent.Choice.GrantPath[1]["class-level:".Length..],
                            System.Globalization.CultureInfo.InvariantCulture);
                        var source = FighterChoiceIdentity.Answer(Guid.Parse(parent.Choice.EntryId),
                            parent.Choice.GrantPath, parent.Choice.DecisionId, answer);
                        numericIncreases.Add(new(level, source, numeric.Maximum, intent.Increases));
                    }
                }
            }
        }
        var numericContributions = new List<FeatAbilityContribution>();
        int? Calculate(string id)
        {
            if (evaluated.TryGetValue(id, out var value))
            {
                return value;
            }

            if (!contributions.TryGetValue(id, out var sources))
            {
                return null;
            }

            if (!visiting.Add(id))
            {
                var cycleStart = evaluationStack.IndexOf(id);
                foreach (var cycleId in evaluationStack.Skip(Math.Max(0, cycleStart)))
                {
                    cycleStatistics.Add(cycleId);
                }

                cycleStatistics.Add(id);
                return null;
            }

            evaluationStack.Add(id);
            int? total = 0;
            foreach (var source in sources)
            {
                if (progression is not null && id == "hit-points" && source.Source == $"{fighterPath}/hit-points")
                {
                    var constitution = inputIssue is null
                        && facts.Inputs.ContainsKey("constitution") ? Calculate("constitution.modifier") : null;
                    // A temporary eligible-pending candidate must reach Reconcile without
                    // being resolved by a read or rejected by its calculation preview.
                    if (facts.Advancement!.MigrationBaseline is { Status: FighterMigrationBaselineStatus.Pending })
                    {
                        total = null;
                    }
                    else
                    {
                        var hitPoints = AdvancementLifecycle().ProjectHitPoints(facts.Advancement!, constitution);
                        total += hitPoints.MaximumHitPoints is null
                            ? null
                            : hitPoints.Gains.Where(gain => gain.IsActive).Sum(gain => gain.CurrentContribution!.Value)
                                + (hitPoints.MigrationBaseline?.Contribution ?? 0);
                    }
                }
                else
                {
                    total += NumericExpression.Parse(source.Value).Evaluate(name => Calculate(name));
                }
            }

            visiting.Remove(id);
            evaluationStack.RemoveAt(evaluationStack.Count - 1);
            if (progression is not null && id == "hit-points" && total is not null)
            {
                total = Math.Max(1, total.Value);
            }
            if (abilityLimits.TryGetValue(id, out var maximum))
            {
                ordinaryScores[id] = total;
                total = total.HasValue ? Math.Min(total.Value, maximum) : null;
                var definition = abilityDefinitions.Single(occurrence =>
                    occurrence.Element.Property<AbilityProperty>()!.Prefix + ".score" == id);
                var abilityId = definition.Element.Id;
                var affecting = numericIncreases.Where(increase =>
                    increase.Abilities.Any(ability => ability.AbilityElementId == abilityId)).ToArray();
                if (unresolvedAbilities.Contains(abilityId))
                {
                    total = null;
                }
                if (affecting.Length > 0)
                {
                    var prefix = definition.Element.Property<AbilityProperty>()!.Prefix;
                    var baseline = inputIssue is null && facts.Inputs.ContainsKey(prefix) ? total : null;
                    var calculated = FeatAbilityIncreaseCalculator.Calculate(
                        new Dictionary<string, int?> { [abilityId] = baseline }, affecting);
                    total = calculated.Scores[abilityId];
                    numericContributions.AddRange(calculated.Contributions
                        .Where(contribution => contribution.AbilityElementId == abilityId)
                        .Select(contribution => new FeatAbilityContribution(contribution.SourceOccurrenceId,
                            contribution.AbilityElementId, contribution.Requested, contribution.Applied, contribution.Suppressed)));
                }
            }
            evaluated[id] = total;
            return total;
        }
        var statistics = contributions.Select(pair =>
        {
            var value = Calculate(pair.Key);
            var issues = new List<EligibilityReason>();
            if (value is null)
            {
                var dependencies = cycleStatistics.Contains(pair.Key)
                    ? cycleStatistics.Order(StringComparer.Ordinal)
                        .Select(id => new DiagnosticSubject("statistic", id, null)).ToArray()
                    : pair.Value.SelectMany(source => NumericExpression.References(source.Value))
                        .Where(reference => Calculate(reference) is null)
                        .Distinct(StringComparer.Ordinal)
                        .Select(id => new DiagnosticSubject("statistic", id, null)).ToArray();
                issues.Add(Reason(cycleStatistics.Contains(pair.Key) ? "calculation.cycle" : "calculation.unresolved",
                    "The statistic could not be calculated from the current independent inputs.",
                    new("statistic", pair.Key, null), dependencies));
            }

            var statisticSources = pair.Value.SelectMany(source =>
                progression is not null && pair.Key == "hit-points" && source.Source == $"{fighterPath}/hit-points"
                    ? facts.Advancement!.HitPointGains.Where(gain => gain.EntryId == progression.EntryId
                        && gain.ClassLevel <= progression.ClassLevel).Select(gain => gain.GainId)
                    : [source.Source]).Concat(abilityLimits.ContainsKey(pair.Key)
                        ? numericContributions.Where(item =>
                            _pack.Elements[item.AbilityElementId].Property<AbilityProperty>()!.Prefix + ".score" == pair.Key)
                            .Select(item => item.SourceOccurrenceId)
                        : []);
            return new Statistic(pair.Key, pair.Key.Replace('.', ' ').Replace('-', ' '), value,
                Array.AsReadOnly(statisticSources
                    .Concat(abilityLimits.TryGetValue(pair.Key, out var maximum) ? [$"DND5E5/maximum/{maximum}"] : Array.Empty<string>()).ToArray()),
                Array.AsReadOnly(issues.ToArray()));
        }).ToArray();
        var abilities = abilityDefinitions.Select(occurrence =>
        {
            var ability = occurrence.Element.Property<AbilityProperty>()!;
            var scoreStatistic = statistics.Single(statistic => statistic.Id == $"{ability.Prefix}.score");
            var modifierStatistic = statistics.Single(statistic => statistic.Id == $"{ability.Prefix}.modifier");
            return new AbilityResult(ability.Prefix, occurrence.Element.Name, facts.Inputs.TryGetValue(ability.Prefix, out var input) ? input : null,
                Calculate($"{ability.Prefix}.score"), Calculate($"{ability.Prefix}.modifier"),
                ordinaryScores.GetValueOrDefault($"{ability.Prefix}.score"), ability.Maximum, !facts.Inputs.ContainsKey(ability.Prefix),
                inputIssue ?? (facts.Inputs.ContainsKey(ability.Prefix) ? null : "Required ability assignment is missing; fallback is not an answer."),
                scoreStatistic.Sources,
                Array.AsReadOnly(scoreStatistic.CalculationIssues.Concat(modifierStatistic.CalculationIssues).Distinct().ToArray()));
        }).ToArray();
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
        var toolProficiencies = occurrences
            .Where(occurrence => occurrence.Element.Property<ToolProficiencyProperty>() is not null)
            .GroupBy(occurrence => occurrence.Element.Id, StringComparer.Ordinal)
            .Select(group => new ToolProficiency(group.Key, group.First().Element.Name,
                Array.AsReadOnly(group.Select(occurrence => occurrence.Path).Distinct(StringComparer.Ordinal).ToArray())))
            .ToArray();
        var presentedTools = new HashSet<string>(StringComparer.Ordinal);
        var entries = occurrences.Where(occurrence => occurrence.Element.Property<ToolProficiencyProperty>() is null
                || presentedTools.Add(occurrence.Element.Id))
            .SelectMany(occurrence => occurrence.Element.Entries.Select(entry =>
        {
            // The immutable F05 successor text omits part of Survivor's Defy Death.
            // Never publish that incomplete reminder as a complete current result.
            var incompleteSurvivor = Content.PackVersion is "1.1.0" or "1.2.0"
                && F05FactVersion == 2 && occurrence.Element.Id == "srd521:feature:survivor";
            var entryResolved = !incompleteSurvivor;
            if (incompleteSurvivor)
            {
                presentationReady = false;
            }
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
                    [Reason("calculation.unresolved", incompleteSurvivor
                            ? "The pinned Survivor reminder omits a required Defy Death effect."
                            : "The reminder depends on an unresolved current calculation.",
                        new("entry", id, occurrence.Path))]
            };
        })).Concat(toolProficiencies.Select(proficiency => new SheetEntry(proficiency.Name,
            "Tool proficiency", null, $"{proficiency.Sources[0]}/tool-proficiency")
            { Sources = proficiency.Sources })).ToArray();
        var complete = inputIssue is null && abilities.All(ability => ability.Input.HasValue) && selections.All(selection =>
            selection.Answers.Count == selection.Count && selection.Answers.All(answer => selection.Options.Any(option => option.Id == answer)));
        var ready = statistics.All(statistic => statistic.Value.HasValue) && presentationReady;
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
            ToolProficiencies = Array.AsReadOnly(toolProficiencies),
            FeatAbilityContributions = Array.AsReadOnly(numericContributions.ToArray())
        };
    }

    private static string ProficiencyChoiceIdentity(string occurrencePath, string effectId)
    {
        static string Encode(string value)
        {
            return Convert.ToBase64String(new System.Text.UTF8Encoding(false, true).GetBytes(value))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
        return $"dnd5e5-p1.{Encode(occurrencePath)}.{Encode(effectId)}";
    }

    private static bool IsProficiencyChoiceOccurrence(string path)
    {
        return path.StartsWith("dnd5e5-p1.", StringComparison.Ordinal);
    }

    private bool IsRepeatableTrainingFeat(ContentElement element)
    {
        return IsTrainingFeat(element) && element.Property<FeatDefinitionProperty>()!.Repeat.Kind == "repeatable";
    }

    private bool IsTrainingFeat(ContentElement element)
    {
        return F05FactVersion == 2 && element.Rules.Count == 0
                && element.Property<FeatDefinitionProperty>() is
                {
                    Repeat.Kind: "once" or "repeatable", Prerequisite.Kind: "none", AbilityIncrease: null
                } feat
                && feat.Effects.Count > 0
                && feat.Effects.All(effect => effect is FeatDefinitionProperty.ProficiencyChoice);
    }

    private bool HasImplementedFeat(ContentElement element)
    {
        return element.Id is "srd521:origin-feat:alert" or "srd521:origin-feat:savage-attacker"
                or "srd521:fighting-style:defense" or "srd521:fighting-style:great-weapon-fighting"
                || IsTrainingFeat(element) || IsImplementedArchery(element);
    }

    private bool IsImplementedArchery(ContentElement element)
    {
        return Content.PackVersion is "1.2.0" or "1.3.0" && element.Id == "srd521:fighting-style:archery"
                && element.Rules.Count == 0
                && element.Property<FeatDefinitionProperty>() is
                {
                    Category: "fighting-style", Repeat.Kind: "once", AbilityIncrease: null,
                    Prerequisite: { Kind: "feature", ElementId: "srd521:feature:fighting-style" },
                    Effects: [FeatDefinitionProperty.RangedWeaponAttackBonus { Id: "ranged-attack", Value: 2 }]
                };
    }

    private bool IsImplementedClassFeat(ContentElement element)
    {
        return IsImplementedArchery(element) || IsClassFeatOccurrence(element)
                || Content.PackVersion is "1.2.0" or "1.3.0"
                    && element.Id is ("srd521:origin-feat:savage-attacker" or "srd521:fighting-style:great-weapon-fighting")
                    && element.Rules.Count == 0
                    && element.Property<FeatDefinitionProperty>() is
                    {
                        Repeat.Kind: "once", AbilityIncrease: null, Effects.Count: 0
                    };
    }

    private bool IsClassFeatOccurrence(ContentElement element)
    {
        if (Content.PackVersion is not ("1.2.0" or "1.3.0")
            || element.Property<FeatDefinitionProperty>() is not { AbilityIncrease: null } feat)
        {
            return false;
        }

        return element.Id switch
        {
            "srd521:origin-feat:alert" => feat is
                { Category: "origin", Repeat.Kind: "once", Prerequisite.Kind: "none", Effects.Count: 0 }
                && element.Rules is
                    [ { Id: "initiative", Kind: "statistic", Target: "initiative",
                        Value: "proficiency-bonus", RequiresArmor: false, Requirement: null } ],
            "srd521:fighting-style:defense" => feat is
                { Category: "fighting-style", Repeat.Kind: "once", Effects.Count: 0,
                    Prerequisite: { Kind: "feature", ElementId: "srd521:feature:fighting-style" } }
                && element.Rules is
                    [ { Id: "armor", Kind: "statistic", Target: "armor-class",
                        Value: "1", RequiresArmor: true, Requirement: null } ],
            "srd521:origin-feat:skilled" => feat is
                { Category: "origin", Repeat.Kind: "repeatable", Prerequisite.Kind: "none",
                    Effects: [FeatDefinitionProperty.ProficiencyChoice
                        { Id: "proficiencies", Count: 3, Types: ["skill", "tool"] }] }
                && element.Rules.Count == 0,
            _ => false
        };
    }

    private bool IsQualifiedClassFeatParent(BuildFacts facts,
        FighterAdvancementLifecycle.ClassChoiceProjection parent, string featId)
    {
        if (parent.State != FighterAdvancementLifecycle.ClassChoiceState.Unverified
            || parent.Capacity is not { DeclaredCount: 1, RecordedCount: 1, ExcessCount: 0 }
            || parent.Choice.Answers.Count != 1 || parent.Choice.Answers[0] != featId
            || !_pack.Elements.TryGetValue(featId, out var element) || !IsImplementedClassFeat(element))
        {
            return false;
        }
        if (parent.Choice.DecisionId == "advancement")
        {
            return true;
        }
        if (parent.Choice.DecisionId != "fighting-style" || parent.Choice.GrantPath.Count != 3)
        {
            return false;
        }
        var subclassId = parent.Choice.GrantPath[1];
        var subclassParent = AdvancementLifecycle().RevalidateClassChoices(facts.Advancement!)
            .SingleOrDefault(choice => choice.Choice.EntryId == parent.Choice.EntryId
                && choice.Choice.DecisionId == "subclass"
                && choice.Choice.Answers.Contains(subclassId, StringComparer.Ordinal));
        return subclassParent is not null && IsQualifiedSubclassParent(facts, subclassParent, subclassId);
    }

    private bool IsDeclaredSubclass(string selectionId, string subclassId)
    {
        if (!FighterChoiceIdentity.TryReadSelection(selectionId, out var origin) || origin is null
            || origin.DecisionId != "subclass" || origin.GrantPath.Count != 2
            || !_pack.Elements.TryGetValue(origin.GrantPath[0], out var fighter)
            || fighter.Property<FighterAdvancementProperty>() is not { } declaration)
        {
            return false;
        }

        return declaration.ClassLevels.Any(level => origin.GrantPath[1] == $"class-level:{level.Level}"
            && level.SubclassChoice == subclassId);
    }

    private bool IsRootMasterySelection(BuildFacts facts, string selectionId, bool includeInactive = false)
    {
        if (F05FactVersion != 2 || facts.Advancement is not { } advancement
            || !FighterChoiceIdentity.TryReadSelection(selectionId, out var origin) || origin is null)
        {
            return false;
        }

        var entry = advancement.Entries.SingleOrDefault(item => item.Active || includeInactive && advancement.Version == 5);
        return entry is not null && entry.EntryId == origin.EntryId.ToString("D")
            && origin.GrantPath.SequenceEqual([entry.GrantOccurrence, entry.ClassElementId], StringComparer.Ordinal)
            && FighterAdvancementReferenceValidator.RootMasteryRule(_pack,
                new(entry.EntryId, origin.GrantPath, origin.DecisionId, [])) is not null;
    }

    // Calculation-only adapter: persisted ClassChoices remain the sole authority.
    // Feeding the pinned rule through the existing solver preserves qualification,
    // over-capacity and retained-answer semantics without a second persisted answer.
    private BuildFacts RootMasteryEvaluationFacts(BuildFacts facts)
    {
        if (F05FactVersion != 2 || facts.Advancement is not { } advancement)
        {
            return facts;
        }

        var choices = facts.Choices.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        foreach (var choice in advancement.ClassChoices)
        {
            var selectionId = FighterChoiceIdentity.Selection(Guid.Parse(choice.EntryId), choice.GrantPath, choice.DecisionId);
            if (IsRootMasterySelection(facts, selectionId))
            {
                if (!choices.TryAdd(selectionId, choice.Answers))
                {
                    throw new InvalidSavedBuildCompositionException("A class mastery answer has duplicate authority.");
                }
            }
        }

        return WithFacts(facts, choices: choices);
    }

    private bool IsQualifiedSubclassParent(BuildFacts facts,
        FighterAdvancementLifecycle.ClassChoiceProjection parent, string subclassId)
    {
        if (parent.State != FighterAdvancementLifecycle.ClassChoiceState.Unverified
            || parent.Capacity is not { DeclaredCount: 1, RecordedCount: 1, ExcessCount: 0 }
            || parent.Choice.Answers.Count != 1 || parent.Choice.Answers[0] != subclassId
            || !Guid.TryParse(parent.Choice.EntryId, out var entryId)
            || !IsDeclaredSubclass(FighterChoiceIdentity.Selection(entryId, parent.Choice.GrantPath,
                parent.Choice.DecisionId), subclassId)
            || !_pack.Elements.TryGetValue(subclassId, out var subclass)
            || subclass.SourceId is null || !ResolveSourceIds(facts).Contains(subclass.SourceId, StringComparer.Ordinal))
        {
            return false;
        }

        var entry = facts.Advancement!.Entries.SingleOrDefault(item =>
            item.Active && item.EntryId == parent.Choice.EntryId);
        return entry is not null && parent.Choice.GrantPath[0] == entry.ClassElementId
            && facts.Choices.TryGetValue(entry.GrantOccurrence, out var selected)
            && selected.Count == 1 && selected[0] == entry.ClassElementId;
    }

    /// <summary>
    /// Reports whether this exact offered option has an implemented choice path.
    /// Eligibility is evaluated independently in the current build view.
    /// </summary>
    public bool IsChoiceImplemented(string selectionId, string optionId)
    {
        var element = Element(optionId);
        if (F05FactVersion != 2)
        {
            return true;
        }

        if (FighterChoiceIdentity.TryReadSelection(selectionId, out _))
        {
            _ = FighterChoiceIdentity.TryReadSelection(selectionId, out var origin);
            var rootRule = FighterAdvancementReferenceValidator.RootMasteryRule(_pack,
                new(origin!.EntryId.ToString("D"), origin.GrantPath, origin.DecisionId, []));
            return IsImplementedNumericFeat(element) || IsImplementedClassFeat(element) || IsDeclaredSubclass(selectionId, optionId)
                || rootRule is not null && ContentPack.Matches(rootRule, element);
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

        facts.Advancement?.ValidateStructure();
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

    private int? F05FactVersion => content.PackId == "srd-5.2.1-f05"
        && content.CharacterElementId == "srd521:character:default"
            ? content.PackVersion switch { "1.0.0" => 1, "1.1.0" or "1.2.0" or "1.3.0" => 2, _ => null }
            : null;

    private void ValidateAdvancementPin(BuildFacts facts)
    {
        if (F05FactVersion.HasValue != (facts.Advancement is not null)
            || (F05FactVersion.HasValue
                && (facts.Advancement is not { } advancement
                    || !(advancement.MatchesPinnedFactVersion(F05FactVersion.Value)
                        || IsMigratedAdvancement(advancement)))))
        {
            throw new InvalidSavedBuildCompositionException("Saved Fighter advancement facts do not match the exact content pin.");
        }
    }

    private bool IsSuccessorAdvancement(FighterAdvancementFacts? advancement)
    {
        return F05FactVersion == 2
                && (advancement is { Version: 2 or 3 or 4 } && advancement.MatchesPinnedFactVersion(2)
                    || IsMigratedAdvancement(advancement));
    }

    private bool IsMigratedAdvancement(FighterAdvancementFacts? advancement)
    {
        return advancement is { Version: 5 }
            && Content == advancement.MigrationBaseline!.Approval.Target.Content
            && _pack.RawPackSha256 == FighterMigrationBaseline.TargetPackDigest;
    }

    private FighterAdvancementLifecycle AdvancementLifecycle()
    {
        var advancement = _pack.Elements.TryGetValue("srd521:class:fighter", out var fighter)
            ? fighter.Property<FighterAdvancementProperty>()
            : null;
        if (advancement is null)
        {
            throw new InvalidSavedBuildCompositionException("The pinned Fighter advancement declaration is unavailable.");
        }

        return new FighterAdvancementLifecycle(_pack, advancement);
    }

    private static string Escape(string text)
    {
        return System.Text.RegularExpressions.Regex.Replace(text, @"([\\`*_{}\[\]()#+.!<>-])", @"\$1");
    }
}
