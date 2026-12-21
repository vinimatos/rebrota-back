using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Rebrota.Api.Infrastructure.Http;

/// <summary>
/// Enum no JSON só pelo nome exato de um dos valores ("Produtor", "gerente": maiúscula e minúscula tanto faz). Recusa
/// número (<c>"perfil": 1</c>), número em texto (<c>"1"</c>), combinação com vírgula (<c>"Produtor, Admin"</c>, que o
/// conversor padrão do .NET lê como a soma dos dois) e espaço sobrando. É o que impede alguém de mandar um papel
/// ou perfil pelo número e cair num valor que a tela nunca oferece. A resposta sai com o nome.
/// </summary>
public sealed class EnumSoPeloNome : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(Conversor<>).MakeGenericType(typeToConvert))!;

    /// <summary>O valor pelo nome exato, ou falso (número, vírgula, espaço, nome que não existe).</summary>
    public static bool TentarLer<T>(string? texto, out T valor) where T : struct, Enum => Nomes<T>.Valores.TryGetValue(texto ?? "", out valor);

    private static class Nomes<T> where T : struct, Enum
    {
        public static readonly FrozenDictionary<string, T> Valores =
            Enum.GetValues<T>().ToFrozenDictionary(v => v.ToString(), v => v, StringComparer.OrdinalIgnoreCase);
    }

    private sealed class Conversor<T> : JsonConverter<T> where T : struct, Enum
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String) throw new JsonException();
            return LerNome(ref reader);
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            writer.WriteStringValue(Nome(value));

        public override T ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            LerNome(ref reader);

        public override void WriteAsPropertyName(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            writer.WritePropertyName(Nome(value));

        private static T LerNome(ref Utf8JsonReader reader) =>
            TentarLer(reader.GetString(), out T valor) ? valor : throw new JsonException();

        // Valor fora do enum nunca vira número na resposta
        private static string Nome(T valor) => Enum.IsDefined(valor) ? valor.ToString() : throw new JsonException();
    }
}

/// <summary>
/// O mesmo para enum na rota e na query (<c>?categoria=boi</c>): o padrão do ASP.NET aceita número e vírgula. Valor
/// fora da lista vira erro de campo (400, "Formato inválido.").
/// </summary>
public sealed class EnumSoPeloNomeNaRota : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var tipo = context.Metadata.UnderlyingOrModelType;
        var doCorpo = context.BindingInfo.BindingSource?.CanAcceptDataFrom(BindingSource.Body) ?? false;
        return tipo.IsEnum && !doCorpo ? (IModelBinder)Activator.CreateInstance(typeof(Leitor<>).MakeGenericType(tipo))! : null;
    }

    private sealed class Leitor<T> : IModelBinder where T : struct, Enum
    {
        public Task BindModelAsync(ModelBindingContext bindingContext)
        {
            ArgumentNullException.ThrowIfNull(bindingContext);
            var recebido = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
            if (recebido == ValueProviderResult.None) return Task.CompletedTask;
            bindingContext.ModelState.SetModelValue(bindingContext.ModelName, recebido);

            var texto = recebido.FirstValue;
            if (string.IsNullOrEmpty(texto) && bindingContext.ModelMetadata.IsReferenceOrNullableType) return Task.CompletedTask;
            if (recebido.Length == 1 && EnumSoPeloNome.TentarLer(texto, out T valor))
                bindingContext.Result = ModelBindingResult.Success(valor);
            else
                bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, "Formato inválido.");
            return Task.CompletedTask;
        }
    }
}
