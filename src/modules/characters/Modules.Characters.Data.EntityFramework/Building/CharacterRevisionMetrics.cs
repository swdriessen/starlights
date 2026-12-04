using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Starlights.Modules.Characters.Data.EntityFramework.Building;

internal static class CharacterRevisionMetrics
{
    private static readonly Meter _meter = new("Starlights.Modules.Characters");
    private static readonly Counter<long> _revisions = _meter.CreateCounter<long>(
        "starlights.character.revisions", unit: "{revision}",
        description: "Committed Character revision increments, excluding creation, replays and rejected edits.");

    internal static void Record(string origin, long revision)
    {
        Activity.Current?.SetTag("character.revision", revision);
        _revisions.Add(1, new KeyValuePair<string, object?>("character.edit.origin", origin));
    }
}
