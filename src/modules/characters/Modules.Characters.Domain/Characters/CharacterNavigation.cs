using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Domain.Characters;

/// <summary>Versioned shared navigation state, independent of Ruleset stage identities.</summary>
public sealed record CharacterNavigation(
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("lastStageId")] string LastStageId,
    [property: JsonPropertyName("details")] CharacterDetails Details)
{
    /// <summary>Gets the currently supported navigation state version.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Creates a new navigation state at the first Ruleset-provided stage.</summary>
    public static CharacterNavigation Initial(string firstStageId)
    {
        return new CharacterNavigation(CurrentVersion, firstStageId, new CharacterDetails(null, null, null, null)).Validate();
    }

    /// <summary>Rejects malformed persisted or proposed navigation state.</summary>
    public CharacterNavigation Validate()
    {
        if (Version != CurrentVersion || string.IsNullOrWhiteSpace(LastStageId) || Details is null)
        {
            throw new ArgumentException("Character navigation state is invalid.");
        }

        Details.Validate();
        return this;
    }
}
