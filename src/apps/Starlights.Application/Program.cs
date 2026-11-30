using Scalar.AspNetCore;
using Starlights.Modules.Identity;
using Starlights.Modules.FileManagement;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.EventProcessing;
using Starlights.Modules.Characters.Endpoints;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Rules;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.Core.Content;
using Starlights.Modules.Characters.Services.Processing;
using Starlights.Modules.Elements;
using Starlights.Modules.Elements.Data.EntityFramework;
using Starlights.Modules.Elements.Data.EntityFramework.EventProcessing;
using Starlights.Modules.Elements.Endpoints.Installation;
using Starlights.Platform.Components.FastEndpoints;
using Starlights.Platform.Components.Serilog;
using Starlights.Platform.Eventing.EventPublisher;
using Starlights.Platform.Hosting;
using Starlights.Application.Content;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;
using Starlights.RuleSets.DND5E5.Endpoints.Building;
using Microsoft.AspNetCore.OpenApi;

namespace Starlights.Application;

public sealed class Program
{
    public static async Task<int> Main(string[] args)
    {
        var accountCommand = args is ["accounts", ..];
        var builder = WebApplication.CreateBuilder(accountCommand ? [] : args);
        builder.AddServiceDefaults();

        builder.AddIdentityModule();
        builder.Services.AddAuthorization();
        builder.Services.AddOpenApi(options =>
        {
            options.CreateSchemaReferenceId = type => type.Type == typeof(DndAdvancementResponse.Entry)
                ? "DndAdvancementEntry"
                : type.Type == typeof(DndPartialResults.Entry)
                    ? "DndReminderEntry"
                    : OpenApiOptions.CreateDefaultSchemaReferenceId(type);
            options.AddSchemaTransformer<DndF05OpenApiSchemaTransformer>();
        });
        builder.Services.AddValidation();
        builder.Services.AddProblemDetails();

        if (accountCommand)
        {
            await using var operatorHost = builder.Build();
            return await AccountCommands.RunAsync(operatorHost.Services, args[1..]);
        }

        builder.Services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy => policy.AllowAnyHeader().AllowAnyMethod());
        });
        builder.AddFileManagementModule();
        builder.Services.AddSingleton<ICharacterRuleset, Ruleset>();
        builder.Services.AddSingleton<IRulesetContentInterpreter<ContentPack>, ContentPackInterpreter>();
        builder.Services.AddSingleton<IRulesetContentRegistration>(services =>
            services.GetRequiredService<IRulesetContentInterpreter<ContentPack>>());
        builder.Services.AddSingleton<CharacterContentRegistration, CharacterContentRegistration<ContentPack>>();
        builder.Services.AddSingleton<RulesetContentRegistry>();
        builder.Services.AddSingleton<ContentPackReader>();
        builder.Services.AddSingleton<CharacterRulesets>();
        F05CharacterAdvancementContent.AddTo(builder.Services);
        builder.Services.AddSingleton(services =>
        {
            var catalog = new CharacterContentCatalog(
                services.GetRequiredService<ContentPackReader>(),
                services.GetRequiredService<RulesetContentRegistry>(),
                services.GetRequiredService<CharacterRulesets>(),
                services.GetServices<CharacterContentRegistration>(), services);
            catalog.AddEmbeddedPack(typeof(Ruleset).Assembly, "Starlights.RuleSets.DND5E5.Content.srd-5.2.1.json");
            catalog.AddEmbeddedPack(typeof(Ruleset).Assembly, "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json");
            catalog.AddEmbeddedPack(typeof(Ruleset).Assembly, F05CharacterAdvancementContent.ResourceName);
            catalog.AddEmbeddedPack(typeof(Ruleset).Assembly, F05CharacterAdvancementContent.SuccessorResourceName);
            catalog.AddEmbeddedPack(typeof(Ruleset).Assembly, F05CharacterAdvancementContent.WeaponResourceName);
            catalog.AddEmbeddedPack(typeof(Ruleset).Assembly, F05CharacterAdvancementContent.FighterSuccessorResourceName);
            return catalog;
        });
        builder.Services.AddCharacterWorkflows();
        builder.Services.AddDndBuildProjection();
        builder.Services.AddDndAdvancementOptions();
        builder.Services.AddDndWeaponJson();

        // add the platform services and its modules
        builder.AddStarlightsPlatform(options =>
        {
            // characters module
            options.AdditionalAssemblies.Add(typeof(CharactersContext).Assembly);
            options.AdditionalAssemblies.Add(typeof(CharacterEndpoints).Assembly);
            options.AdditionalAssemblies.Add(typeof(RegistrationProcessor).Assembly);
            options.AddEventProcessingComponent();

            // elements module
            options.AdditionalAssemblies.Add(typeof(ElementsModule).Assembly);
            options.AdditionalAssemblies.Add(typeof(ElementsContext).Assembly);
            options.AdditionalAssemblies.Add(typeof(InitializationEndpoint).Assembly);
            options.AddElementsEventProcessingComponent();

            // platform components
            options.AddFastEndpointsComponent();
            options.AddSerilogComponent();
            options.AdditionalAssemblies.Add(typeof(EventPublisherComponent).Assembly);
        });

        var app = builder.Build();

        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseIdentityApiProtection();
        app.MapIdentity();
        app.MapFileManagement();
        app.MapCharacters();
        app.MapDndAdvancementOptions();
        app.MapDndF05Build();
        _ = app.Services.GetRequiredService<CharacterContentCatalog>();
        app.MapDefaultEndpoints();

        if (app.Environment.IsDevelopment() || app.Environment.IsIntegration())
        {
            app.MapOpenApi();
            app.MapScalarApiReference(options =>
            {
                options.Servers = [];

                options.WithTitle("Starlights API")
                    .HideClientButton()
                    .WithClassicLayout()
                    .WithTheme(ScalarTheme.Alternate)
                    .EnableDarkMode()
                    .HideModels()
                    .WithDefaultHttpClient(ScalarTarget.JavaScript, ScalarClient.Fetch);
            });
        }

        // configure the platform and its modules
        app.UseStarlightsPlatform();
        app.UseCors();

        app.UseHttpsRedirection();
        await app.RunAsync();
        return 0;
    }
}
