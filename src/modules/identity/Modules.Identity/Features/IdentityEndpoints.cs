using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Identity.Features.Antiforgery;
using Starlights.Modules.Identity.Features.ChangeEmail;
using Starlights.Modules.Identity.Features.ChangePassword;
using Starlights.Modules.Identity.Features.ConfirmEmail;
using Starlights.Modules.Identity.Features.ConfirmEmailChange;
using Starlights.Modules.Identity.Features.ForgotPassword;
using Starlights.Modules.Identity.Features.Register;
using Starlights.Modules.Identity.Features.ResendConfirmation;
using Starlights.Modules.Identity.Features.ResetPassword;
using Starlights.Modules.Identity.Features.Session;
using Starlights.Modules.Identity.Features.SignIn;
using Starlights.Modules.Identity.Features.SignOut;

namespace Starlights.Modules.Identity.Features;

internal static class IdentityEndpoints
{
    internal static void MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/identity").WithTags("Identity");

        GetAntiforgeryTokenEndpoint.Map(group);
        SignInEndpoint.Map(group);
        GetSessionEndpoint.Map(group);
        SignOutEndpoint.Map(group);
        RegisterEndpoint.Map(group);
        ConfirmEmailEndpoint.Map(group);
        ResendConfirmationEndpoint.Map(group);
        ForgotPasswordEndpoint.Map(group);
        ResetPasswordEndpoint.Map(group);
        ChangePasswordEndpoint.Map(group);
        ChangeEmailEndpoint.Map(group);
        ConfirmEmailChangeEndpoint.Map(group);
    }
}
