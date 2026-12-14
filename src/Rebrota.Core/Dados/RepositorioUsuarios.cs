using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

public sealed class RepositorioUsuarios(FabricaConexao fabrica)
{
    // O Dapper lê o enum pelo nome sem o sublinhado ('tecnico_credito' → TecnicoCredito, sem diferença de maiúsculas)
    private const string Colunas = """
        id, nome, login, senha_hash, replace(perfil, '_', '') AS perfil, ativo, carimbo, trocar_senha, falhas_seguidas, bloqueado_ate, ultimo_acesso, criado_em, suporte,
        tema_escuro, notificacoes, replace(acesso, '_', '') AS acesso, acesso_decidido_em, cria, email, email_confirmado_em
        """;

    public async Task<Usuario?> ObterPorLoginAsync(string login, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<Usuario>(
            $"SELECT {Colunas} FROM usuario WHERE lower(login) = lower(@login)", new { login });
    }

    public async Task<Usuario?> ObterAsync(Guid id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<Usuario>($"SELECT {Colunas} FROM usuario WHERE id = @id", new { id });
    }

    /// <summary>Sessão segue valendo enquanto o usuário está ativo, aprovado e o carimbo não mudou.</summary>
    public async Task<Usuario?> ValidarSessaoAsync(Guid id, Guid carimbo)
    {
        await using var conexao = await fabrica.AbrirAsync();
        return await conexao.QuerySingleOrDefaultAsync<Usuario>(
            $"SELECT {Colunas} FROM usuario WHERE id = @id AND carimbo = @carimbo AND ativo AND acesso = 'aprovado'", new { id, carimbo });
    }

