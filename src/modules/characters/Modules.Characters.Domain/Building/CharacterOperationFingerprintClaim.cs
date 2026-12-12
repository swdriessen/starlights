using System.Text.Json;

namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>Declares the original request intent for Character persistence to verify.</summary>
public sealed class CharacterOperationFingerprintClaim
{
    /// <summary>Creates a claim and copies the JSON value independent of its source document.</summary>
    public CharacterOperationFingerprintClaim(Guid operationId, JsonElement intent)
    {
        if (operationId == Guid.Empty || intent.ValueKind == JsonValueKind.Undefined)
        {
            throw new ArgumentException("A fingerprint claim requires an operation identity and intent.");
        }
        OperationId = operationId;
        Intent = intent.Clone();
    }

    /// <summary>Gets the claimed operation identity.</summary>
    public Guid OperationId { get; }

    /// <summary>Gets the copied original intent.</summary>
    public JsonElement Intent { get; }
}
