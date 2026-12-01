namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Stores an application-generated die result for one explicitly confirmed gain correction.</summary>
public sealed record FighterApplicationGainCorrectionPreview(
    Guid OperationId,
    Guid GainId,
    FighterAdvancementFacts.HitPointGainMethod Method,
    int RawInput)
{
    /// <summary>Creates the DND correction command represented by this saved preview.</summary>
    public FighterHitPointGainCorrectionCommand ToConfirmedCommand()
    {
        if (OperationId == Guid.Empty
            || GainId == Guid.Empty
            || Method != FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll
            || RawInput is < 1 or > 10)
        {
            throw new ArgumentException("The saved application correction preview is invalid.");
        }

        return new(OperationId, GainId, Method, RawInput);
    }
}
