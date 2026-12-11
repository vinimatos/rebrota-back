using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// A lista de documentos do crédito rural da fazenda (<c>credito_documento</c>): "Já tenho" e "Não preciso", por chave
/// do documento no arquivo de frases. Preferência da fazenda: desfazer apaga a linha.
/// </summary>
public sealed class RepositorioCredito(FabricaConexao fabrica)
{
    private sealed record Linha(string Documento, string Situacao, DateOnly MarcadoEm);

    public async Task<IReadOnlyDictionary<string, MarcaDocumento>> MarcasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<Linha>(
            "SELECT documento, situacao, marcado_em AS MarcadoEm FROM credito_documento WHERE fazenda_id = @fazendaId", new { fazendaId });
        return linhas.ToDictionary(l => l.Documento, l => new MarcaDocumento(ValoresBanco.DoBanco<SituacaoDocumento>(l.Situacao), l.MarcadoEm),
            StringComparer.Ordinal);
    }

    /// <summary>Marca (ou troca a marca de) um documento; marcar de novo atualiza o dia.</summary>
    public async Task MarcarAsync(Guid fazendaId, string documento, SituacaoDocumento situacao, DateOnly hoje, Guid usuarioId,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            INSERT INTO credito_documento (fazenda_id, documento, situacao, marcado_em, usuario_id)
            VALUES (@fazendaId, @documento, @situacao, @hoje, @usuarioId)
            ON CONFLICT (fazenda_id, documento) DO UPDATE
              SET situacao = EXCLUDED.situacao, marcado_em = EXCLUDED.marcado_em, usuario_id = EXCLUDED.usuario_id, criado_em = now()
            """, new { fazendaId, documento, situacao = situacao.Banco(), hoje, usuarioId });
    }

    public async Task DesmarcarAsync(Guid fazendaId, string documento, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("DELETE FROM credito_documento WHERE fazenda_id = @fazendaId AND documento = @documento",
            new { fazendaId, documento });
    }
}
