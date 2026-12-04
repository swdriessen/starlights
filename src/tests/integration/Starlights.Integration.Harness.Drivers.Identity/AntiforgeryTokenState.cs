using Starlights.Modules.Identity.Features.Antiforgery;

namespace Starlights.Integration.Drivers.Identity;

internal sealed class AntiforgeryTokenState
{
    public SemaphoreSlim Gate { get; } = new(1, 1);

    public AntiforgeryResponse? Token { get; set; }
}
