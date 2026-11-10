using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

// Tài liệu OpenAPI (Swagger) là hợp đồng frontend sinh kiểu TypeScript (`npm run api:fetch && npm run api:types`).
// - Bearer JWT để thử API cần đăng nhập trong Swagger UI.
// - Kiểu tham chiếu không có '?' không bị khai nullable (SupportNonNullableReferenceTypes).
// - Schema chỉ dùng ở kết quả trả về: mọi thuộc tính luôn có trong JSON → khai "required" (ResponseRequiredPropertiesFilter).
public static class ApiDocumentationRegistration
{
    public static IServiceCollection AddApiDocumentation(this IServiceCollection services) =>
        services.AddSwaggerGen(options =>
        {
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "JWT Authorization header using the Bearer scheme."
            });

            options.AddSecurityRequirement(document =>
                new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("Bearer", document)] = []
                });

            options.SupportNonNullableReferenceTypes();
            options.DocumentFilter<ResponseRequiredPropertiesFilter>();
        });
}

// Schema không với tới được từ body / tham số request nào (chỉ xuất hiện trong kết quả): mọi thuộc tính → "required".
// Backend luôn ghi đủ thuộc tính (cả giá trị null) nên kiểu sinh ra là `field: T` / `field: T | null`, không có `field?:`.
// Input: tài liệu OpenAPI đầy đủ → Output: Required của schema chỉ-trả-về. Schema request giữ nguyên (client bỏ được trường có mặc định).
public sealed class ResponseRequiredPropertiesFilter : IDocumentFilter
{
    public void Apply(OpenApiDocument document, DocumentFilterContext context)
    {
        var components = document.Components?.Schemas;
        if (components == null)
            return;

        var requestSchemas = new HashSet<string>();
        foreach (var operation in document.Paths.Values.SelectMany(p => p.Operations?.Values.AsEnumerable() ?? []))
        {
            foreach (var media in operation.RequestBody?.Content?.Values ?? [])
                Visit(media.Schema, components, requestSchemas);
            foreach (var parameter in operation.Parameters ?? [])
                Visit(parameter.Schema, components, requestSchemas);
        }

        foreach (var (id, schema) in components)
        {
            if (requestSchemas.Contains(id) || schema is not OpenApiSchema { Properties.Count: > 0 } target)
                continue;
            target.Required ??= new HashSet<string>();
            foreach (var name in target.Properties.Keys)
                target.Required.Add(name);
        }
    }

    private static void Visit(IOpenApiSchema? schema, IDictionary<string, IOpenApiSchema> components, HashSet<string> seen)
    {
        if (schema == null)
            return;
        if (schema is OpenApiSchemaReference reference)
        {
            var id = reference.Reference.Id;
            if (id == null || !seen.Add(id) || !components.TryGetValue(id, out var target))
                return;
            schema = target;
        }

        foreach (var child in schema.Properties?.Values ?? [])
            Visit(child, components, seen);
        Visit(schema.Items, components, seen);
        Visit(schema.AdditionalProperties, components, seen);
        foreach (var child in (schema.AllOf ?? []).Concat(schema.OneOf ?? []).Concat(schema.AnyOf ?? []))
            Visit(child, components, seen);
    }
}
