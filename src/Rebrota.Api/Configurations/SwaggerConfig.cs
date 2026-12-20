using Microsoft.OpenApi;

namespace Rebrota.Api.Configurations;

/// <summary>
/// Documentação OpenAPI (/swagger/v1/swagger.json): o front e o app geram os tipos e os clientes a partir dela. A tela
/// do Swagger só abre em Development.
/// </summary>
public static class SwaggerConfig
{
    public static IServiceCollection AddSwaggerConfig(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(opcoes =>
        {
            opcoes.SwaggerDoc("v1", new OpenApiInfo { Title = "Rebrota API", Version = "v1" });
            var xml = Path.Combine(AppContext.BaseDirectory, $"{typeof(SwaggerConfig).Assembly.GetName().Name}.xml");
            if (File.Exists(xml)) opcoes.IncludeXmlComments(xml);
            // O que a API sempre manda sai obrigatório e não anulável (o front gera "nome: string")
            opcoes.SupportNonNullableReferenceTypes();
            opcoes.SchemaFilter<ObrigatoriosNoOpenApi>();
            opcoes.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Token de acesso de /api/v1/auth/entrar.",
            });
            opcoes.AddSecurityRequirement(documento => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", documento)] = [],
            });
        });
        return services;
    }
}
