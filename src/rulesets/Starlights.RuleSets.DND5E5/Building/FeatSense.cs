using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Building;

// Derived from the current view, never persisted. A null range is an unresolved
// candidate, not an active sense.
internal sealed record FeatSense(string EffectId, string Kind, int? RangeFeet,
    string Source, IReadOnlyList<EligibilityReason> Issues);
