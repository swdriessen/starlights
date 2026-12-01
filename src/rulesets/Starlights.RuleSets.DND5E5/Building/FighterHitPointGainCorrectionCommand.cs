namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Replaces one stable Fighter Hit Point gain using a newly accepted correction operation.</summary>
public sealed record FighterHitPointGainCorrectionCommand(
    Guid OperationId,
    Guid GainId,
    FighterAdvancementFacts.HitPointGainMethod Method,
    int? RawInput);
