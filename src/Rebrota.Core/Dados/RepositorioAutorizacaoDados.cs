using Dapper;
using Npgsql;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// Autorização do produtor para o agente de crédito ver os dados da fazenda (fase 3 da consulta por CAR) e o registro do
/// que ele abriu. O banco confere quem pede, quem autoriza, o prazo e as partes, e só deixa a autorização mudar para
/// aceita, recusada, tirada ou renovada, uma vez cada (nada se apaga).
/// </summary>
public sealed class RepositorioAutorizacaoDados(FabricaConexao fabrica)
{
    private const string Colunas = """
        a.id, a.profissional_id, p.nome AS profissional_nome, p.login AS profissional_login, a.produtor_id, d.nome AS produtor_nome,
        d.login AS produtor_login, a.fazenda_id, f.nome AS fazenda_nome, f.municipio AS fazenda_municipio, a.consulta_id, a.pedido_por,
        a.partes, a.pedido_em, a.aceito_em, a.recusado_em, a.valida_ate, a.revogado_em, a.revogado_por, a.substituida_por,
        (SELECT max(l.lido_em) FROM autorizacao_dados_leitura l WHERE l.autorizacao_id = a.id) AS ultima_leitura
        FROM autorizacao_dados a
        JOIN usuario p ON p.id = a.profissional_id
        JOIN usuario d ON d.id = a.produtor_id
        LEFT JOIN fazenda f ON f.id = a.fazenda_id
        """;

    /// <summary>O agente de crédito com acesso ativo que entra com este celular (já normalizado); nulo se não há.</summary>
    public async Task<(Guid Id, string Nome)?> AgentePeloLoginAsync(string login, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<(Guid, string)?>("""
            SELECT id, nome FROM usuario WHERE lower(login) = lower(@login) AND perfil IN ('credito', 'tecnico_credito') AND ativo
            """, new { login });
    }