    /// <summary>
    /// Usuários da área técnica: o acesso de suporte não aparece (nem pode ser alterado por lá), nem os pedidos de
    /// acesso ainda não aprovados (<see cref="PedidosDeAcessoAsync"/>).
    /// </summary>
    public async Task<IReadOnlyList<Usuario>> ListarAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Usuario>($"SELECT {Colunas} FROM usuario WHERE NOT suporte AND acesso = 'aprovado' ORDER BY ativo DESC, lower(nome)")];
    }

    /// <summary>Todos, inclusive o suporte: para o painel de suporte.</summary>
    public async Task<IReadOnlyList<Usuario>> ListarTodosAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Usuario>($"SELECT {Colunas} FROM usuario ORDER BY lower(nome)")];
    }

    /// <summary>Histórico de acessos: entrada, saída e cada tentativa recusada, com IP e navegador.</summary>
    public async Task RegistrarHistoricoAsync(ResultadoAcesso resultado, Guid? usuarioId, string login, string? ip, string? navegador)
    {
        await using var conexao = await fabrica.AbrirAsync();
        await conexao.ExecuteAsync("""
            INSERT INTO acesso (usuario_id, login, resultado, ip, navegador) VALUES (@usuarioId, @login, @resultado, @ip, @navegador)
            """, new
        {
            usuarioId,
            login = login.Length > 200 ? login[..200] : login,
            resultado = resultado.Banco(),
            ip,
            navegador = navegador is { Length: > 300 } n ? n[..300] : navegador,
        });
    }

    /// <summary>Perfil novo derruba as sessões abertas (o perfil vai no cookie).</summary>
    public async Task AlterarPerfilAsync(Guid id, Perfil perfil, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("UPDATE usuario SET perfil = @perfil, carimbo = gen_random_uuid() WHERE id = @id", new { id, perfil = perfil.Banco() });
    }

    public async Task DesbloquearAsync(Guid id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("UPDATE usuario SET falhas_seguidas = 0, bloqueado_ate = NULL WHERE id = @id", new { id });
    }

    /// <summary>Encerra as sessões abertas em todos os aparelhos (inclusive as de "lembrar de mim").</summary>
    public async Task EncerrarSessoesAsync(Guid id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("UPDATE usuario SET carimbo = gen_random_uuid() WHERE id = @id", new { id });
    }

    public async Task<bool> ExisteAlgumAsync()
    {
        await using var conexao = await fabrica.AbrirAsync();
        return await conexao.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM usuario)");
    }

    /// <summary>Cria o acesso, já aprovado (área técnica ou dono da fazenda); devolve nulo se o login já é de outra pessoa.</summary>
    public Task<Guid?> CriarAsync(string nome, string login, Perfil perfil, string senhaHash, bool trocarSenha, CancellationToken cancelamento = default) =>
        InserirAsync(nome, login, null, perfil, senhaHash, trocarSenha, AcessoConta.Aprovado, [], cancelamento);

    /// <summary>
    /// Uma conta de produtor em análise até a área técnica decidir, com o que a pessoa cria (como nascia o "Criar meu
    /// acesso" antes do código de convite, que agora usa <see cref="RepositorioConvites.CriarContaAsync"/>). Nulo se o
    /// login já é de outra pessoa (ou o e-mail, por uma corrida com outro cadastro).
    /// </summary>
    public Task<Guid?> CriarPedidoAsync(string nome, string login, string? email, string senhaHash, IReadOnlyCollection<Criacao> cria,
        CancellationToken cancelamento = default) =>
        InserirAsync(nome, login, email, Perfil.Produtor, senhaHash, trocarSenha: false, AcessoConta.EmAnalise, cria, cancelamento);

    /// <summary>
    /// Grava a conta. O e-mail é o informado ou, se o login é um e-mail, o próprio login (sem confirmar). Qualquer
    /// conflito (login ou e-mail de outra pessoa) devolve nulo.
    /// </summary>
    private async Task<Guid?> InserirAsync(string nome, string login, string? email, Perfil perfil, string senhaHash, bool trocarSenha,
        AcessoConta acesso, IReadOnlyCollection<Criacao> cria, CancellationToken cancelamento)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<Guid?>("""
            INSERT INTO usuario (nome, login, perfil, senha_hash, trocar_senha, acesso, cria, email)
            VALUES (@nome, @login, @perfil, @senhaHash, @trocarSenha, @acesso, @cria, @email)
            ON CONFLICT DO NOTHING
            RETURNING id
            """, new
        {
            nome = nome.Trim(), login, perfil = perfil.Banco(), senhaHash, trocarSenha, acesso = acesso.Banco(),
            cria = cria.Distinct().Select(c => c.Banco()).ToArray(),
            email = email ?? (login.Contains('@') ? login.ToLowerInvariant() : null),
        });
    }

    /// <summary>Se o e-mail já é de outra conta, como e-mail ou como login.</summary>
    public async Task<bool> EmailEmUsoAsync(string email, Guid? exceto, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<bool>("""
            SELECT EXISTS (SELECT 1 FROM usuario WHERE (email = lower(@email) OR lower(login) = lower(@email)) AND id IS DISTINCT FROM @exceto)
            """, new { email, exceto });
    }

    /// <summary>
    /// Troca o e-mail da conta (Minha conta). O novo fica sem confirmar até um código chegar nele. Falso se outra conta
    /// já usa o e-mail.
    /// </summary>
    public async Task<bool> TrocarEmailAsync(Guid id, string? email, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            await conexao.ExecuteAsync("""
                UPDATE usuario SET email = @email, email_confirmado_em = CASE WHEN email = @email THEN email_confirmado_em END
                WHERE id = @id
                """, new { id, email });
            return true;
        }
        catch (Npgsql.PostgresException e) when (e.SqlState == Npgsql.PostgresErrorCodes.UniqueViolation)
        {
            return false;
        }
    }

    /// <summary>Um código chegou no e-mail e voltou certo: o e-mail está provado.</summary>
    public async Task ConfirmarEmailAsync(Guid id, string email, DateTimeOffset agora, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync(
            "UPDATE usuario SET email_confirmado_em = @agora WHERE id = @id AND email = @email AND email_confirmado_em IS NULL",
            new { id, email, agora });
    }

    /// <summary>Os pedidos de acesso que esperam a decisão (e os recusados, que ainda podem ser aprovados), os mais antigos primeiro.</summary>
    public async Task<IReadOnlyList<Usuario>> PedidosDeAcessoAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Usuario>($"SELECT {Colunas} FROM usuario WHERE acesso <> 'aprovado' ORDER BY acesso, criado_em")];
    }

    /// <summary>
    /// Aprova ou recusa o pedido, com quem e quando. Aprova o que está em análise ou foi recusado; recusa só o que está
    /// em análise (quem já entra sai pelo "Desativar"). Falso quando não havia o que decidir.
    /// </summary>
    public async Task<bool> DecidirAcessoAsync(Guid id, bool aprovar, Guid decididoPor, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync($"""
            UPDATE usuario SET acesso = @acesso, acesso_decidido_em = now(), acesso_decidido_por = @decididoPor, carimbo = gen_random_uuid()
            WHERE id = @id AND acesso IN ({(aprovar ? "'em_analise', 'recusado'" : "'em_analise'")})
            """, new { id, decididoPor, acesso = (aprovar ? AcessoConta.Aprovado : AcessoConta.Recusado).Banco() }) == 1;
    }

    /// <summary>O que a pessoa cria (Minha conta): muda os modelos de protocolo que ela vê.</summary>
    public async Task SalvarCriaAsync(Guid id, IReadOnlyCollection<Criacao> cria, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("UPDATE usuario SET cria = @cria WHERE id = @id", new { id, cria = cria.Distinct().Select(c => c.Banco()).ToArray() });
    }

    /// <summary>Troca a senha e o carimbo: as outras sessões abertas desse usuário caem.</summary>
    public async Task TrocarSenhaAsync(Guid id, string senhaHash, bool trocarNoProximoAcesso, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            UPDATE usuario SET senha_hash = @senhaHash, trocar_senha = @trocarNoProximoAcesso, carimbo = gen_random_uuid(),
                               falhas_seguidas = 0, bloqueado_ate = NULL
            WHERE id = @id
            """, new { id, senhaHash, trocarNoProximoAcesso });
    }

    /// <summary>Preferências da tela "Minha conta". Não mexe no carimbo: as sessões abertas continuam.</summary>
    public async Task SalvarPreferenciasAsync(Guid id, bool temaEscuro, bool notificacoes, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("UPDATE usuario SET tema_escuro = @temaEscuro, notificacoes = @notificacoes WHERE id = @id",
            new { id, temaEscuro, notificacoes });
    }

    public async Task AlterarAtivoAsync(Guid id, bool ativo, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("UPDATE usuario SET ativo = @ativo, carimbo = gen_random_uuid() WHERE id = @id", new { id, ativo });
    }

    /// <summary>Conta a senha errada; na quinta seguida, bloqueia por 15 minutos. Devolve se bloqueou.</summary>
    public async Task<bool> RegistrarFalhaAsync(Guid id, DateTimeOffset agora, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<bool>("""
            UPDATE usuario
            SET falhas_seguidas = CASE WHEN falhas_seguidas + 1 >= @limite THEN 0 ELSE falhas_seguidas + 1 END,
                bloqueado_ate   = CASE WHEN falhas_seguidas + 1 >= @limite THEN @ate ELSE bloqueado_ate END
            WHERE id = @id
            RETURNING bloqueado_ate = @ate
            """, new { id, limite = RegrasUsuario.FalhasParaBloquear, ate = agora + RegrasUsuario.TempoBloqueio });
    }

    /// <summary>
    /// O hasher pediu para regravar a senha com parâmetros mais fortes, numa entrada que ainda espera o código: só o
    /// hash muda (as falhas seguem contando até o código certo).
    /// </summary>
    public async Task RegravarSenhaAsync(Guid id, string novoHash, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("UPDATE usuario SET senha_hash = @novoHash WHERE id = @id", new { id, novoHash });
    }

    public async Task RegistrarAcessoAsync(Guid id, string? novoHash, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        // novoHash: o hasher pediu para regravar a senha com parâmetros mais fortes
        await conexao.ExecuteAsync("""
            UPDATE usuario SET ultimo_acesso = now(), falhas_seguidas = 0, bloqueado_ate = NULL,
                               senha_hash = coalesce(@novoHash, senha_hash)
            WHERE id = @id
            """, new { id, novoHash });
    }
}
