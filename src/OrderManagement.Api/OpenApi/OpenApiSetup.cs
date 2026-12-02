using Microsoft.OpenApi;
using OrderManagement.Api.Endpoints;

namespace OrderManagement.Api.OpenApi;

public static class OpenApiSetup
{
    private const string BearerScheme = "Bearer";

    public static IServiceCollection AddApiDocumentation(this IServiceCollection services) =>
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info = new OpenApiInfo
                {
                    Title = "Order Management API",
                    Version = "v1",
                    Description =
                        "Create, retrieve, list and cancel orders. Every endpoint needs a Bearer token; in Development, " +
                        "get one from POST /api/dev/token and paste it in Authorize. Errors use RFC 9457 problem details " +
                        "with a stable 'code' extension.",
                };

                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes[BearerScheme] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    Description = "JWT with a customer_id claim (customers) or the admin role.",
                };
                document.Security ??= [];
                document.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(BearerScheme, document)] = [] });
                return Task.CompletedTask;
            });

            // The endpoint binds the header as optional so it can answer a missing key with a problem response;
            // the contract still documents it as required.
            options.AddOperationTransformer((operation, _, _) =>
            {
                var header = operation.Parameters?
                    .OfType<OpenApiParameter>()
                    .FirstOrDefault(parameter => parameter.In == ParameterLocation.Header && parameter.Name == OrderEndpoints.IdempotencyKeyHeader);
                if (header is not null)
                {
                    header.Required = true;
                    header.Description = "Unique value per order (a UUID is recommended). Repeating it with the same body returns the original order.";
                }

                return Task.CompletedTask;
            });
        });
}