    /// <summary>
    /// O agente pede para ver os dados (pelo celular do produtor, sem fazenda, ou por uma fazenda). O mesmo formulário
    /// enviado de novo não grava outro; com um pedido dele já esperando a resposta desse produtor, devolve
    /// <see cref="ResultadoPedidoDados.JaPediu"/>.
    /// </summary>
    public async Task<ResultadoPedidoDados> PedirAsync(Guid profissionalId, Guid produtorId, Guid? fazendaId, Guid? consultaId, Guid envio,
        IReadOnlyList<ParteRetrato> partes, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            await conexao.ExecuteAsync("""
                INSERT INTO autorizacao_dados (profissional_id, produtor_id, fazenda_id, consulta_id, pedido_por, envio, partes)
                VALUES (@profissionalId, @produtorId, @fazendaId, @consultaId, 'profissional', @envio, @partes)
                ON CONFLICT (pedido_por, envio) DO NOTHING
                """, new { profissionalId, produtorId, fazendaId, consultaId, envio, partes = Chaves(partes) });
            return ResultadoPedidoDados.Pedido;
        }
        catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.UniqueViolation && erro.ConstraintName == "ux_autorizacao_dados_esperando")
        {
            return ResultadoPedidoDados.JaPediu;
        }
    }

    /// <summary>
    /// O dono autoriza direto pela fazenda, com o celular do agente: já nasce aceita, até <paramref name="validaAte"/>. A
    /// autorização anterior do mesmo agente nessa fazenda é trocada por esta (o banco faz). Devolve o id (o mesmo
    /// formulário enviado de novo devolve o que já foi gravado).
    /// </summary>
    public async Task<long> AutorizarAsync(Guid produtorId, Guid fazendaId, Guid profissionalId, IReadOnlyList<ParteRetrato> partes, DateOnly validaAte,
        Guid envio, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<long?>("""
            INSERT INTO autorizacao_dados (profissional_id, produtor_id, fazenda_id, pedido_por, envio, partes, aceito_em, valida_ate)
            VALUES (@profissionalId, @produtorId, @fazendaId, 'produtor', @envio, @partes, now(), @validaAte)
            ON CONFLICT (pedido_por, envio) DO NOTHING
            RETURNING id
            """, new { profissionalId, produtorId, fazendaId, envio, partes = Chaves(partes), validaAte })
            ?? await conexao.ExecuteScalarAsync<long>("SELECT id FROM autorizacao_dados WHERE pedido_por = 'produtor' AND envio = @envio",
                new { envio });
    }

    public async Task<AutorizacaoDados?> ObterAsync(long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleOrDefaultAsync<Linha>($"SELECT {Colunas} WHERE a.id = @id", new { id });
        return linha?.Para();
    }

    /// <summary>Tudo o que o agente pediu ou recebeu, os mais novos primeiro (a lista "Fazendas que autorizaram").</summary>
    public async Task<IReadOnlyList<AutorizacaoDados>> DoProfissionalAsync(Guid profissionalId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<Linha>($"""
            SELECT {Colunas} WHERE a.profissional_id = @profissionalId ORDER BY coalesce(a.aceito_em, a.pedido_em) DESC, a.id DESC
            """, new { profissionalId });
        return [.. linhas.Select(l => l.Para())];
    }

    /// <summary>Os pedidos esperando a resposta do produtor (aparecem no sino), os mais novos primeiro.</summary>
    public async Task<IReadOnlyList<AutorizacaoDados>> AguardandoAsync(Guid produtorId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<Linha>($"""
            SELECT {Colunas}
            WHERE a.produtor_id = @produtorId AND a.aceito_em IS NULL AND a.recusado_em IS NULL AND a.revogado_em IS NULL
            ORDER BY a.pedido_em DESC, a.id DESC
            """, new { produtorId });
        return [.. linhas.Select(l => l.Para())];
    }

    /// <summary>
    /// As autorizações aceitas na fazenda (valendo primeiro, depois as vencidas, tiradas e trocadas), para a seção "Quem
    /// vê os dados da fazenda".
    /// </summary>
    public async Task<IReadOnlyList<AutorizacaoDados>> DaFazendaAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<Linha>($"""
            SELECT {Colunas}
            WHERE a.fazenda_id = @fazendaId AND a.aceito_em IS NOT NULL
            ORDER BY autorizacao_dados_valendo(a) DESC, (a.revogado_em IS NULL AND a.substituida_por IS NULL) DESC, a.aceito_em DESC, a.id DESC
            """, new { fazendaId });
        return [.. linhas.Select(l => l.Para())];
    }

    /// <summary>O produtor aceita: escolhe a fazenda (a dele; a que veio no pedido, se veio), as partes e o prazo.</summary>
    public async Task<bool> AceitarAsync(long id, Guid produtorId, Guid fazendaId, IReadOnlyList<ParteRetrato> partes, DateOnly validaAte,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE autorizacao_dados SET aceito_em = now(), fazenda_id = @fazendaId, partes = @partes, valida_ate = @validaAte
            WHERE id = @id AND produtor_id = @produtorId AND (fazenda_id IS NULL OR fazenda_id = @fazendaId)
              AND aceito_em IS NULL AND recusado_em IS NULL AND revogado_em IS NULL
              AND EXISTS (SELECT 1 FROM fazenda f WHERE f.id = @fazendaId AND f.usuario_id = @produtorId)
            """, new { id, produtorId, fazendaId, partes = Chaves(partes), validaAte }) == 1;
    }

    public async Task<bool> RecusarAsync(long id, Guid produtorId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE autorizacao_dados SET recusado_em = now()
            WHERE id = @id AND produtor_id = @produtorId AND aceito_em IS NULL AND recusado_em IS NULL AND revogado_em IS NULL
            """, new { id, produtorId }) == 1;
    }

    /// <summary>O agente desiste: do pedido esperando ou da autorização ainda viva (não renovada).</summary>
    public async Task<bool> DesistirAsync(long id, Guid profissionalId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE autorizacao_dados SET revogado_em = now(), revogado_por = @profissionalId
            WHERE id = @id AND profissional_id = @profissionalId AND recusado_em IS NULL AND revogado_em IS NULL AND substituida_por IS NULL
            """, new { id, profissionalId }) == 1;
    }

    /// <summary>O dono (ou o suporte por ele) tira a autorização aceita na fazenda.</summary>
    public async Task<bool> TirarDaFazendaAsync(long id, Guid fazendaId, Guid quem, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE autorizacao_dados SET revogado_em = now(), revogado_por = @quem
            WHERE id = @id AND fazenda_id = @fazendaId AND aceito_em IS NOT NULL AND revogado_em IS NULL AND substituida_por IS NULL
            """, new { id, fazendaId, quem }) == 1;
    }

    /// <summary>Grava uma abertura do retrato: uma linha por parte mostrada, todas com o mesmo instante.</summary>
    public async Task RegistrarLeituraAsync(long autorizacaoId, IReadOnlyList<ParteRetrato> partes, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            INSERT INTO autorizacao_dados_leitura (autorizacao_id, parte) SELECT @autorizacaoId, unnest(@partes::text[])
            """, new { autorizacaoId, partes = Chaves(partes) });
    }

    /// <summary>O que o agente abriu, as mais novas primeiro.</summary>
    public async Task<IReadOnlyList<LeituraDados>> LeiturasAsync(long autorizacaoId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(DateTimeOffset LidoEm, string Parte)>("""
            SELECT lido_em, parte FROM autorizacao_dados_leitura WHERE autorizacao_id = @autorizacaoId ORDER BY lido_em DESC, id
            """, new { autorizacaoId });
        return [.. linhas.Select(l => new LeituraDados(l.LidoEm, ValoresBanco.DoBanco<ParteRetrato>(l.Parte)))];
    }

    /// <summary>Quantos relatórios do CAR e pedidos para ver os dados a pessoa mandou desde o instante (o limite por hora).</summary>
    public async Task<int> EnviosDesdeAsync(Guid usuarioId, DateTimeOffset desde, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<int>("""
            SELECT (SELECT count(*) FROM consulta_car_envio WHERE enviado_por = @usuarioId AND enviado_em >= @desde)::int
                 + (SELECT count(*) FROM autorizacao_dados WHERE profissional_id = @usuarioId AND pedido_por = 'profissional'
                                                             AND pedido_em >= @desde)::int
            """, new { usuarioId, desde });
    }

    /// <summary>
    /// As respostas dos produtores ao que o profissional mandou (relatório do CAR aceito ou recusado, pedido para ver os
    /// dados aceito ou recusado) desde o instante, as mais novas primeiro.
    /// </summary>
    public async Task<IReadOnlyList<RespostaDoProdutor>> RespostasAsync(Guid profissionalId, DateTimeOffset desde, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaResposta>("""
            SELECT coalesce(e.aceito_em, e.recusado_em) AS quando, e.aceito_em IS NOT NULL AS aceito, false AS pedido_de_dados,
                   c.municipio, d.login AS produtor_login, f.nome AS fazenda_nome, '/consulta/' || c.id || '#envios' AS link
            FROM consulta_car_envio e
            JOIN consulta_car c ON c.id = e.consulta_id
            JOIN usuario d ON d.id = e.destinatario_id
            LEFT JOIN fazenda f ON f.id = e.fazenda_id
            WHERE e.enviado_por = @profissionalId AND coalesce(e.aceito_em, e.recusado_em) >= @desde
            UNION ALL
            SELECT coalesce(a.aceito_em, a.recusado_em), a.aceito_em IS NOT NULL, true, f.municipio, d.login, f.nome, '/consulta/fazendas'
            FROM autorizacao_dados a
            JOIN usuario d ON d.id = a.produtor_id
            LEFT JOIN fazenda f ON f.id = a.fazenda_id
            WHERE a.profissional_id = @profissionalId AND a.pedido_por = 'profissional' AND coalesce(a.aceito_em, a.recusado_em) >= @desde
            ORDER BY 1 DESC
            """, new { profissionalId, desde });
        return [.. linhas.Select(l => new RespostaDoProdutor(l.Quando, l.Aceito, l.PedidoDeDados, l.Municipio, l.ProdutorLogin, l.FazendaNome, l.Link))];
    }

    private static string[] Chaves(IEnumerable<ParteRetrato> partes) => [.. partes.Distinct().Order().Select(p => p.Banco())];

    private sealed class LinhaResposta
    {
        public DateTimeOffset Quando { get; init; }
        public bool Aceito { get; init; }
        public bool PedidoDeDados { get; init; }
        public string? Municipio { get; init; }
        public string ProdutorLogin { get; init; } = "";
        public string? FazendaNome { get; init; }
        public string Link { get; init; } = "";
    }

    private sealed class Linha
    {
        public long Id { get; init; }
        public Guid ProfissionalId { get; init; }
        public string ProfissionalNome { get; init; } = "";
        public string ProfissionalLogin { get; init; } = "";
        public Guid ProdutorId { get; init; }
        public string ProdutorNome { get; init; } = "";
        public string ProdutorLogin { get; init; } = "";
        public Guid? FazendaId { get; init; }
        public string? FazendaNome { get; init; }
        public string? FazendaMunicipio { get; init; }
        public Guid? ConsultaId { get; init; }
        public string PedidoPor { get; init; } = "";
        public string[] Partes { get; init; } = [];
        public DateTimeOffset PedidoEm { get; init; }
        public DateTimeOffset? AceitoEm { get; init; }
        public DateTimeOffset? RecusadoEm { get; init; }
        public DateOnly? ValidaAte { get; init; }
        public DateTimeOffset? RevogadoEm { get; init; }
        public Guid? RevogadoPor { get; init; }
        public long? SubstituidaPor { get; init; }
        public DateTimeOffset? UltimaLeitura { get; init; }

        public AutorizacaoDados Para() => new()
        {
            Id = Id, ProfissionalId = ProfissionalId, ProfissionalNome = ProfissionalNome, ProfissionalLogin = ProfissionalLogin,
            ProdutorId = ProdutorId, ProdutorNome = ProdutorNome, ProdutorLogin = ProdutorLogin, FazendaId = FazendaId, FazendaNome = FazendaNome,
            FazendaMunicipio = FazendaMunicipio, ConsultaId = ConsultaId, PedidoPor = ValoresBanco.DoBanco<PedidoPor>(PedidoPor),
            Partes = [.. Partes.Select(ValoresBanco.DoBanco<ParteRetrato>).Order()], PedidoEm = PedidoEm, AceitoEm = AceitoEm,
            RecusadoEm = RecusadoEm, ValidaAte = ValidaAte, RevogadoEm = RevogadoEm, RevogadoPor = RevogadoPor, SubstituidaPor = SubstituidaPor,
            UltimaLeitura = UltimaLeitura,
        };
    }
}
