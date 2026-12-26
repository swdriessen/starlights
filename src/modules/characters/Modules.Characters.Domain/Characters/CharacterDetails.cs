using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Domain.Characters;

/// <summary>Optional personal details owned by a Character.</summary>
public sealed record CharacterDetails(
    [property: JsonPropertyName("concept")] string? Concept,
    [property: JsonPropertyName("appearance")] string? Appearance,
    [property: JsonPropertyName("personality")] string? Personality,
    [property: JsonPropertyName("backstory")] string? Backstory)
{
    /// <summary>Validates each optional field using the approved UTF-16 length limit.</summary>
    public void Validate()
    {
        if (Concept?.Length > 4000 || Appearance?.Length > 4000
            || Personality?.Length > 4000 || Backstory?.Length > 4000)
        {
            throw new ArgumentException("Character details cannot exceed 4000 characters per field.");
        }
    }
}
