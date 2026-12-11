using Dapper;
using Npgsql;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// Envio do relatório da consulta por CAR ao produtor (fase 2). O banco confere quem pode enviar, para quem e para qual
/// fazenda, e só deixa o envio mudar para aceito, recusado ou retirado, uma vez cada (nada se apaga).
/// </summary>
public sealed class RepositorioEnvioCar(FabricaConexao fabrica)
{
    private const string Colunas = """
        e.id, e.consulta_id, c.codigo, c.municipio, c.uf, c.consultado_em, e.enviado_por, r.nome AS enviado_por_nome,
        r.perfil AS enviado_por_perfil, e.destinatario_id, d.login AS destinatario_login, e.fazenda_id, f.nome AS fazenda_nome,
        e.pela_fazenda, e.enviado_em, e.aceito_em, e.recusado_em, e.retirado_em, e.retirado_por
        FROM consulta_car_envio e
        JOIN consulta_car c ON c.id = e.consulta_id
        JOIN usuario r ON r.id = e.enviado_por
        JOIN usuario d ON d.id = e.destinatario_id
        LEFT JOIN fazenda f ON f.id = e.fazenda_id
        """;

    /// <summary>O produtor com acesso ativo que entra com este celular (já normalizado); nulo se não há.</summary>
    public async Task<Guid?> ProdutorPeloLoginAsync(string login, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<Guid?>("""
            SELECT id FROM usuario WHERE lower(login) = lower(@login) AND perfil = 'produtor' AND ativo
            """, new { login });
    }

