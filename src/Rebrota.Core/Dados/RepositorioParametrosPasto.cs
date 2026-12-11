using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// Parâmetros do pasto: o catálogo (<c>parametro_pasto</c>) e o histórico dos valores (<c>parametro_pasto_valor</c>). Cada
/// mudança é uma linha nova; nada se edita nem se apaga. O banco recusa valor fora da faixa do catálogo.
/// </summary>
public sealed class RepositorioParametrosPasto(FabricaConexao fabrica)
{
    /// <summary>O histórico, do mais novo para o mais velho (com <paramref name="chave"/>, só o daquele parâmetro).</summary>
    public async Task<IReadOnlyList<ValorParametroPasto>> HistoricoAsync(string? chave = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaValor>("""
            SELECT v.id, v.chave, v.valor, v.motivo, v.fonte, v.provisorio, u.nome AS usuario, v.criado_em
            FROM parametro_pasto_valor v JOIN usuario u ON u.id = v.usuario_id
            WHERE @chave::text IS NULL OR v.chave = @chave
            ORDER BY v.criado_em DESC, v.id DESC
            """, new { chave });
        return [.. linhas.Select(l => new ValorParametroPasto(l.Id, l.Chave, l.Valor, l.Motivo, l.Usuario, l.CriadoEm, l.Fonte, l.Provisorio))];
    }

    /// <summary>Os números que valem agora (parâmetro nunca mudado fica no padrão do catálogo).</summary>
    public async Task<ParametrosPasto> ParametrosAsync(CancellationToken cancelamento = default) =>
        ParametrosPasto.Montar(await HistoricoAsync(null, cancelamento));

    /// <summary>Grava um valor novo. Confira antes com <see cref="CatalogoParametrosPasto.ValidarValor"/>: o banco recusa fora da faixa.</summary>
    public async Task GravarAsync(string chave, decimal valor, string? motivo, string? fonte, bool provisorio, Guid usuarioId,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            INSERT INTO parametro_pasto_valor (chave, valor, motivo, fonte, provisorio, usuario_id) VALUES (@chave, @valor, @motivo, @fonte, @provisorio, @usuarioId)
            """, new
        {
            chave, valor, motivo = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim(), fonte = string.IsNullOrWhiteSpace(fonte) ? null : fonte.Trim(),
            provisorio, usuarioId,
        });
    }

    /// <summary>O catálogo como está no banco (o teste confere com <see cref="CatalogoParametrosPasto.Todos"/>).</summary>
    public async Task<IReadOnlyList<ParametroPasto>> CatalogoDoBancoAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaCatalogo>("""
            SELECT chave, grupo, nome, unidade, padrao, minimo, maximo, fonte, provisorio, ordem FROM parametro_pasto ORDER BY grupo, ordem
            """);
        return [.. linhas.Select(l => new ParametroPasto(l.Chave, ValoresBanco.DoBanco<GrupoParametroPasto>(l.Grupo), l.Nome, l.Unidade, l.Padrao,
            l.Minimo, l.Maximo, l.Fonte, l.Provisorio, l.Ordem))];
    }

    private sealed class LinhaValor
    {
        public long Id { get; init; }
        public string Chave { get; init; } = "";
        public decimal Valor { get; init; }
        public string? Motivo { get; init; }
        public string? Fonte { get; init; }
        public bool Provisorio { get; init; }
        public string Usuario { get; init; } = "";
        public DateTimeOffset CriadoEm { get; init; }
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
        public string? Fonte { get; init; }
        public bool Provisorio { get; init; }
        public int Ordem { get; init; }
    }
}
