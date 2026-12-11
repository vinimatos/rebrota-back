using Dapper;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>Teste no passado de um modelo numa área, com o nome da área para a área técnica.</summary>
public sealed record AvaliacaoDaArea(string AreaNome, AvaliacaoParaGravar Avaliacao, DateTimeOffset GravadoEm);

/// <summary>Previsões e testes dos modelos do pipeline (tabelas previsao_modelo e avaliacao_modelo).</summary>
public sealed class RepositorioModelos(FabricaConexao fabrica)
{
    /// <summary>Grava previsões e testes; reenviar os mesmos arquivos atualiza, sem duplicar. Devolve (previsões, testes) gravados.</summary>
    public async Task<(int Previsoes, int Avaliacoes)> GravarAsync(PlanoModelo plano, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var p = plano.Previsoes;
        var previsoes = p.Count == 0 ? 0 : await conexao.ExecuteAsync("""
            INSERT INTO previsao_modelo (area_id, modelo, alvo, data_base, horizonte_dias, p10, p50, p90)
            SELECT * FROM unnest(@areas::uuid[], @modelos::text[], @alvos::text[], @datas::date[], @horizontes::int[],
                                 @p10::float8[], @p50::float8[], @p90::float8[])
            ON CONFLICT (area_id, modelo, alvo, data_base, horizonte_dias) DO UPDATE
              SET p10 = excluded.p10, p50 = excluded.p50, p90 = excluded.p90, gravado_em = now()
            """, new
        {
            areas = p.Select(x => x.AreaId).ToArray(),
            modelos = p.Select(x => x.Linha.Modelo).ToArray(),
            alvos = p.Select(x => x.Linha.Alvo.Banco()).ToArray(),
            datas = p.Select(x => x.Linha.DataBase.ToDateTime(TimeOnly.MinValue)).ToArray(),
            horizontes = p.Select(x => x.Linha.HorizonteDias).ToArray(),
            p10 = p.Select(x => x.Linha.P10).ToArray(),
            p50 = p.Select(x => x.Linha.P50).ToArray(),
            p90 = p.Select(x => x.Linha.P90).ToArray(),
        }, transacao);
        var a = plano.Avaliacoes;
        var avaliacoes = a.Count == 0 ? 0 : await conexao.ExecuteAsync("""
            INSERT INTO avaliacao_modelo (area_id, modelo, alvo, horizonte_dias, testes, erro_modelo, erro_referencia, cobertura, inicio, fim)
            SELECT * FROM unnest(@areas::uuid[], @modelos::text[], @alvos::text[], @horizontes::int[], @testes::int[],
                                 @erros::float8[], @referencias::float8[], @coberturas::float8[], @inicios::date[], @fins::date[])
            ON CONFLICT (area_id, modelo, alvo, horizonte_dias) DO UPDATE
              SET testes = excluded.testes, erro_modelo = excluded.erro_modelo, erro_referencia = excluded.erro_referencia,
                  cobertura = excluded.cobertura, inicio = excluded.inicio, fim = excluded.fim, gravado_em = now()
            """, new
        {
            areas = a.Select(x => x.AreaId).ToArray(),
            modelos = a.Select(x => x.Linha.Modelo).ToArray(),
            alvos = a.Select(x => x.Linha.Alvo.Banco()).ToArray(),
            horizontes = a.Select(x => x.Linha.HorizonteDias).ToArray(),
            testes = a.Select(x => x.Linha.Testes).ToArray(),
            erros = a.Select(x => x.Linha.ErroModelo).ToArray(),
            referencias = a.Select(x => x.Linha.ErroReferencia).ToArray(),
            coberturas = a.Select(x => x.Linha.Cobertura).ToArray(),
            inicios = a.Select(x => x.Linha.Inicio.ToDateTime(TimeOnly.MinValue)).ToArray(),
            fins = a.Select(x => x.Linha.Fim.ToDateTime(TimeOnly.MinValue)).ToArray(),
        }, transacao);
        await transacao.CommitAsync(cancelamento);
        return (previsoes, avaliacoes);
    }

    /// <summary>Os testes de todos os modelos nas áreas da fazenda, por área, modelo, alvo e prazo.</summary>
    public async Task<IReadOnlyList<AvaliacaoDaArea>> AvaliacoesAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaBanco>("""
            SELECT m.area_id, a.nome AS area_nome, m.modelo, m.alvo, m.horizonte_dias, m.testes, m.erro_modelo, m.erro_referencia,
                   m.cobertura, m.inicio, m.fim, m.gravado_em
            FROM avaliacao_modelo m JOIN area a ON a.id = m.area_id
            WHERE a.fazenda_id = @fazendaId
            ORDER BY lower(a.nome), m.modelo, m.alvo, m.horizonte_dias
            """, new { fazendaId });
        return [.. linhas.Select(l => new AvaliacaoDaArea(l.AreaNome, new AvaliacaoParaGravar(l.AreaId,
            new LinhaAvaliacao(0, l.Modelo, Enum.Parse<AlvoModelo>(l.Alvo, ignoreCase: true), "", l.HorizonteDias, l.Testes,
                l.ErroModelo, l.ErroReferencia, l.Cobertura, l.Inicio, l.Fim)), l.GravadoEm))];
    }

    /// <summary>
    /// A previsão mais recente (maior data base) de cada modelo, alvo e prazo nas áreas da fazenda. O que vai para
    /// a tela passa antes pelo portão (<see cref="PortaoDoModelo.Liberadas"/>).
    /// </summary>
    public async Task<IReadOnlyList<PrevisaoParaGravar>> MaisRecentesAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<PrevisaoBanco>("""
            SELECT DISTINCT ON (p.area_id, p.modelo, p.alvo, p.horizonte_dias)
                   p.area_id, p.modelo, p.alvo, p.data_base, p.horizonte_dias, p.p10, p.p50, p.p90
            FROM previsao_modelo p JOIN area a ON a.id = p.area_id
            WHERE a.fazenda_id = @fazendaId AND a.ativa
            ORDER BY p.area_id, p.modelo, p.alvo, p.horizonte_dias, p.data_base DESC
            """, new { fazendaId });
        return [.. linhas.Select(l => new PrevisaoParaGravar(l.AreaId, new LinhaPrevisao(0, l.Modelo,
            Enum.Parse<AlvoModelo>(l.Alvo, ignoreCase: true), "", l.DataBase, l.HorizonteDias, l.P10, l.P50, l.P90)))];
    }

    // Classes com propriedades (não records posicionais): o Dapper preenche DateOnly pelo manipulador de tipo
    private sealed class LinhaBanco
    {
        public Guid AreaId { get; init; }
        public string AreaNome { get; init; } = "";
        public string Modelo { get; init; } = "";
        public string Alvo { get; init; } = "";
        public int HorizonteDias { get; init; }
        public int Testes { get; init; }
        public double ErroModelo { get; init; }
        public double ErroReferencia { get; init; }
        public double Cobertura { get; init; }
        public DateOnly Inicio { get; init; }
        public DateOnly Fim { get; init; }
        public DateTimeOffset GravadoEm { get; init; }
    }

    private sealed class PrevisaoBanco
    {
        public Guid AreaId { get; init; }
        public string Modelo { get; init; } = "";
        public string Alvo { get; init; } = "";
        public DateOnly DataBase { get; init; }
        public int HorizonteDias { get; init; }
        public double P10 { get; init; }
        public double P50 { get; init; }
        public double P90 { get; init; }
    }
}
