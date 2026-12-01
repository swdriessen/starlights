namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>Identifies a supported method for a later Fighter Hit Point gain.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(FighterHitPointGainMethodJsonConverter))]
public enum FighterHitPointGainMethod
{
    /// <summary>The pinned fixed value, without a player-supplied die result.</summary>
    Fixed,

    /// <summary>A die result generated and saved by the application during preview.</summary>
    ApplicationRoll,

    /// <summary>A die result reported by the player after rolling physically.</summary>
    PhysicalRoll
}
