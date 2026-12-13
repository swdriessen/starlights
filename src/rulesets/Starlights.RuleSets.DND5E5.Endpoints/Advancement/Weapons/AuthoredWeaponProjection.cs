using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement.Weapons;

internal static class AuthoredWeaponProjection
{
    internal static AuthoredWeaponsResponse Project(CharacterEditState state, AuthoredAdvancementCapabilityProvider provider)
    {
        var build = state.Character.Build!;
        var view = provider.ReadWeapons(build.Composition);
        return new(state.Revision, build.Content,
            view.Offers.Select(item => new AuthoredWeaponOfferResponse(item.OwnedItemId, item.State,
                Reasons(item.Reasons), item.Uses.Select(use => new AuthoredWeaponUseResponse(
                    use.UseId, use.Label, use.HandSets)).ToArray())).ToArray(),
            view.Allocations.Select(item => new AuthoredWeaponAllocationResponse(item.OwnedItemId, item.UseId,
                item.HandIds, item.Valid, Reasons(item.Reasons))).ToArray(),
            view.Attacks.Select(item => new AuthoredWeaponAttackResponse(item.OwnedItemId, item.UseId,
                item.Name, item.State, item.ToHit, item.Damage, Reasons(item.Issues),
                item.Alternatives.Select(alt => new AuthoredWeaponAlternativeResponse(
                    alt.Kind, alt.Source, alt.Condition, alt.Description)).ToArray())).ToArray(),
            Reasons(view.Issues));
    }

    private static CharacterReasonResponse[] Reasons(IReadOnlyList<EligibilityReason> reasons)
    {
        static CharacterReasonSubjectResponse Subject(DiagnosticSubject subject)
        {
            return new(subject.Kind, subject.Id, subject.OriginId);
        }

        return reasons.Select(reason => new CharacterReasonResponse(reason.Code, reason.Message,
            Subject(reason.Subject), reason.Dependencies.Select(Subject).ToArray())).ToArray();
    }

    internal static IResult Problem(int status, string code)
    {
        return Results.Json(new CharacterConflictProblem($"urn:starlights:{code.Replace('.', ':')}",
            "Weapon allocation request failed", status, "The requested operation could not be completed.", code),
            statusCode: status, contentType: "application/problem+json");
    }
}
