using Microsoft.Extensions.Hosting;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.Application.Content;

/// <summary>Fails host startup when a required capability is not paired with its exact content provider.</summary>
internal sealed class CharacterCapabilityStartupValidator(
    IEnumerable<RequiredCapabilityDescriptor> requiredCapabilities,
    IEnumerable<IPersistedCompositionContentValidatorResolver> contentValidatorResolvers,
    IEnumerable<ICharacterCompositionReconcilerResolver> reconcilerResolvers,
    CharacterCapabilityRegistry capabilities,
    ContentPackReader contentReader,
    RulesetContentRegistry contentRulesets,
    IRulesetContentInterpreter<ContentPack> contentInterpreter,
    CharacterRulesets characterRulesets) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var required = requiredCapabilities.ToArray();
        if (characterRulesets.GetRequired("DND5E5") is not IRequiredCompositionContentValidation policy
            || required.Select(descriptor => descriptor.Key).Distinct().Count() != required.Length
            || required.Length != policy.RequiredValidatorKeys.Count
            || !required.Select(descriptor => descriptor.Key).ToHashSet().SetEquals(policy.RequiredValidatorKeys))
        {
            throw Invalid("The application must declare each exact required F05 capability binding once.");
        }

        var resolvers = contentValidatorResolvers.ToArray();
        if (resolvers.Length != 1 || !ReferenceEquals(resolvers[0], capabilities))
        {
            throw Invalid("The application must register exactly one resolver alias to the capability registry.");
        }
        var reconciliation = reconcilerResolvers.ToArray();
        if (reconciliation.Length != 1 || !ReferenceEquals(reconciliation[0], capabilities))
        {
            throw Invalid("The application must register exactly one reconciler resolver alias to the capability registry.");
        }

        foreach (var descriptor in required)
        {
            ValidateRequiredCapability(descriptor);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    private void ValidateRequiredCapability(RequiredCapabilityDescriptor descriptor)
    {
        var provider = capabilities.GetRequired(descriptor.Key);
        var persistedValidator = capabilities.ResolveRequired(descriptor.Key, descriptor.CompositionType);
        if (provider.GetType() != descriptor.ProviderType
            || provider.Key != descriptor.Key
            || !ReferenceEquals(capabilities.Resolve(descriptor.Key.RulesetId, descriptor.Key.Content,
                descriptor.CompositionType), provider.Reconciler)
            || !ReferenceEquals(provider, persistedValidator)
            || !StringComparer.Ordinal.Equals(provider.ExpectedRawPackSha256, descriptor.ExpectedRawPackSha256)
            || !StringComparer.Ordinal.Equals(
                persistedValidator.ValidatedRawPackSha256,
                descriptor.ExpectedRawPackSha256)
            || provider.InterpreterType != descriptor.InterpreterType
            || provider.CompositionType != descriptor.CompositionType
            || !StringComparer.Ordinal.Equals(provider.AdapterId, descriptor.AdapterId)
            || contentInterpreter.GetType() != descriptor.InterpreterType
            || contentRulesets.GetRequired(descriptor.Key.RulesetId).GetType() != descriptor.InterpreterType
            || characterRulesets.GetRequired(descriptor.Key.RulesetId).CompositionType != descriptor.CompositionType
            || characterRulesets.GetRequired(descriptor.Key.RulesetId)
                is not IRequiredCompositionContentValidation policy
            || policy.RequiredValidatorKeys.Count(key => key == descriptor.Key) != 1
            || policy.RequiredValidatorFor(descriptor.Key.Content) != descriptor.Key)
        {
            throw Invalid("The required capability provider, interpreter, composition or adapter mapping is mismatched.");
        }

        using var stream = descriptor.ResourceAssembly.GetManifestResourceStream(descriptor.ResourceName)
            ?? throw Invalid("The required capability content resource is missing.");
        var contextualKey = (characterRulesets.GetRequired(descriptor.Key.RulesetId)
            as IRequiredContextualCompositionContentValidation)?.RequiredContextualValidatorFor(descriptor.Key.Content);
        if (contextualKey is not null
            && (contextualKey != descriptor.Key || persistedValidator is not IContextualPersistedCompositionContentValidator))
        {
            throw Invalid("The required binding needs contextual validation on its same exact provider.");
        }
        var document = contentReader.Read(stream);
        if (document.RulesetId != descriptor.Key.RulesetId
            || document.Id != descriptor.Key.PackId
            || document.Version != descriptor.Key.PackVersion
            || !StringComparer.Ordinal.Equals(document.RawPackSha256, descriptor.ExpectedRawPackSha256)
            || !document.Elements.TryGetValue(descriptor.Key.CharacterElementId, out var characterElement)
            || characterElement.Type != "character")
        {
            throw Invalid("The required capability content identity or raw digest does not match its descriptor.");
        }

        var content = contentInterpreter.Interpret(document);
        if (!content.Elements.TryGetValue("srd521:class:fighter", out var fighter)
            || fighter.Property<FighterAdvancementProperty>() is not { ClassLevels.Count: 20 } advancement
            || advancement.Subclasses.Count != 1
            || !StringComparer.Ordinal.Equals(content.RawPackSha256, descriptor.ExpectedRawPackSha256)
            || !StringComparer.Ordinal.Equals(
                persistedValidator.ValidatedRawPackSha256,
                content.RawPackSha256)
            || provider is not CharacterAdvancementCapabilityProvider dndProvider
            || !dndProvider.Advancement.HasSameDeclarationAs(advancement))
        {
            throw Invalid("The required DND5E5 Fighter advancement provider is not bound to the parsed F05 declaration.");
        }
    }

    private static InvalidOperationException Invalid(string message)
    {
        return new(message);
    }
}
