using System.Diagnostics;
using OpenTelemetry;

namespace Starlights.ServiceDefaults;

/// <summary>
/// Removes database error messages from traces, because they can quote private stored values.
/// </summary>
internal sealed class DatabaseErrorProcessor : BaseProcessor<Activity>
{
    private const string _databaseSource = "OpenTelemetry.Instrumentation.EntityFrameworkCore";

    /// <inheritdoc />
    public override void OnEnd(Activity activity)
    {
        if (activity.Source.Name == _databaseSource && activity.Status == ActivityStatusCode.Error)
        {
            activity.SetStatus(ActivityStatusCode.Error);
        }
    }
}
