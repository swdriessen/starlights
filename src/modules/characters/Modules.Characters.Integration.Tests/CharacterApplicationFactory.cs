using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Integration;
using Starlights.Integration.Extensions;
using Starlights.Application;
using Starlights.Application.Content;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Integration.Tests.Fixtures;
using Starlights.Modules.FileManagement.Data;
using Starlights.Modules.Identity.Data;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.TEST;

namespace Starlights.Modules.Characters.Integration.Tests;

internal sealed class CharacterApplicationFactory(string directory, bool testRuleset = false,
    Action<IServiceCollection>? configure = null, bool f04Fixture = false,
    bool reconstitutionFailure = false, bool deepEvaluationFixture = false,
    string? sqlCharactersConnectionString = null) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Integration");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<CharactersContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<CharactersContext>>();
            services.AddDbContextFactory<CharactersContext>((provider, options) =>
            {
                if (string.IsNullOrWhiteSpace(sqlCharactersConnectionString))
                {
                    options.UseSqlite($"Data Source={Path.Combine(directory, "characters.db")};Pooling=False");
                }
                else
                {
                    options.UseSqlServer(sqlCharactersConnectionString);
                }

                options.AddInterceptors(provider.GetRequiredService<CharacterOwnershipInterceptor>());
            });
            services.RemoveAll<DbContextOptions<IdentityContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<IdentityContext>>();
            services.AddDbContext<IdentityContext>(options =>
                options.UseSqlite($"Data Source={Path.Combine(directory, "identity.db")};Pooling=False"));
            services.RemoveAll<DbContextOptions<FileManagementContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<FileManagementContext>>();
            services.AddDbContext<FileManagementContext>(options =>
                options.UseSqlite($"Data Source={Path.Combine(directory, "files.db")};Pooling=False"));
            if (testRuleset)
            {
                F05CharacterAdvancementContent.RemoveForTestOnlyRulesetHost(services);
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
                services.RemoveAll<ICharacterRuleset>();
                services.AddSingleton<FailureInjectingCharacterRuleset>();
                services.AddSingleton<ICharacterRuleset>(provider =>
                    provider.GetRequiredService<FailureInjectingCharacterRuleset>());
                services.RemoveAll<CharacterRulesets>();
                services.AddSingleton<CharacterRulesets>();
            }
            if (f04Fixture)
            {
                services.RemoveAll<CharacterContentCatalog>();
                services.AddSingleton(provider =>
                {
                    var assembly = typeof(CharacterApplicationFactory).Assembly;
                    var rulesetAssembly = typeof(Starlights.RuleSets.DND5E5.Rules.Ruleset).Assembly;
                    var catalog = new CharacterContentCatalog(
                        provider.GetRequiredService<ContentPackReader>(),
                        provider.GetRequiredService<RulesetContentRegistry>(),
                        provider.GetRequiredService<CharacterRulesets>(),
                        provider.GetServices<CharacterContentRegistration>(), provider);
                    catalog.AddEmbeddedPack(rulesetAssembly, "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json");
                    catalog.AddEmbeddedPack(assembly, "Starlights.Modules.Characters.Integration.Tests.Fixtures.f04-synthetic.json");
                    if (deepEvaluationFixture)
                    {
                        using var stream = assembly.GetManifestResourceStream(
                            "Starlights.Modules.Characters.Integration.Tests.Fixtures.f04-synthetic.json")
                            ?? throw new InvalidOperationException("The synthetic Character fixture is missing.");
                        using var reader = new StreamReader(stream);
                        catalog.AddPack(CreateDeepEvaluationPack(reader.ReadToEnd()));
                    }

                    return catalog;
                });
            }
            configure?.Invoke(services);
            services.ConfigureIntegrationTelemetry(new IntegrationTelemetryEnvironment());
        });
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

    private static string CreateDeepEvaluationPack(string source)
    {
        var pack = JsonNode.Parse(source)?.AsObject()
            ?? throw new InvalidOperationException("The synthetic Character fixture is invalid.");
        pack["id"] = "fixture-f04-deep-evaluation";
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

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await using var identity = new IdentityContext(new DbContextOptionsBuilder<IdentityContext>()
            .UseSqlite($"Data Source={Path.Combine(directory, "identity.db")};Pooling=False").Options);
        await identity.Database.EnsureCreatedAsync(cancellationToken);
        var charactersOptions = new DbContextOptionsBuilder<CharactersContext>();
        if (string.IsNullOrWhiteSpace(sqlCharactersConnectionString))
        {
            charactersOptions.UseSqlite($"Data Source={Path.Combine(directory, "characters.db")};Pooling=False");
        }
        else
        {
            charactersOptions.UseSqlServer(sqlCharactersConnectionString);
        }

        await using var context = new CharactersContext(charactersOptions.Options);
        if (string.IsNullOrWhiteSpace(sqlCharactersConnectionString))
        {
            await context.Database.EnsureCreatedAsync(cancellationToken);
        }
        else
        {
            await context.Database.MigrateAsync(cancellationToken);
        }
        await using var files = new FileManagementContext(new DbContextOptionsBuilder<FileManagementContext>()
            .UseSqlite($"Data Source={Path.Combine(directory, "files.db")};Pooling=False").Options);
        await files.Database.EnsureCreatedAsync(cancellationToken);
    }

    public HttpClient Browser()
    {
        return CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
    }
}
