using Dapper;

namespace Rebrota.Core.Dados;

/// <summary>
/// Privacidade (LGPD): o aceite do termo, a limpeza do histórico de acessos com mais de 6 meses e os dados da fazenda
/// para o produtor baixar.
/// </summary>
public sealed class RepositorioPrivacidade(FabricaConexao fabrica)
{
    /// <summary>
    /// Tabelas com fazenda_id que entram no "baixar meus dados" (as colunas de foto e de arquivo ficam de fora: são grandes e a pessoa
    /// as vê na tela). Lista fechada, escrita aqui: o nome da tabela nunca vem de fora.
    /// </summary>
    private static readonly string[] TabelasDaFazenda =
    [
        "lote", "racao_compra", "racao_contagem", "racao_saida", "custo_fixo", "despesa", "evento_saude", "remedio", "estrutura",
        "ocorrencia_estrutura", "carro_pipa", "venda", "reserva_campo", "analise_agua", "chuva_diaria", "animal", "pesagem_animal", "medicao_agua", "protocolo", "vedacao", "escore_corporal",
        "curral", "parametro_confinamento_valor", "ingrediente", "ingrediente_preco", "ciclo_confinamento",
        "lote_conta", "solo_pasto", "exame_solo", "exame_solo_pasto",
    ];

    public async Task<bool> AceitouAsync(Guid usuarioId, string versao, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM aceite_termo WHERE usuario_id = @usuarioId AND versao = @versao)", new { usuarioId, versao });
    }

    public async Task AceitarAsync(Guid usuarioId, string versao, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("INSERT INTO aceite_termo (usuario_id, versao) VALUES (@usuarioId, @versao) ON CONFLICT DO NOTHING",
            new { usuarioId, versao });
    }

    /// <summary>Apaga o histórico de acessos com mais de 6 meses; devolve quantos saíram.</summary>
    public async Task<int> LimparAcessosAntigosAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<int>("SELECT limpar_acessos_antigos()");
    }

    /// <summary>
    /// Os dados da fazenda num JSON: a fazenda, as áreas (sem o desenho), e cada tabela da lista com as linhas dela (sem fotos),
    /// além das pesagens e dos lugares dos lotes.
    /// </summary>
    public async Task<string> ExportarAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var partes = new List<string>
        {
            "'fazenda', (SELECT to_jsonb(f) - 'geom' FROM fazenda f WHERE f.id = @fazendaId)",
            "'areas', (SELECT coalesce(jsonb_agg(to_jsonb(a) - 'geom' ORDER BY a.nome), '[]') FROM area a WHERE a.fazenda_id = @fazendaId)",
            "'pesagens_dos_lotes', (SELECT coalesce(jsonb_agg(to_jsonb(p) ORDER BY p.data), '[]') FROM pesagem p JOIN lote l ON l.id = p.lote_id WHERE l.fazenda_id = @fazendaId)",
            "'lugares_dos_lotes', (SELECT coalesce(jsonb_agg(to_jsonb(x) ORDER BY x.desde), '[]') FROM lote_local x JOIN lote l ON l.id = x.lote_id WHERE l.fazenda_id = @fazendaId)",
            "'o_que_os_lotes_comem', (SELECT coalesce(jsonb_agg(to_jsonb(s) ORDER BY s.desde), '[]') FROM suplemento s JOIN lote l ON l.id = s.lote_id WHERE l.fazenda_id = @fazendaId)",
            "'dietas_dos_ciclos', (SELECT coalesce(jsonb_agg(to_jsonb(d) || jsonb_build_object('alimentos', (SELECT coalesce(jsonb_agg(to_jsonb(i) - 'dieta_id'), '[]') FROM dieta_item i WHERE i.dieta_id = d.id)) ORDER BY d.ciclo_id, d.id), '[]') FROM dieta d JOIN ciclo_confinamento c ON c.id = d.ciclo_id WHERE c.fazenda_id = @fazendaId)",
            "'tratos_dos_ciclos', (SELECT coalesce(jsonb_agg(to_jsonb(t) - 'envio' || jsonb_build_object('alimentos', (SELECT coalesce(jsonb_agg(to_jsonb(i) - 'trato_id'), '[]') FROM trato_item i WHERE i.trato_id = t.id)) ORDER BY t.ciclo_id, t.data), '[]') FROM trato t JOIN ciclo_confinamento c ON c.id = t.ciclo_id WHERE c.fazenda_id = @fazendaId)",
        };
        partes.AddRange(TabelasDaFazenda.Select(t =>
            $"'{t}', (SELECT coalesce(jsonb_agg(to_jsonb(x) - 'foto' - 'arquivo' - 'envio'), '[]') FROM {t} x WHERE x.fazenda_id = @fazendaId)"));
        return await conexao.ExecuteScalarAsync<string>($"SELECT jsonb_pretty(jsonb_build_object({string.Join(", ", partes)}))", new { fazendaId })
            ?? "{}";
    }
}
