using Microsoft.OpenApi.Models;
using SaraCdn.ImageTokens;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace SaraCdn.Swagger;

/// Adds the input fields Swagger needs to test this server. The handlers read these headers from HttpContext,
/// so Swagger can't find them on its own. Only used when Swagger is on; it doesn't change how requests are handled.
public class SwaggerTestFieldsFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var relativePath = context.ApiDescription.RelativePath ?? "";

        if (relativePath.StartsWith("__proxy/token"))
        {
            AddParameterIfMissing(operation, CdnHeaderNames.AppKey, ParameterLocation.Header,
                "APP_KEY of this server's environment");
        }

        if (relativePath.StartsWith("Images/"))
        {
            AddParameterIfMissing(operation, "imagePath", ParameterLocation.Path,
                "Path after /Images/, e.g. Products/thumbnail/thumbnail_one/336720089c4648ff8fea88d02429e6b8.png");

            // Uses the token pasted in the "Authorize" button.
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecurityScheme
                {
                    Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = CdnHeaderNames.ImageToken },
                }] = [],
            });
        }
    }

    private static void AddParameterIfMissing(OpenApiOperation operation, string parameterName, ParameterLocation parameterLocation, string description)
    {
        var existingParameter = operation.Parameters.FirstOrDefault(parameter => parameter.Name == parameterName);
        if (existingParameter is not null)
        {
            existingParameter.Description = description;
            return;
        }

        operation.Parameters.Add(new OpenApiParameter
        {
            Name = parameterName,
            In = parameterLocation,
            Required = true,
            Schema = new OpenApiSchema { Type = "string" },
            Description = description,
        });
    }
}
