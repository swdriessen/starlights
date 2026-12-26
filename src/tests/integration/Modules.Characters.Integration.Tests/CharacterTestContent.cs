using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Application;
using Starlights.Application.Content;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Integration.Tests;
using Modules.Characters.Integration.Tests.Fixtures;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.TEST;

namespace Modules.Characters.Integration.Tests;

internal static class CharacterTestContent
{
    public static void ConfigureServices(IServiceCollection services, bool testRuleset = false,
        Action<IServiceCollection>? configure = null, bool f04Fixture = false,
        bool reconstitutionFailure = false, bool deepEvaluationFixture = false,
        bool replaceWithDeepEvaluationFixture = false)
    {
        if (testRuleset)
        {
            AuthoredCapabilityContent.RemoveForTestOnlyRulesetHost(services);
            services.AddSingleton<IPersistedCompositionContentValidatorResolver,
                RejectingPersistedCompositionContentValidatorResolver>();
            services.RemoveAll<ICharacterRuleset>();
            services.AddSingleton<ICharacterRuleset, TestRuleset>();
            services.RemoveAll<CharacterRulesets>();
            services.AddSingleton<CharacterRulesets>();
            services.RemoveAll<IRulesetContentRegistration>();
            foreach (var descriptor in services.Where(descriptor =>
                descriptor.ServiceType.IsGenericType
                && descriptor.ServiceType.GetGenericTypeDefinition() == typeof(IRulesetContentInterpreter<>)).ToArray())
            {
                services.Remove(descriptor);
            }
            services.AddSingleton<TestContentPackInterpreter>();
            services.AddSingleton<IRulesetContentInterpreter<TestContentPack>>(provider =>
                provider.GetRequiredService<TestContentPackInterpreter>());
            services.AddSingleton<IRulesetContentRegistration>(provider =>
                provider.GetRequiredService<IRulesetContentInterpreter<TestContentPack>>());
            services.RemoveAll<CharacterContentRegistration>();
            services.AddSingleton<CharacterContentRegistration,
                CharacterContentRegistration<TestContentPack>>();
            services.RemoveAll<RulesetContentRegistry>();
            services.AddSingleton<RulesetContentRegistry>();
            services.RemoveAll<ContentPackReader>();
            services.AddSingleton<ContentPackReader>();
            services.RemoveAll<CharacterContentCatalog>();
            services.AddSingleton(provider =>
            {
                var catalog = new CharacterContentCatalog(
                    provider.GetRequiredService<ContentPackReader>(),
                    provider.GetRequiredService<RulesetContentRegistry>(),
                    provider.GetRequiredService<CharacterRulesets>(),
                    provider.GetServices<CharacterContentRegistration>(), provider);
                using var stream = typeof(TestRuleset).Assembly.GetManifestResourceStream(
                    "Starlights.RuleSets.TEST.Content.test.json")
                    ?? throw new InvalidOperationException("The TEST fixture content resource is missing.");
                using var reader = new StreamReader(stream);
                var source = reader.ReadToEnd();
                var legacyTestPack = source.Replace("\"version\": \"1.0.0\"", "\"version\": \"0.1.0\"",
                    StringComparison.Ordinal);
                if (legacyTestPack == source)
                {
                    throw new InvalidOperationException("The TEST fixture content version was not updated.");
                }

                catalog.AddPack(legacyTestPack);
                return catalog;
            });
        }
        if (reconstitutionFailure)
        {
            AuthoredCapabilityContent.RemoveForTestOnlyRulesetHost(services);
            services.AddSingleton<IPersistedCompositionContentValidatorResolver,
                RejectingPersistedCompositionContentValidatorResolver>();
            services.AddSingleton<ICharacterCompositionReconcilerResolver,
                NoCharacterCompositionReconcilerResolver>();
            services.RemoveAll<ICharacterRuleset>();
            if (testRuleset)
            {
                services.AddSingleton<FailureInjectingCharacterRuleset>(
                    new FailureInjectingCharacterRuleset(new TestRuleset()));
                services.AddSingleton<ICharacterRuleset>(provider =>
                    provider.GetRequiredService<FailureInjectingCharacterRuleset>());
            }
            else
            {
                services.AddSingleton<FailureInjectingCharacterRuleset>();
                services.AddSingleton<ICharacterRuleset>(provider =>
                    provider.GetRequiredService<FailureInjectingCharacterRuleset>());
            }
            services.RemoveAll<CharacterRulesets>();
            services.AddSingleton<CharacterRulesets>();
        }
        if (f04Fixture)
        {
            services.RemoveAll<CharacterContentCatalog>();
            services.AddSingleton(provider =>
            {
                var assembly = typeof(CharacterTestContent).Assembly;
                var catalog = reconstitutionFailure
                    ? CreateF04TestCatalog(provider)
                    : Starlights.Application.Program.CreateCharacterContentCatalog(provider);
                if (!replaceWithDeepEvaluationFixture)
                {
                    catalog.AddEmbeddedPack(assembly, "Starlights.Modules.Characters.Integration.Tests.Fixtures.f04-synthetic.json");
                }
                if (deepEvaluationFixture || replaceWithDeepEvaluationFixture)
                {
                    using var stream = assembly.GetManifestResourceStream(
                        "Starlights.Modules.Characters.Integration.Tests.Fixtures.f04-synthetic.json")
                        ?? throw new InvalidOperationException("The synthetic Character fixture is missing.");
                    using var reader = new StreamReader(stream);
                    catalog.AddPack(CreateDeepEvaluationPack(reader.ReadToEnd(), replaceWithDeepEvaluationFixture));
                }

                return catalog;
            });
        }
        configure?.Invoke(services);
    }

