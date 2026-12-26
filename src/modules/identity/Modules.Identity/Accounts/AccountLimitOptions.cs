using System.ComponentModel.DataAnnotations;

namespace Starlights.Modules.Identity.Accounts;

internal sealed class AccountLimitOptions
{
    internal const string SectionName = "Identity:Limits";

    [Range(1, int.MaxValue)]
    public int RequestsPerMinute { get; set; } = 30;

    [Range(1, int.MaxValue)]
    public int MessagesPerAddress { get; set; } = 5;

    [Range(typeof(TimeSpan), "00:00:01", "1.00:00:00")]
    public TimeSpan MessageWindow { get; set; } = TimeSpan.FromMinutes(15);
}
