namespace Starlights.RuleSets.DND5E5.Building.Migration;

internal static class FighterMigrationPath
{
    internal static string Token(string value)
    {
        return value.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
    }

    internal static string Choice(string decision)
    {
        return "Source.Composition#/Facts/Choices/" + Token(decision);
    }
}
