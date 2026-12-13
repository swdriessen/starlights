using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.Modules.Characters.Endpoints.Characters.GetCharacterRulesets;

internal static class GetCharacterRulesetsEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/rulesets", (ICharacterWorkflows workflows) => TypedResults.Ok(workflows.Options))
            .WithName("GetCharacterRulesets").WithSummary("List supported content-defined Character creation options.").Produces(401);
    }
}
