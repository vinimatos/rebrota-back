using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// Parâmetros do confinamento: o catálogo (<c>parametro_confinamento</c>) e o histórico dos valores
/// (<c>parametro_confinamento_valor</c>). Cada mudança é uma linha nova; nada se edita nem se apaga. O banco recusa valor
/// fora da faixa do catálogo.
/// </summary>
public sealed class RepositorioParametros(FabricaConexao fabrica)
{
    /// <summary>
    /// O histórico, do mais novo para o mais velho: os valores do sistema e, com a fazenda, também os dela. Com
    /// <paramref name="chave"/>, só os daquele parâmetro.
    /// </summary>
    public async Task<IReadOnlyList<ValorParametro>> HistoricoAsync(Guid? fazendaId, string? chave = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaValor>("""
            SELECT v.id, v.chave, v.fazenda_id, v.valor, v.motivo, u.nome AS usuario, v.criado_em
            FROM parametro_confinamento_valor v JOIN usuario u ON u.id = v.usuario_id
            WHERE (v.fazenda_id IS NULL OR v.fazenda_id = @fazendaId) AND (@chave::text IS NULL OR v.chave = @chave)
            ORDER BY v.criado_em DESC, v.id DESC
            """, new { fazendaId, chave });
        return [.. linhas.Select(l => l.ParaDominio())];
    }

    /// <summary>Os números que valem na fazenda (sem fazenda: os do sistema). Parâmetro nunca mudado fica no padrão do catálogo.</summary>
    public async Task<ParametrosConfinamento> ParametrosAsync(Guid? fazendaId, CancellationToken cancelamento = default) =>
        ParametrosConfinamento.Montar(await HistoricoAsync(fazendaId, null, cancelamento));

    /// <summary>
    /// Grava um valor novo. Sem fazenda: o do sistema (área técnica). Com fazenda: o daquela fazenda; valor nulo volta ao
    /// do sistema. Confira antes com <see cref="CatalogoParametros.ValidarValor"/>: o banco recusa fora da faixa.
    /// </summary>
    public async Task GravarAsync(string chave, Guid? fazendaId, decimal? valor, string? motivo, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            INSERT INTO parametro_confinamento_valor (chave, fazenda_id, valor, motivo, usuario_id)
            VALUES (@chave, @fazendaId, @valor, @motivo, @usuarioId)
            """, new { chave, fazendaId, valor, motivo = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim(), usuarioId });
    }

    /// <summary>O catálogo como está no banco (o teste confere com <see cref="CatalogoParametros.Todos"/>).</summary>
    public async Task<IReadOnlyList<ParametroConfinamento>> CatalogoDoBancoAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaCatalogo>("""
            SELECT chave, grupo, nome, unidade, padrao, minimo, maximo, fonte, a_validar, ordem FROM parametro_confinamento ORDER BY grupo, ordem
            """);
        return [.. linhas.Select(l => l.Parametro())];
    }

    private sealed class LinhaValor
    {
        public long Id { get; init; }
        public string Chave { get; init; } = "";
        public Guid? FazendaId { get; init; }
        public decimal? Valor { get; init; }
        public string? Motivo { get; init; }
        public string Usuario { get; init; } = "";
        public DateTimeOffset CriadoEm { get; init; }

        public ValorParametro ParaDominio() => new(Id, Chave, FazendaId, Valor, Motivo, Usuario, CriadoEm);
    }

    private sealed class LinhaCatalogo
    {
        public string Chave { get; init; } = "";
        public string Grupo { get; init; } = "";
        public string Nome { get; init; } = "";
        public string Unidade { get; init; } = "";
        public decimal Padrao { get; init; }
        public decimal Minimo { get; init; }
        public decimal Maximo { get; init; }
        public string Fonte { get; init; } = "";
        public bool AValidar { get; init; }
        public int Ordem { get; init; }

        public ParametroConfinamento Parametro() =>
            new(Chave, ValoresBanco.DoBanco<GrupoParametro>(Grupo), Nome, Unidade, Padrao, Minimo, Maximo, Fonte, AValidar, Ordem);
    }
}
