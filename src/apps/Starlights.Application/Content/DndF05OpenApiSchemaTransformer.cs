using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;

namespace Starlights.Application.Content;

// Scope the stricter F05 wire contract to DND-owned schemas. The common
// Character schemas remain unchanged.
internal sealed class DndF05OpenApiSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        var type = Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) ?? context.JsonTypeInfo.Type;
        if (type.Namespace != typeof(DndF05BuildResponse).Namespace)
        {
            return Task.CompletedTask;
        }

        if ((type == typeof(DndPartialResults.SemanticRole) || type == typeof(DndWeaponMasteryKind))
            && schema.Enum is { } values)
        {
            for (var index = values.Count - 1; index >= 0; index--)
            {
                if (values[index] is null)
                {
                    values.RemoveAt(index);
                }
            }
        }

        if (schema.Properties is { } properties)
        {
            schema.AdditionalPropertiesAllowed = false;
            foreach (var property in properties.Values)
            {
                StrictNumbers(property);
            }

            if (type == typeof(FighterAdvancementEditRequest)
                || type == typeof(FighterAbilityIncreaseEditRequest)
                || type == typeof(FighterWieldEditRequest)
                || type == typeof(FighterClearWieldEditRequest)
                || type == typeof(FighterHitPointLevelEditRequest)
                || type == typeof(FighterGainCorrectionRequest)
                || type == typeof(FighterPreviewLifecycleRequest))
            {
                // This is a DND request-only specialization, not a change to the
                // common CharacterContentBinding component used by generic APIs.
                properties["expectedContent"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Object,
                    AdditionalPropertiesAllowed = false,
                    AllOf = [properties["expectedContent"]],
                    Required = new HashSet<string>(StringComparer.Ordinal)
                    {
                        "packId", "packVersion", "characterElementId"
                    },
                    Properties = new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal)
                    {
                        ["packId"] = new OpenApiSchema { Type = JsonSchemaType.String, MinLength = 1 },
                        ["packVersion"] = new OpenApiSchema { Type = JsonSchemaType.String, MinLength = 1 },
                        ["characterElementId"] = new OpenApiSchema { Type = JsonSchemaType.String, MinLength = 1 }
                    }
                };
            }
        }
        return Task.CompletedTask;
    }

    private static void StrictNumbers(IOpenApiSchema value)
    {
        if (value is not OpenApiSchema schema)
        {
            return;
        }

        if (schema.Type is { } type && (type & JsonSchemaType.Integer) != 0)
        {
            schema.Type = type & ~JsonSchemaType.String;
            if (schema.Format == "int32")
            {
                schema.Minimum ??= "-2147483648";
                schema.Maximum ??= "2147483647";
            }
            else if (schema.Format == "int64")
            {
                schema.Minimum ??= "-9223372036854775808";
                schema.Maximum ??= "9223372036854775807";
            }
        }

        if (schema.Items is { } items)
        {
            StrictNumbers(items);
        }
        foreach (var branch in schema.OneOf ?? [])
        {
            StrictNumbers(branch);
        }
        foreach (var branch in schema.AnyOf ?? [])
        {
            StrictNumbers(branch);
        }
    }
}