    /// <summary>
    /// Grava o envio. O mesmo formulário (<paramref name="envio"/>) enviado de novo não grava outro; o relatório que já
    /// está com o produtor (aguardando ou aceito) devolve <see cref="ResultadoEnvioCar.JaEstaComEle"/>.
    /// </summary>
    public async Task<ResultadoEnvioCar> EnviarAsync(Guid consultaId, Guid enviadoPor, Guid envio, Guid destinatarioId, Guid? fazendaId,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            await conexao.ExecuteAsync("""
                INSERT INTO consulta_car_envio (consulta_id, enviado_por, envio, destinatario_id, fazenda_id, pela_fazenda)
                VALUES (@consultaId, @enviadoPor, @envio, @destinatarioId, @fazendaId, @fazendaId::uuid IS NOT NULL)
                ON CONFLICT (enviado_por, envio) DO NOTHING
                """, new { consultaId, enviadoPor, envio, destinatarioId, fazendaId });
            return ResultadoEnvioCar.Enviado;
        }
        catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.UniqueViolation && erro.ConstraintName == "ux_consulta_car_envio_vivo")
        {
            return ResultadoEnvioCar.JaEstaComEle;
        }
    }

    public async Task<EnvioCar?> ObterAsync(long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleOrDefaultAsync<Linha>($"SELECT {Colunas} WHERE e.id = @id", new { id });
        return linha?.ParaEnvio();
    }

    /// <summary>Os envios de uma consulta, para quem a fez: os mais novos primeiro.</summary>
    public async Task<IReadOnlyList<EnvioCar>> DaConsultaAsync(Guid consultaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<Linha>($"SELECT {Colunas} WHERE e.consulta_id = @consultaId ORDER BY e.enviado_em DESC, e.id DESC",
            new { consultaId });
        return [.. linhas.Select(l => l.ParaEnvio())];
    }

    /// <summary>Os relatórios esperando a resposta do produtor (aparecem no sino), os mais novos primeiro.</summary>
    public async Task<IReadOnlyList<EnvioCar>> AguardandoAsync(Guid destinatarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<Linha>($"""
            SELECT {Colunas}
            WHERE e.destinatario_id = @destinatarioId AND e.aceito_em IS NULL AND e.recusado_em IS NULL AND e.retirado_em IS NULL
            ORDER BY e.enviado_em DESC, e.id DESC
            """, new { destinatarioId });
        return [.. linhas.Select(l => l.ParaEnvio())];
    }

    /// <summary>Os relatórios aceitos na fazenda e não retirados, os mais novos primeiro.</summary>
    public async Task<IReadOnlyList<EnvioCar>> DaFazendaAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<Linha>($"""
            SELECT {Colunas}
            WHERE e.fazenda_id = @fazendaId AND e.aceito_em IS NOT NULL AND e.retirado_em IS NULL
            ORDER BY c.consultado_em DESC, e.id DESC
            """, new { fazendaId });
        return [.. linhas.Select(l => l.ParaEnvio())];
    }

    /// <summary>
    /// Fazendas do produtor (dono) para receber o relatório, com o que o sistema reconhece: o mesmo CAR aceito antes nela
    /// ou o desenho cruzando o do CAR. As reconhecidas primeiro.
    /// </summary>
    public Task<IReadOnlyList<FazendaParaCar>> FazendasDoProdutorAsync(Guid produtorId, Guid consultaId, CancellationToken cancelamento = default) =>
        FazendasAsync("f.usuario_id = @usuarioId", produtorId, consultaId, cancelamento);

    /// <summary>Fazendas em que o profissional está na equipe (para enviar pela fazenda), com o mesmo reconhecimento.</summary>
    public Task<IReadOnlyList<FazendaParaCar>> FazendasDaEquipeAsync(Guid usuarioId, Guid consultaId, CancellationToken cancelamento = default) =>
        FazendasAsync("EXISTS (SELECT 1 FROM fazenda_acesso a WHERE a.fazenda_id = f.id AND a.usuario_id = @usuarioId AND a.removido_em IS NULL)",
            usuarioId, consultaId, cancelamento);

    private async Task<IReadOnlyList<FazendaParaCar>> FazendasAsync(string filtro, Guid usuarioId, Guid consultaId, CancellationToken cancelamento)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        // Nomes sem sublinhado: o Dapper casa as colunas com os parâmetros do record pelo nome
        var linhas = await conexao.QueryAsync<FazendaParaCar>($"""
            SELECT f.id, f.nome, u.nome AS dononome,
                   EXISTS (SELECT 1 FROM consulta_car_envio e JOIN consulta_car o ON o.id = e.consulta_id
                           WHERE e.fazenda_id = f.id AND o.codigo = c.codigo AND e.aceito_em IS NOT NULL AND e.retirado_em IS NULL) AS mesmocar,
                   CASE WHEN f.geom IS NOT NULL AND ST_Intersects(f.geom, c.geom)
                        THEN round((ST_Area(ST_Intersection(ST_MakeValid(f.geom), c.geom)::geography) / 10000)::numeric, 2)
                        ELSE 0 END AS areaemcomumha
            FROM fazenda f
            JOIN usuario u ON u.id = f.usuario_id
            CROSS JOIN consulta_car c
            WHERE c.id = @consultaId AND {filtro}
            ORDER BY mesmocar DESC, areaemcomumha DESC, f.nome
            """, new { usuarioId, consultaId });
        return [.. linhas];
    }

    /// <summary>O produtor aceita e escolhe a fazenda (a dele; pela fazenda, a que veio escolhida). Falso se não está mais aguardando.</summary>
    public async Task<bool> AceitarAsync(long id, Guid destinatarioId, Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE consulta_car_envio SET aceito_em = now(), fazenda_id = @fazendaId
            WHERE id = @id AND destinatario_id = @destinatarioId AND (fazenda_id IS NULL OR fazenda_id = @fazendaId)
              AND aceito_em IS NULL AND recusado_em IS NULL AND retirado_em IS NULL
              AND EXISTS (SELECT 1 FROM fazenda f WHERE f.id = @fazendaId AND f.usuario_id = @destinatarioId)
            """, new { id, destinatarioId, fazendaId }) == 1;
    }

    public async Task<bool> RecusarAsync(long id, Guid destinatarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE consulta_car_envio SET recusado_em = now()
            WHERE id = @id AND destinatario_id = @destinatarioId AND aceito_em IS NULL AND recusado_em IS NULL AND retirado_em IS NULL
            """, new { id, destinatarioId }) == 1;
    }

    /// <summary>Quem enviou retira (aguardando ou já aceito): some do sino e da fazenda, e a data fica gravada.</summary>
    public async Task<bool> RetirarAsync(long id, Guid enviadoPor, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE consulta_car_envio SET retirado_em = now(), retirado_por = @enviadoPor
            WHERE id = @id AND enviado_por = @enviadoPor AND recusado_em IS NULL AND retirado_em IS NULL
            """, new { id, enviadoPor }) == 1;
    }

    /// <summary>O dono (ou o suporte por ele) tira da fazenda um relatório aceito.</summary>
    public async Task<bool> TirarDaFazendaAsync(long id, Guid fazendaId, Guid quem, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE consulta_car_envio SET retirado_em = now(), retirado_por = @quem
            WHERE id = @id AND fazenda_id = @fazendaId AND aceito_em IS NOT NULL AND retirado_em IS NULL
            """, new { id, fazendaId, quem }) == 1;
    }

    private sealed class Linha
    {
        public long Id { get; init; }
        public Guid ConsultaId { get; init; }
        public string Codigo { get; init; } = "";
        public string? Municipio { get; init; }
        public string Uf { get; init; } = "";
        public DateTimeOffset ConsultadoEm { get; init; }
        public Guid EnviadoPor { get; init; }
        public string EnviadoPorNome { get; init; } = "";
        public string EnviadoPorPerfil { get; init; } = "";
        public Guid DestinatarioId { get; init; }
        public string DestinatarioLogin { get; init; } = "";
        public Guid? FazendaId { get; init; }
        public string? FazendaNome { get; init; }
        public bool PelaFazenda { get; init; }
        public DateTimeOffset EnviadoEm { get; init; }
        public DateTimeOffset? AceitoEm { get; init; }
        public DateTimeOffset? RecusadoEm { get; init; }
        public DateTimeOffset? RetiradoEm { get; init; }
        public Guid? RetiradoPor { get; init; }

        public EnvioCar ParaEnvio() => new()
        {
            Id = Id, ConsultaId = ConsultaId, Codigo = Codigo, Municipio = Municipio, Uf = Uf, ConsultadoEm = ConsultadoEm,
            EnviadoPor = EnviadoPor, EnviadoPorNome = EnviadoPorNome, EnviadoPorPerfil = ValoresBanco.DoBanco<Perfil>(EnviadoPorPerfil),
            DestinatarioId = DestinatarioId, DestinatarioLogin = DestinatarioLogin, FazendaId = FazendaId, FazendaNome = FazendaNome,
            PelaFazenda = PelaFazenda, EnviadoEm = EnviadoEm, AceitoEm = AceitoEm, RecusadoEm = RecusadoEm, RetiradoEm = RetiradoEm,
            RetiradoPor = RetiradoPor,
        };
    }
}
