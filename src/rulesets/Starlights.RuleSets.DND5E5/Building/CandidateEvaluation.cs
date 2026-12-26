using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Presents an offered definition with its independently evaluated eligibility.
/// </summary>
public sealed record CandidateEvaluation(ContentElement Element, EligibilityResult Eligibility);
