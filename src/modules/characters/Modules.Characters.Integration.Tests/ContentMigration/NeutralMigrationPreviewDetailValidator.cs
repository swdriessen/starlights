using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building.Migration;

namespace Modules.Characters.Integration.Tests.ContentMigration;

internal sealed class NeutralMigrationPreviewDetailValidator(CharacterMigrationPair pair) : ICharacterMigrationPreviewDetailValidator
{
    public CharacterMigrationPair Pair => pair;

    public bool IsAllowed(CharacterMigrationPreviewInfo preview)
    {
        if (preview.DetailKind != "test-neutral" || preview.DetailVersion != 1
            || preview.Detail.ValueKind != JsonValueKind.Object)
        {
            return false;
        }
        var properties = preview.Detail.EnumerateObject().ToArray();
        return properties.Length == 1 && properties[0].Name == "Label"
            && properties[0].Value.ValueKind == JsonValueKind.String;
    }
}
