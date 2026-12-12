using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>Registers the authored advancement options query contract.</summary>
public static class AuthoredOptionsOpenApiRegistration
{
    /// <summary>Configures the mapped authored options operation's query parameters.</summary>
    public static void AddAuthoredAdvancementOptions(this IServiceCollection services)
    {
        if (services.Any(service => service.ServiceType == typeof(RegistrationMarker)))
        {
            throw new InvalidOperationException("DND authored advancement options are already registered.");
        }

        services.AddSingleton(new RegistrationMarker());
        services.Configure<OpenApiOptions>("v1", options =>
        {
            options.AddOperationTransformer((operation, context, _) =>
            {
                if (context.Description.ActionDescriptor.EndpointMetadata
                    .OfType<AuthoredAdvancementEndpoints.AuthoredOptionsMetadata>().Any())
                {
                    foreach (var parameter in operation.Parameters ?? [])
                    {
                        if (parameter is not OpenApiParameter concrete || parameter.In != ParameterLocation.Query
                            || parameter.Schema is not OpenApiSchema schema)
                        {
                            continue;
                        }
                        concrete.Required = true;
                        schema.Type = parameter.Name == "entryId" ? JsonSchemaType.String : JsonSchemaType.Integer;
                        schema.Format = parameter.Name switch
                        {
                            "entryId" => "uuid",
                            "targetLevel" => "int32",
                            "expectedRevision" => "int64",
                            _ => null
                        };
                        if (parameter.Name == "targetLevel") { schema.Minimum = "1"; schema.Maximum = "20"; }
                        if (parameter.Name == "expectedRevision") { schema.Minimum = "0"; }
                        schema.AnyOf?.Clear();
                        schema.OneOf?.Clear();
                    }
                }
                return Task.CompletedTask;
            });
        });
    }

    private sealed class RegistrationMarker;
}
