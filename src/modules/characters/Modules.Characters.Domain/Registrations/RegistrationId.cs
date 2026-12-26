using System.Diagnostics;

namespace Starlights.Modules.Characters.Domain.Registrations;

[DebuggerDisplay("{Value}")]
public readonly record struct RegistrationId(Guid Value)
{
    public static RegistrationId New()
    {
        return new(Guid.CreateVersion7());
    }

    public static implicit operator Guid(RegistrationId id) => id.Value;
}
