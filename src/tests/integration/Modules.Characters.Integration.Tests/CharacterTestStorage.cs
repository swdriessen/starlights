namespace Starlights.Modules.Characters.Integration.Tests;

internal static class CharacterTestStorage
{
    public static string CreateDirectory(string name)
    {
        var root = Environment.GetEnvironmentVariable("STARLIGHTS_TEST_ROOT");
        var parent = string.IsNullOrWhiteSpace(root)
            ? Path.Combine(Directory.GetCurrentDirectory(), ".agent-work")
            : Path.GetFullPath(root);
        Directory.CreateDirectory(parent);
        var directory = Path.Combine(parent, $"{name}.{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }
}
