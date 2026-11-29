namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Classifies a numeric child against the exact parent occurrence and current calculation state.
/// </summary>
internal static class NumericChildStateMachine
{
    internal enum Support
    {
        Supported,
        Unsupported,
        Unresolved
    }

    internal enum IntentValidity
    {
        Valid,
        Invalid,
        Unresolved
    }

    internal enum Processing
    {
        Pending,
        Ready,
        Failed
    }

    internal enum State
    {
        Missing,
        Valid,
        Invalid,
        Unresolved,
        Inactive
    }

    internal enum Availability
    {
        Available,
        Unavailable,
        Unresolved
    }

    internal sealed record Assessment(State State, Availability Availability, string? Reason,
        bool AllowResolvedAmounts);

    // The parent projection and eligibility must be from the same authoritative, candidate-excluding
    // evaluation. Retained intent is deliberately not rewritten by this classification.
    internal static Assessment? Assess(
        FighterAdvancementLifecycle.ClassChoiceProjection? parent,
        string featId,
        FeatPrerequisiteEvaluator.State? eligibility,
        Support support,
        bool hasIntent,
        IntentValidity intentValidity,
        Processing processing,
        bool allAmountsResolved)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(featId);
        if (!Enum.IsDefined(support) || !Enum.IsDefined(intentValidity) || !Enum.IsDefined(processing)
            || (eligibility is not null && !Enum.IsDefined(eligibility.Value)))
        {
            throw new ArgumentException("The child assessment requires recognized evaluation states.");
        }

        if (parent is null || !parent.Choice.Answers.Contains(featId, StringComparer.Ordinal)
            || parent.State == FighterAdvancementLifecycle.ClassChoiceState.Dormant)
        {
            return hasIntent ? new(State.Inactive, Availability.Unavailable, "decision.dormant", false) : null;
        }

        if (parent.State == FighterAdvancementLifecycle.ClassChoiceState.Invalid
            || parent.Capacity is { ExcessCount: > 0 }
            || eligibility == FeatPrerequisiteEvaluator.State.Unmet)
        {
            return new(State.Invalid, Availability.Unavailable, "decision.parent-invalid", false);
        }

        // An explicitly verified active parent can still suppress this occurrence. Its known
        // noncontribution takes precedence over unavailable mechanics or uncertain processing.
        // An unverified parent, by contrast, has no authoritative contribution assessment yet.
        if (parent.State == FighterAdvancementLifecycle.ClassChoiceState.Active
            && (parent.Capacity is null
                || !parent.ContributingAnswerIds.Contains(featId, StringComparer.Ordinal)))
        {
            return new(State.Invalid, Availability.Unavailable, "decision.parent-not-contributing", false);
        }

        // A non-ready snapshot cannot expose current edit availability, even if a pinned
        // declaration is known unsupported. Known invalid and inactive parents above remain
        // authoritative without relying on an old calculation.
        if (processing != Processing.Ready)
        {
            return new(State.Unresolved, Availability.Unresolved, "decision.dependencies-unresolved", false);
        }

        if (support == Support.Unsupported)
        {
            return new(State.Unresolved, Availability.Unavailable, "feat.dependencies-unavailable", false);
        }

        if (support == Support.Unresolved
            || eligibility is null or FeatPrerequisiteEvaluator.State.Unresolved
            || parent.State == FighterAdvancementLifecycle.ClassChoiceState.Unverified)
        {
            return new(State.Unresolved, Availability.Unresolved, "decision.dependencies-unresolved", false);
        }

        if (parent.State != FighterAdvancementLifecycle.ClassChoiceState.Active
            || parent.Capacity is null
            || !parent.ContributingAnswerIds.Contains(featId, StringComparer.Ordinal))
        {
            return new(State.Invalid, Availability.Unavailable, "decision.parent-not-contributing", false);
        }

        if (!hasIntent)
        {
            return new(State.Missing, Availability.Available, "decision.missing", false);
        }

        if (intentValidity == IntentValidity.Invalid)
        {
            return new(State.Invalid, Availability.Available, "decision.intent-invalid", false);
        }

        if (intentValidity == IntentValidity.Unresolved)
        {
            return new(State.Unresolved, Availability.Unresolved, "decision.intent-unresolved", false);
        }

        return allAmountsResolved
            ? new(State.Valid, Availability.Available, null, true)
            : new(State.Unresolved, Availability.Unresolved, "calculation.unresolved", true);
    }
}
