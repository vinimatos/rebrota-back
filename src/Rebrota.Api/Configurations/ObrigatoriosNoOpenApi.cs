using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Rebrota.Api.Configurations;

/// <summary>
/// Põe na lista <c>required</c> do OpenAPI cada propriedade que a API sempre manda: as não anuláveis no C# (tipo de valor
/// sem <c>?</c> e referência marcada como não nula), para o front gerar <c>nome: string</c> no lugar de
/// <c>nome?: string | null</c>. Ficam de fora a anulável, a que some quando nula (<c>JsonIgnore</c> WhenWritingNull) e o
/// parâmetro de record com valor padrão (quem envia pode deixar de fora).
/// </summary>
public sealed class ObrigatoriosNoOpenApi : ISchemaFilter
{
    private static readonly NullabilityInfoContext Nulos = new();

    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema is not OpenApiSchema s || s.Properties is not { Count: > 0 } propriedades) return;
        var tipo = context.Type;
        if (tipo.IsPrimitive || tipo.IsEnum || tipo == typeof(string)) return;

        var comPadrao = ParametrosComPadrao(tipo);
        foreach (var p in tipo.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length > 0 || p.GetCustomAttribute<JsonIgnoreAttribute>() is { } ignorar && ignorar.Condition != JsonIgnoreCondition.Never)
                continue;
            var nome = p.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(p.Name);
            if (!propriedades.ContainsKey(nome) || comPadrao.Contains(p.Name) || !NuncaNula(p)) continue;
            s.Required ??= new HashSet<string>(StringComparer.Ordinal);
            s.Required.Add(nome);
        }
    }

    private static bool NuncaNula(PropertyInfo p)
    {
        if (p.PropertyType.IsValueType) return Nullable.GetUnderlyingType(p.PropertyType) is null;
        return Nulos.Create(p).ReadState == NullabilityState.NotNull;
    }

    /// <summary>Os parâmetros do construtor principal (o do record) que têm valor padrão.</summary>
    private static HashSet<string> ParametrosComPadrao(Type tipo)
    {
        var construtor = tipo.GetConstructors().OrderByDescending(c => c.GetParameters().Length).FirstOrDefault();
        return construtor is null
            ? []
            : [.. construtor.GetParameters().Where(x => x.HasDefaultValue && x.Name is not null).Select(x => x.Name![..1].ToUpperInvariant() + x.Name[1..])];
    }
}
