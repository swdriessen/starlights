namespace Modules.Characters.Integration.Tests.ContentMigration;

internal sealed class MigrationClock : TimeProvider
{
    internal DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow()
    {
        return Now;
    }
}
