using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Starlights.Modules.Characters.Endpoints.Building.GetCharacterBuildCapabilities;

internal static class GetCharacterBuildCapabilitiesEndpoint
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/build/capabilities", async Task<IResult> (
            Guid characterId, HttpContext context, ICharacterOwnedSnapshotReader snapshots,
            IEnumerable<ICharacterCapabilityDiscovery> discoveries, CancellationToken cancellationToken) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var state = await snapshots.ReadAsync(characterId, cancellationToken);
            if (state is null)
            {
                return Results.NotFound();
            }

            var build = state.Character.Build
                ?? throw new InvalidOperationException("Capability discovery requires an initialized Character build.");
            var capabilities = discoveries.SelectMany(discovery => discovery.Discover(state)).ToArray();
            if (capabilities.Any(capability => capability is null || string.IsNullOrWhiteSpace(capability.Id)
                    || capability.Version < 1)
                || capabilities.Distinct().Count() != capabilities.Length)
            {
                throw new InvalidOperationException("Character capability discovery is invalid or ambiguous.");
            }

            return Results.Ok(new CharacterCapabilitiesResponse(state.Revision, build.Content,
                Array.AsReadOnly(capabilities)));
        }).WithName("GetCharacterBuildCapabilities")
            .WithSummary("Discover public capabilities for the owned, exact Character build binding.")
            .Produces<CharacterCapabilitiesResponse>().Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }
}
