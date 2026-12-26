using System.Text.Json;
using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;

namespace Starlights.RuleSets.TEST;

/// <summary>Proves shared workflows work without D&D registration.</summary>
public sealed class TestRuleset : ICharacterRuleset, IPersistedCharacterCompositionDecoder
{
    private static readonly JsonSerializerOptions _persistedCompositionOptions = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true
    };

    /// <inheritdoc />
    public string Id => "TEST";

    /// <inheritdoc />
    public Type CompositionType => typeof(TestCharacterComposition);

    /// <inheritdoc />
    public ICharacterComposition Initialize(CharacterContentBinding content)
    {
        return new TestCharacterComposition("initialized-by-test");
    }

    /// <inheritdoc />
    public void Validate(ICharacterComposition composition)
    {
        if (composition is not TestCharacterComposition { Marker: "initialized-by-test" })
        {
            throw new InvalidOperationException("TEST requires its own immutable marker part.");
        }
    }

    /// <inheritdoc />
    public ICharacterComposition DeserializePersistedComposition(string json)
    {
        var persisted = JsonSerializer.Deserialize<PersistedTestComposition>(json, _persistedCompositionOptions)
            ?? throw new JsonException("Saved TEST composition is invalid.");

        if (persisted.Marker != "initialized-by-test")
        {
            throw new InvalidCharacterStateException("Saved TEST composition is invalid.");
        }

        return new TestCharacterComposition(persisted.Marker);
    }

    private sealed class PersistedTestComposition
    {
        [JsonConstructor]
        public PersistedTestComposition(string marker)
        {
            Marker = marker;
        }

        public string Marker { get; }
    }
}
