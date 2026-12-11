using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// O que a ida à fazenda usa além da despesa: os equipamentos da fazenda (veículos e máquinas), os caminhos salvos e os
/// municípios. Equipamento e caminho não se apagam: saem da lista (e voltam). Tudo pela fazenda: o de outra fazenda não
/// aparece nem muda.
/// </summary>
public sealed class RepositorioDeslocamento(FabricaConexao fabrica)
{
    // Equipamentos -----------------------------------------------------------------------------------------------------

    /// <summary>Os equipamentos da fazenda, os da lista primeiro, por nome.</summary>
    public async Task<IReadOnlyList<Equipamento>> EquipamentosAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<LinhaEquipamento>("""
            SELECT id, nome, tipo, combustivel, consumo_km_l AS "ConsumoKmL", ativo FROM equipamento
            WHERE fazenda_id = @fazendaId ORDER BY NOT ativo, lower(nome)
            """, new { fazendaId })).Select(l => l.ParaDominio())];
    }

    /// <summary>Cadastra o equipamento. Nulo quando já há outro com o mesmo nome na lista.</summary>
    public async Task<long?> CadastrarEquipamentoAsync(Guid fazendaId, string nome, TipoEquipamento tipo, Combustivel? combustivel, decimal? consumoKmL,
        Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<long?>("""
            INSERT INTO equipamento (fazenda_id, nome, tipo, combustivel, consumo_km_l, usuario_id)
            VALUES (@fazendaId, @nome, @tipo, @combustivel, @consumoKmL, @usuarioId)
            ON CONFLICT (fazenda_id, lower(btrim(nome))) WHERE ativo DO NOTHING
            RETURNING id
            """, new { fazendaId, nome = nome.Trim(), tipo = tipo.Banco(), combustivel = combustivel?.Banco(), consumoKmL, usuarioId });
    }

    /// <summary>Corrige o equipamento (as viagens já lançadas guardam o que foi usado e não mudam). Falso se não achou ou o nome já existe.</summary>
    public async Task<bool> CorrigirEquipamentoAsync(Guid fazendaId, long id, string nome, TipoEquipamento tipo, Combustivel? combustivel, decimal? consumoKmL,
        Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            return await conexao.ExecuteAsync("""
                UPDATE equipamento SET nome = @nome, tipo = @tipo, combustivel = @combustivel, consumo_km_l = @consumoKmL,
                       atualizado_em = now(), atualizado_por = @usuarioId
                WHERE id = @id AND fazenda_id = @fazendaId
                """, new { id, fazendaId, nome = nome.Trim(), tipo = tipo.Banco(), combustivel = combustivel?.Banco(), consumoKmL, usuarioId }) == 1;
        }
        catch (Npgsql.PostgresException e) when (e.SqlState == Npgsql.PostgresErrorCodes.UniqueViolation)
        {
            return false;
        }
    }

    /// <summary>Tira da lista ou volta para ela. Falso se não achou ou, ao voltar, já há outro com o mesmo nome.</summary>
    public Task<bool> EquipamentoNaListaAsync(Guid fazendaId, long id, bool ativo, Guid usuarioId, CancellationToken cancelamento = default) =>
        NaListaAsync("equipamento", fazendaId, id, ativo, usuarioId, cancelamento);

    // Caminhos ---------------------------------------------------------------------------------------------------------

    /// <summary>Os caminhos da fazenda, os da lista primeiro, por nome.</summary>
    public async Task<IReadOnlyList<Trajeto>> TrajetosAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Trajeto>("""
            SELECT id, origem, municipio_codigo AS "MunicipioCodigo", km_ida AS "KmIda", ativo FROM trajeto
            WHERE fazenda_id = @fazendaId ORDER BY NOT ativo, lower(origem)
            """, new { fazendaId })];
    }

    /// <summary>
    /// Salva o caminho (de onde sai e os km de ida, digitados). Se já há um na lista com o mesmo nome, devolve ele, sem
    /// mudar os km (a correção é pela tela dos caminhos).
    /// </summary>
    public async Task<Trajeto> SalvarTrajetoAsync(Guid fazendaId, string origem, decimal kmIda, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var parametros = new { fazendaId, origem = origem.Trim(), kmIda, usuarioId };
        await conexao.ExecuteAsync("""
            INSERT INTO trajeto (fazenda_id, origem, municipio_codigo, km_ida, usuario_id)
            VALUES (@fazendaId, @origem, (SELECT m.codigo_ibge FROM municipio m JOIN fazenda f ON f.id = @fazendaId
                                          WHERE m.uf = f.uf AND lower(m.nome) = lower(@origem) LIMIT 1), @kmIda, @usuarioId)
            ON CONFLICT (fazenda_id, lower(btrim(origem))) WHERE ativo DO NOTHING
            """, parametros);
        return await conexao.QuerySingleAsync<Trajeto>("""
            SELECT id, origem, municipio_codigo AS "MunicipioCodigo", km_ida AS "KmIda", ativo FROM trajeto
            WHERE fazenda_id = @fazendaId AND ativo AND lower(btrim(origem)) = lower(@origem)
            """, parametros);
    }

    /// <summary>Corrige o nome e os km de ida (as viagens já lançadas guardam os km usados). Falso se não achou ou o nome já existe.</summary>
    public async Task<bool> CorrigirTrajetoAsync(Guid fazendaId, long id, string origem, decimal kmIda, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            return await conexao.ExecuteAsync("""
                UPDATE trajeto SET origem = @origem, km_ida = @kmIda, km_origem = 'digitado', confirmado = true,
                       municipio_codigo = (SELECT m.codigo_ibge FROM municipio m JOIN fazenda f ON f.id = @fazendaId
                                           WHERE m.uf = f.uf AND lower(m.nome) = lower(@origem) LIMIT 1),
                       atualizado_em = now(), atualizado_por = @usuarioId
                WHERE id = @id AND fazenda_id = @fazendaId
                """, new { id, fazendaId, origem = origem.Trim(), kmIda, usuarioId }) == 1;
        }
        catch (Npgsql.PostgresException e) when (e.SqlState == Npgsql.PostgresErrorCodes.UniqueViolation)
        {
            return false;
        }
    }

    public Task<bool> TrajetoNaListaAsync(Guid fazendaId, long id, bool ativo, Guid usuarioId, CancellationToken cancelamento = default) =>
        NaListaAsync("trajeto", fazendaId, id, ativo, usuarioId, cancelamento);

    // Municípios -------------------------------------------------------------------------------------------------------

    /// <summary>Os municípios de um estado, por nome (vazio enquanto a base do IBGE não foi carregada).</summary>
    public async Task<IReadOnlyList<Municipio>> MunicipiosAsync(string uf, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Municipio>(
            "SELECT codigo_ibge AS \"Codigo\", nome, uf FROM municipio WHERE uf = @uf ORDER BY nome", new { uf })];
    }

    private async Task<bool> NaListaAsync(string tabela, Guid fazendaId, long id, bool ativo, Guid usuarioId, CancellationToken cancelamento)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            // A tabela vem só daqui (equipamento ou trajeto), nunca de fora
            return await conexao.ExecuteAsync($"""
                UPDATE {tabela} SET ativo = @ativo, atualizado_em = now(), atualizado_por = @usuarioId
                WHERE id = @id AND fazenda_id = @fazendaId AND ativo <> @ativo
                """, new { id, fazendaId, ativo, usuarioId }) == 1;
        }
        catch (Npgsql.PostgresException e) when (e.SqlState == Npgsql.PostgresErrorCodes.UniqueViolation)
        {
            return false;
        }
    }

    private sealed class LinhaEquipamento
    {
        public long Id { get; set; }
        public string Nome { get; set; } = "";
        public string Tipo { get; set; } = "";
        public string? Combustivel { get; set; }
        public decimal? ConsumoKmL { get; set; }
        public bool Ativo { get; set; }

        public Equipamento ParaDominio() => new(Id, Nome, ValoresBanco.DoBanco<TipoEquipamento>(Tipo),
            Combustivel is null ? null : ValoresBanco.DoBanco<Dominio.Combustivel>(Combustivel), ConsumoKmL, Ativo);
    }
}
