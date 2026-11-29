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
        if (required.Length != 1)
        {
            throw Invalid("The application must declare exactly one required F05 capability binding.");
        }

        foreach (var descriptor in required)
        {
            ValidateRequiredCapability(descriptor);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private void ValidateRequiredCapability(RequiredCapabilityDescriptor descriptor)
    {
        var provider = capabilities.GetRequired(descriptor.Key);
        if (provider.GetType() != descriptor.ProviderType
            || provider.Key != descriptor.Key
            || !StringComparer.Ordinal.Equals(provider.ExpectedRawPackSha256, descriptor.ExpectedRawPackSha256)
            || provider.InterpreterType != descriptor.InterpreterType
            || provider.CompositionType != descriptor.CompositionType
            || !StringComparer.Ordinal.Equals(provider.AdapterId, descriptor.AdapterId)
            || contentInterpreter.GetType() != descriptor.InterpreterType
            || contentRulesets.GetRequired(descriptor.Key.RulesetId).GetType() != descriptor.InterpreterType
            || characterRulesets.GetRequired(descriptor.Key.RulesetId).CompositionType != descriptor.CompositionType)
        {
            throw Invalid("The required capability provider, interpreter, composition or adapter mapping is mismatched.");
        }

        using var stream = descriptor.ResourceAssembly.GetManifestResourceStream(descriptor.ResourceName)
            ?? throw Invalid("The required capability content resource is missing.");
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
            || provider is not CharacterAdvancementCapabilityProvider dndProvider
            || !dndProvider.Advancement.HasSameDeclarationAs(advancement))
        {
            throw Invalid("The required DND5E5 Fighter advancement provider is not bound to the parsed F05 declaration.");
        }
    }

    private static InvalidOperationException Invalid(string message) => new(message);
}
