using System.Data;
using Dapper;

namespace Rebrota.Core.Dados;

/// <summary>Ajustes globais do Dapper. Chamado uma vez na inicialização.</summary>
public static class ConfiguracaoDapper
{
    private static int _configurado;

    public static void Configurar()
    {
        if (Interlocked.Exchange(ref _configurado, 1) == 1) return;

        // Colunas snake_case (nome_fantasia) preenchem propriedades PascalCase (NomeFantasia)
        DefaultTypeMap.MatchNamesWithUnderscores = true;
        SqlMapper.AddTypeHandler(new ManipuladorDateOnly());
        SqlMapper.AddTypeHandler(new ManipuladorDateTimeOffset());
    }

    /// <summary>Colunas <c>date</c> do PostgreSQL ↔ <see cref="DateOnly"/>.</summary>
    private sealed class ManipuladorDateOnly : SqlMapper.TypeHandler<DateOnly>
    {
        public override DateOnly Parse(object value) => value switch
        {
            DateOnly data => data,
            DateTime dataHora => DateOnly.FromDateTime(dataHora),
            _ => throw new DataException($"Não foi possível converter {value.GetType()} em DateOnly."),
        };

        public override void SetValue(IDbDataParameter parameter, DateOnly value)
        {
            parameter.DbType = DbType.Date;
            parameter.Value = value;
        }
    }

    /// <summary>
    /// Colunas <c>timestamptz</c> ↔ <see cref="DateTimeOffset"/>. O Npgsql só grava instantes em UTC,
    /// então o valor é convertido antes de enviar.
    /// </summary>
    private sealed class ManipuladorDateTimeOffset : SqlMapper.TypeHandler<DateTimeOffset>
    {
        public override DateTimeOffset Parse(object value) => value switch
        {
            DateTimeOffset instante => instante,
            DateTime dataHora => new DateTimeOffset(DateTime.SpecifyKind(dataHora, DateTimeKind.Utc)),
            _ => throw new DataException($"Não foi possível converter {value.GetType()} em DateTimeOffset."),
        };

        public override void SetValue(IDbDataParameter parameter, DateTimeOffset value)
        {
            parameter.DbType = DbType.DateTimeOffset;
            parameter.Value = value.ToUniversalTime();
        }
    }
}
