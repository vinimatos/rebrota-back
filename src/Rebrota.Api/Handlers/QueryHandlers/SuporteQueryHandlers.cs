using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>
/// O painel de suporte (porta das telas de <c>Pages/Suporte</c>): o panorama, os acessos com a situação de cada um, um
/// acesso com as entradas e as fazendas, a trilha das ações e os primeiros passos de cada fazenda. Só o suporte.
/// </summary>
public sealed class SuporteQueryHandlers(RepositorioUsuarios usuarios, RepositorioSuporte suporte, RepositorioFazendas fazendas, RepositorioEquipe equipe,
    RepositorioPrimeirosPassos primeirosPassos, ServicoPrimeirosPassos regraPassos, RepositorioConvites convites, IUsuarioAtual atual, Relogio relogio) :
    IRequestHandler<PainelDoSuporteQuery, BaseResult<PainelDoSuporteDto>>,
    IRequestHandler<AcessoDoSuporteQuery, BaseResult<AcessoDoSuporteDto>>,
    IRequestHandler<TrilhaDoSuporteQuery, BaseResult<TrilhaDoSuporteDto>>,
    IRequestHandler<PrimeirosPassosDoSuporteQuery, BaseResult<PrimeirosPassosDoSuporteDto>>
{
    /// <summary>O endereço de um acesso no painel de suporte (a tela do front).</summary>
    public static string Link(Guid id) => $"/suporte/usuarios/{id}";

    /// <summary>Só produtor entra em equipe; administrador e suporte já veem todas, e o banco recusa.</summary>
    public static bool PodeSerDaEquipe(Usuario u) => u.Perfil == Perfil.Produtor && !u.Suporte;

    public async Task<BaseResult<PainelDoSuporteDto>> Handle(PainelDoSuporteQuery request, CancellationToken cancellationToken)
    {
        var agora = relogio.Agora;
        var panorama = await suporte.PanoramaAsync(cancellationToken);
        var recusas = await suporte.RecusasPorUsuarioAsync(agora.AddDays(-1), cancellationToken);
        var desconhecidos = await suporte.LoginsDesconhecidosAsync(agora.AddDays(-7), 10, cancellationToken);
        var todos = await usuarios.ListarTodosAsync(cancellationToken);
        // Quem precisa de ajuda primeiro: bloqueado, senha temporária, quem errou a senha; desativados por último
        int Prioridade(Usuario u) => RegrasUsuario.Situacao(u, agora) switch
        {
            SituacaoAcesso.Bloqueado => 0,
            SituacaoAcesso.AguardandoTrocaDeSenha => 1,
            SituacaoAcesso.Ativo when recusas.ContainsKey(u.Id) => 2,
            SituacaoAcesso.Ativo => 3,
            _ => 4,
        };
        var ordenados = todos.OrderBy(Prioridade).ThenByDescending(u => recusas.GetValueOrDefault(u.Id))
            .ThenBy(u => u.Nome, StringComparer.Create(Formatos.PtBr, ignoreCase: true));
        return BaseResult<PainelDoSuporteDto>.CreateSuccess(new PainelDoSuporteDto(panorama,
            panorama.UltimoProcessamento is { } p ? Formatos.Instante(p, relogio.Fuso) : null,
            [.. ordenados.Select(u =>
            {
                var situacao = RegrasUsuario.Situacao(u, agora);
                return new AcessoNoSuporteDto(u.Id, u.Nome, RegrasUsuario.FormatarLogin(u.Login), u.Perfil, u.Perfil.Nome(), u.Suporte, situacao, situacao.Nome(),
                    recusas.GetValueOrDefault(u.Id), u.UltimoAcesso is { } ua ? Formatos.Instante(ua, relogio.Fuso) : null, Link(u.Id));
            })],
            [.. desconhecidos.Select(l => new LoginDesconhecidoDto(l.Login, l.Tentativas, Formatos.Instante(l.Ultima, relogio.Fuso)))],
            !todos.Any(u => u.Ativo && !u.Suporte && u.Perfil == Perfil.Admin), relogio.Hoje));
    }

    public async Task<BaseResult<AcessoDoSuporteDto>> Handle(AcessoDoSuporteQuery request, CancellationToken cancellationToken)
    {
        if (await usuarios.ObterAsync(request.Id, cancellationToken) is not { } u) return BaseResult<AcessoDoSuporteDto>.NaoEncontrado("Acesso não encontrado.");
        var fuso = relogio.Fuso;
        var situacao = RegrasUsuario.Situacao(u, relogio.Agora);
        var entradas = await suporte.AcessosDoUsuarioAsync(u.Id, 30, cancellationToken);
        var usa = await equipe.FazendasDoUsuarioAsync(u.Id, cancellationToken);
        var pode = PodeSerDaEquipe(u);
        IReadOnlyList<FazendaParaEscolherDto> paraEntrar = pode
            ? [.. (await fazendas.ListarAsync(null, cancellationToken)).Where(f => usa.All(v => v.FazendaId != f.Id))
                .Select(f => new FazendaParaEscolherDto(f.Id, f.Nome, f.Municipio, f.Uf, f.DonoNome))]
            : [];
        // Os convites só de quem convida (produtor e administrador; o suporte não tem limite)
        ConvitesNoAcessoDto? regraDeConvites = null;
        if (!u.Suporte && LimiteDeConvites.PerfilDoPadrao(u.Perfil) is not null && await convites.RegraAsync(u.Id, cancellationToken) is { } regra)
            regraDeConvites = new ConvitesNoAcessoDto(regra.Regra, regra.Limite, regra.Padrao, regra.Efetivo,
                (await convites.ContarAsync(u.Id, relogio.Agora, cancellationToken)).Ocupados);
        return BaseResult<AcessoDoSuporteDto>.CreateSuccess(new AcessoDoSuporteDto(u.Id, u.Nome, RegrasUsuario.FormatarLogin(u.Login), u.Perfil, u.Perfil.Nome(),
            u.Ativo, u.Suporte, situacao, situacao.Nome(), u.FalhasSeguidas, u.BloqueadoAte is { } b ? Formatos.Instante(b, fuso) : null, u.TrocarSenha,
            u.UltimoAcesso is { } ua ? Formatos.Instante(ua, fuso) : null, Formatos.Instante(u.CriadoEm, fuso), u.Id == atual.Id,
            [.. entradas.Select(e => new EntradaDoAcessoDto(Formatos.Instante(e.Quando, fuso), e.Login, e.Resultado, e.Ip, e.Navegador))],
            [.. usa.Select(f => new FazendaDoAcessoNoSuporteDto(f.FazendaId, f.Nome, f.Municipio, f.Uf, f.AcessoId, f.Papel,
                f.Desde is { } d ? Formatos.Instante(d, fuso) : null))],
            pode, paraEntrar, regraDeConvites));
    }

    public async Task<BaseResult<TrilhaDoSuporteDto>> Handle(TrilhaDoSuporteQuery request, CancellationToken cancellationToken)
    {
        var pagina = await suporte.EventosAsync(Paginas.Normalizar(request.Pagina), cancellationToken);
        return BaseResult<TrilhaDoSuporteDto>.CreateSuccess(new TrilhaDoSuporteDto(
            [.. pagina.Itens.Select(e => new EventoDoSuporteDto(e.Id, Formatos.Instante(e.Quando, relogio.Fuso), e.Autor, e.UsuarioId, e.UsuarioNome, e.Descricao))],
            pagina.Total, pagina.Numero, pagina.TotalPaginas));
    }

    public async Task<BaseResult<PrimeirosPassosDoSuporteDto>> Handle(PrimeirosPassosDoSuporteQuery request, CancellationToken cancellationToken)
    {
        var lista = new List<AndamentoDaFazenda>();
        foreach (var (id, nome, dono, ultimoAcesso) in await primeirosPassos.FazendasAsync(cancellationToken))
            lista.Add(new(id, nome, dono, ultimoAcesso, regraPassos.Montar(await primeirosPassos.RetratoAsync(id, cancellationToken))));
        static (int Prontos, int Total) Recomendados(GuiaPrimeirosPassos guia)
        {
            var passos = guia.DaEtapa(EtapaPasso.Recomendado).ToList();
            return (passos.Count(p => p.Pronto), passos.Count);
        }
        return BaseResult<PrimeirosPassosDoSuporteDto>.CreateSuccess(new PrimeirosPassosDoSuporteDto([.. lista
            .OrderBy(f => f.Guia.EssenciaisProntos).ThenBy(f => Recomendados(f.Guia).Prontos)
            .ThenBy(f => f.Fazenda, StringComparer.Create(Formatos.PtBr, ignoreCase: true))
            .Select(f =>
            {
                var (prontos, total) = Recomendados(f.Guia);
                return new AndamentoNoSuporteDto(f.FazendaId, f.Fazenda, f.Dono, f.Guia.EssenciaisProntos, f.Guia.Essenciais,
                    [.. f.Guia.DaEtapa(EtapaPasso.Essencial).Where(p => !p.Pronto).Select(p => p.Titulo)], f.Guia.Proximo?.Titulo, prontos, total,
                    f.Guia.Preparo switch
                    {
                        PreparoFazenda.SemDesenho => "Sem desenho (KML)",
                        PreparoFazenda.SemFoto => "Aguardando a primeira foto",
                        _ => "Com foto do satélite",
                    },
                    f.UltimoAcessoDono is { } ua ? Formatos.Instante(ua, relogio.Fuso) : null, $"/fazenda/{f.FazendaId}/primeiros-passos");
            })]));
    }
}