    private static CharacterContentCatalog CreateF04TestCatalog(IServiceProvider provider)
    {
        var catalog = new CharacterContentCatalog(
            provider.GetRequiredService<ContentPackReader>(),
            provider.GetRequiredService<RulesetContentRegistry>(),
            provider.GetRequiredService<CharacterRulesets>(),
            provider.GetServices<CharacterContentRegistration>(), provider);
        catalog.AddEmbeddedPack(typeof(Starlights.RuleSets.DND5E5.Rules.Ruleset).Assembly,
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json");
        return catalog;
    }

    private sealed class RejectingPersistedCompositionContentValidatorResolver
        : IPersistedCompositionContentValidatorResolver
    {
        public IPersistedCompositionContentValidator ResolveRequired(
            CharacterCapabilityKey key,
            Type expectedCompositionType)
        {
            throw new CompositionContentValidatorConfigurationException(
                        "The policy-free TEST integration host has no production persisted-content providers.");
        }
    }

    private sealed class NoCharacterCompositionReconcilerResolver : ICharacterCompositionReconcilerResolver
    {
        public ICharacterCompositionReconciler? Resolve(
            string rulesetId, CharacterContentBinding content, Type compositionType)
        {
            return null;
        }
    }

    private static string CreateDeepEvaluationPack(string source, bool retainIdentity)
    {
        var pack = JsonNode.Parse(source)?.AsObject()
            ?? throw new InvalidOperationException("The synthetic Character fixture is invalid.");
        if (!retainIdentity)
        {
            pack["id"] = "fixture-f04-deep-evaluation";
        }
        pack["name"] = "F04 Deep Evaluation Test Fixture";
        var elements = pack["elements"]?.AsArray()
            ?? throw new InvalidOperationException("The synthetic Character fixture has no Elements.");
        var root = elements.Single(element => element?["id"]?.GetValue<string>() == "fixture:character:root")
            ?.AsObject() ?? throw new InvalidOperationException("The synthetic Character root is missing.");
        var rootRules = root["rules"]?.AsArray()
            ?? throw new InvalidOperationException("The synthetic Character root has no Rules.");
        rootRules.Add(new JsonObject
        {
            ["id"] = "deep-evaluation",
            ["kind"] = "grant",
            ["target"] = "fixture:deep:0"
        });

        for (var index = 0; index <= 30; index++)
        {
            var rules = new JsonArray();
            if (index < 30)
            {
                rules.Add(new JsonObject
                {
                    ["id"] = $"next-{index}",
                    ["kind"] = "grant",
                    ["target"] = $"fixture:deep:{index + 1}"
                });
            }

            elements.Add(new JsonObject
            {
                ["id"] = $"fixture:deep:{index}",
                ["name"] = $"Deep fixture node {index}",
                ["type"] = "feature",
                ["ruleset"] = "DND5E5",
                ["source"] = "source:one",
                ["rules"] = rules
            });
        }

        return pack.ToJsonString();
    }

}
