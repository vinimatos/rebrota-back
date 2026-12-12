using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>
/// A área técnica (porta do OnGet do <c>Admin/Index</c>): as fazendas (as que o produtor cadastrou pelo CAR ficam "a
/// conferir" até a conferência), os donos para o cadastro, as divisões esperando e as tentativas de cerca dos últimos 30 dias.
/// </summary>
public sealed class FazendasDaAdminQueryHandler(RepositorioFazendas fazendas, RepositorioUsuarios usuarios, RepositorioDivisao divisao, Relogio relogio)
    : IRequestHandler<FazendasDaAdminQuery, BaseResult<FazendasDaAdminDto>>
{
    public async Task<BaseResult<FazendasDaAdminDto>> Handle(FazendasDaAdminQuery request, CancellationToken cancellationToken)
    {
        var lista = await fazendas.ListarAsync(null, cancellationToken);
        var divisoes = await divisao.AguardandoAsync(cancellationToken);
        var t = await divisao.ResumoTentativasAsync(relogio.Agora.AddDays(-30), cancellationToken);
        var donos = (await usuarios.ListarAsync(cancellationToken)).Where(u => u.Ativo);
        var tentativas = t.PorResultado.Count == 0 ? null : new TentativasDaCercaDto(t.Salvas, t.ErrosPorCerca, t.ErrosPorCerca > 0.3m, t.Barradas,
            t.Quantas(ResultadoTentativa.Recusada), t.Quantas(ResultadoTentativa.BarradaFim), t.Quantas(ResultadoTentativa.BarradaInicio),
            t.Quantas(ResultadoTentativa.BarradaNo), t.Quantas(ResultadoTentativa.BarradaPoucos),
            [.. t.Recusas.Select(r => new RecusaDaCercaDto(r.Key.Replace('_', ' '), r.Value))]);
        return BaseResult<FazendasDaAdminDto>.CreateSuccess(new FazendasDaAdminDto(
            [.. lista.Select(f => new FazendaNaAdminDto(f.Id, f.Nome, f.Municipio, f.Uf, f.UsuarioId, f.DonoNome, f.TemDesenho,
                f.TemDesenho ? Formatos.TarefasEHectares(f.Tarefas, f.AreaHa) : null, f.AConferir, AdminLinks.Fazenda(f.Id)))],
            [.. donos.Select(u => new PessoaParaEscolherDto(u.Id, u.Nome, RegrasUsuario.FormatarLogin(u.Login)))],
            [.. divisoes.Select(d => new DivisaoAguardandoDto(d.Id, d.FazendaId, d.FazendaNome, d.OriginalNome, d.NomeA, d.NomeB, d.Data, d.UsuarioNome,
                AdminLinks.Fazenda(d.FazendaId)))],
            tentativas));
    }
}

/// <summary>Os caminhos das telas da área técnica no front (os mesmos do protótipo).</summary>
public static class AdminLinks
{
    public static string Fazenda(Guid id) => $"/admin/fazendas/{id}";
}

/// <summary>
/// Os acessos (porta do OnGet do <c>Admin/Usuarios</c>): os pedidos do "Criar meu acesso" (em análise primeiro, depois os
/// recusados) e os acessos aprovados com as fazendas que cada um usa. O acesso de suporte não aparece.
/// </summary>
public sealed class AcessosDaAdminQueryHandler(RepositorioUsuarios usuarios, RepositorioFazendas fazendas, IUsuarioAtual atual, Relogio relogio)
    : IRequestHandler<AcessosDaAdminQuery, BaseResult<AcessosDaAdminDto>>
{
    public async Task<BaseResult<AcessosDaAdminDto>> Handle(AcessosDaAdminQuery request, CancellationToken cancellationToken)
    {
        var (fuso, hoje) = (relogio.Fuso, relogio.Hoje);
        var vinculos = (await fazendas.VinculosAsync(cancellationToken)).ToLookup(v => v.UsuarioId);
        var acessos = await usuarios.ListarAsync(cancellationToken);
        var pedidos = await usuarios.PedidosDeAcessoAsync(cancellationToken);
        return BaseResult<AcessosDaAdminDto>.CreateSuccess(new AcessosDaAdminDto(
            [.. pedidos.Select(p => new PedidoDeAcessoDto(p.Id, p.Nome, RegrasUsuario.FormatarLogin(p.Login), p.Acesso, Formatos.Quando(p.CriadoEm, fuso, hoje),
                p.AcessoDecididoEm is { } d ? Formatos.Quando(d, fuso, hoje) : null, [.. p.Criacoes.Select(c => c.Nome())]))],
            [.. acessos.Select(u => new AcessoNaAdminDto(u.Id, u.Nome, RegrasUsuario.FormatarLogin(u.Login), u.Perfil, u.Perfil.Nome(), u.Ativo, u.TrocarSenha,
                u.UltimoAcesso is { } ultimo ? Formatos.Quando(ultimo, fuso, hoje) : null,
                [.. vinculos[u.Id].Select(v => new FazendaDoAcessoDto(v.FazendaId, v.Fazenda, v.Papel, AdminLinks.Fazenda(v.FazendaId)))], u.Id == atual.Id))],
            [.. Enum.GetValues<Perfil>().Select(p => new PerfilParaEscolherDto(p, p.Nome()))]));
    }
}

/// <summary>As execuções do job do satélite, 50 por página (porta do OnGet do <c>Admin/Processamentos</c>).</summary>
public sealed class ProcessamentosQueryHandler(RepositorioProcessamentos processamentos, IConfiguration configuracao, Relogio relogio)
    : IRequestHandler<ProcessamentosQuery, BaseResult<ProcessamentosDto>>
{
    public async Task<BaseResult<ProcessamentosDto>> Handle(ProcessamentosQuery request, CancellationToken cancellationToken)
    {
        var fuso = relogio.Fuso;
        var lista = await processamentos.ListarAsync(Paginas.Normalizar(request.Pagina), cancellationToken);
        return BaseResult<ProcessamentosDto>.CreateSuccess(new ProcessamentosDto(
            [.. lista.Itens.Select(p => new ProcessamentoDto(p.Id, p.Origem, p.Status, p.PedidoPorNome, p.Arquivo, p.FazendaNome, Formatos.Instante(p.PedidoEm, fuso),
                p.Inicio is { } i ? Formatos.Instante(i, fuso) : null, p.Fim is { } f ? Formatos.Instante(f, fuso) : null, p.ImagensNovas, p.Erros, p.Mensagem))],
            lista.Total, lista.Numero, lista.TotalPaginas, configuracao.GetValue<bool>("Processamento:JobLeFila"),
            lista.Itens.Any(p => p.Status == StatusProcessamento.Pendente)));
    }
}

/// <summary>
/// A fazenda na área técnica (porta do OnGet do <c>Admin/Fazenda</c>), montada como lá: o mapa da conferência, as áreas
/// (inclusive as desativadas), a reserva legal, as divisões, as zonas do script, a chuva, a previsão, os modelos e a equipe.
/// </summary>
public sealed class FazendaDaAdminQueryHandler(RepositorioFazendas fazendas, RepositorioAreas areas, RepositorioUsuarios usuarios, RepositorioEquipe equipe,
    RepositorioChuva chuva, RepositorioDivisao divisao, RepositorioModelos modelos, Rebrota.Core.Servicos.ServicoGado regraGado, ConfiguracaoGado configuracaoGado,
    IConfiguration configuracao, Relogio relogio) :
    IRequestHandler<FazendaDaAdminQuery, BaseResult<FazendaDaAdminDto>>,
    IRequestHandler<ZonasKmlQuery, BaseResult<ArquivoDto>>
{
    public async Task<BaseResult<FazendaDaAdminDto>> Handle(FazendaDaAdminQuery request, CancellationToken cancellationToken)
    {
        var id = request.Id;
        if (await fazendas.ObterAsync(id, cancellationToken) is not { } f) return BaseResult<FazendaDaAdminDto>.NaoEncontrado("Fazenda não encontrada.");
        var (fuso, hoje) = (relogio.Fuso, relogio.Hoje);
        var lista = await areas.ListarDaFazendaAsync(id, soAtivas: false, cancellationToken);
        var invadidas = await fazendas.VizinhasInvadidasAsync(id, cancellationToken);
        var divisoes = await divisao.DaFazendaAsync(id, cancellationToken);
        var zonas = Rebrota.Core.Servicos.ZonasDoScript.Escolher(lista);
        var resumoChuva = await chuva.ResumoAsync(id, cancellationToken);
        var desde = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-12);
        var conferencia = resumoChuva.Dias > 0
            ? Rebrota.Core.Servicos.ServicoChuva.Conferir(await chuva.GravadasAsync(id, desde, hoje, cancellationToken), desde, hoje)
            : [];
        var previsao = await chuva.PrevisaoCombinadaAsync(id, hoje, cancellationToken);
        var reserva = regraGado.ReservaLegalDaFazenda(f.TarefasNaTela, lista.Select(a => (a.TarefasNaTela, a.ReservaLegal, a.Ativa)));
        var todos = await usuarios.ListarAsync(cancellationToken);
        var membros = await equipe.ListarAsync(id, cancellationToken);
        var desenhos = await areas.DesenhosAsync(lista.Select(a => a.Id), cancellationToken);
        // Na conferência do desenho, ativas em verde e desativadas em cinza
        var mapa = DadosMapa.Montar(await fazendas.ContornoAsync(id, cancellationToken), desenhos,
            lista.ToDictionary(a => a.Id, a => a.Ativa ? Selo.Bom : Selo.SemDados), comLink: false,
            lista.ToDictionary(a => a.Id, a => $"{Formatos.Tarefas(a.Tarefas)}{(a.Ativa ? "" : " · desativada")}"));

        IReadOnlyList<FonteDaPrevisaoNaAdminDto> fontes = previsao is null ? [] :
            [.. new[] { previsao.Perto, previsao.Outra }.OfType<Rebrota.Core.Servicos.PrevisaoDaFonte>().Select(p =>
            {
                var acerto = previsao.Acertos.FirstOrDefault(a => a.Fonte == p.Fonte);
                var uso = p == previsao.Perto
                    ? (previsao.PertoAte is { } ate ? $"primeiros dias (até {ate:dd/MM})" : "todos os dias") + (previsao.PeloAcerto ? ", pelo acerto" : ", padrão")
                    : previsao.PertoAte is null ? "completa campos" : "dias seguintes";
                return new FonteDaPrevisaoNaAdminDto(p.Fonte == Rebrota.Core.Servicos.FontePrevisao.MetNorway ? "MET Norway" : "Open-Meteo", Formatos.Quando(p.BuscadaEm, fuso, hoje),
                    p.Dias.Count, acerto?.Dias ?? 0, acerto is { Dias: > 0 } a ? $"{a.Taxa * 100:0}%" : "—",
                    acerto is { Dias: > 0 } e ? Numeros.UmaCasa((decimal)e.ErroMedioMm) : "—", uso);
            })];

        return BaseResult<FazendaDaAdminDto>.CreateSuccess(new FazendaDaAdminDto(f.Id, f.Nome, f.Municipio, f.Uf, f.UsuarioId, f.DonoNome,
            f.TemDesenho ? Formatos.TarefasEHectares(f.Tarefas, f.AreaHa) : null, Tarefas.ParaCampo(f.TarefasInformadas), f.TemDesenho, f.CarCodigo, f.AConferir,
            mapa,
            [.. lista.Select(a => new AreaNaAdminDto(a.Id, a.Nome, a.NomeOriginal, a.Tipo, a.Ativa, a.ReservaLegal, Formatos.Tarefas(a.Tarefas),
                Tarefas.ParaCampo(a.TarefasInformadas), a.LeituraLiberada))],
            [.. invadidas.Select(v => new VizinhaInvadidaDto(v.Nome, Formatos.Tarefas(v.Tarefas)))],
            reserva is { } r ? new ReservaLegalNaAdminDto(r.Percentual, r.AtingeMinimo, configuracaoGado.PercentualReservaLegal) : null,
            [.. divisoes.Select(d => new DivisaoNaAdminDto(d.Id, d.OriginalNome, d.NomeA, Formatos.Tarefas(d.TarefasA), d.NomeB, Formatos.Tarefas(d.TarefasB), d.Data,
                d.UsuarioNome, d.Aprovada, d.AprovadaEm is { } em ? Formatos.Quando(em, fuso, hoje) : null, d.AprovadaPorNome, d.AprovacaoAutomatica,
                d.ProcessamentoId, d.Desfeita, d.DesfeitaData))],
            new ZonasNaAdminDto([.. zonas.Zonas.Select(z => new ZonaNaAdminDto(z.Zona, z.Area.Nome))], [.. zonas.AguardandoAprovacao.Select(a => a.Nome)],
                [.. zonas.NomesRepetidos.Select(a => a.Nome)], f.AConferir ? null : $"/api/v1/admin/fazendas/{id}/zonas.kml"),
            resumoChuva.Dias > 0 ? new ChuvaGravadaNaAdminDto(resumoChuva.Dias, resumoChuva.Primeiro, resumoChuva.Ultimo) : null, conferencia, fontes,
            configuracao["Previsao:Contato"] is { Length: > 0 },
            [.. (await modelos.AvaliacoesAsync(id, cancellationToken)).Select(a => new AvaliacaoNaAdminDto(a.AreaNome, a.Avaliacao,
                Rebrota.Core.Servicos.PortaoDoModelo.Avaliar(a.Avaliacao.Linha).Aprovado, Formatos.Quando(a.GravadoEm, fuso, hoje)))],
            [.. todos.Where(u => u.Ativo || u.Id == f.UsuarioId).Select(u => new PessoaParaEscolherDto(u.Id, u.Nome, RegrasUsuario.FormatarLogin(u.Login)))],
            [.. membros.Select(m => new MembroNaAdminDto(m.Id, m.UsuarioId, m.Nome, RegrasUsuario.FormatarLogin(m.Login), m.Papel))],
            [.. todos.Where(u => u.Ativo && u.Perfil == Perfil.Produtor && u.Id != f.UsuarioId && membros.All(m => m.UsuarioId != u.Id))
                .Select(u => new PessoaParaEscolherDto(u.Id, u.Nome, RegrasUsuario.FormatarLogin(u.Login)))]));
    }

    public async Task<BaseResult<ArquivoDto>> Handle(ZonasKmlQuery request, CancellationToken cancellationToken)
    {
        if (await fazendas.ObterAsync(request.Id, cancellationToken) is not { AConferir: false } f) return BaseResult<ArquivoDto>.NaoEncontrado("KML não encontrado.");
        var zonas = Rebrota.Core.Servicos.ZonasDoScript.Escolher(await areas.ListarDaFazendaAsync(f.Id, soAtivas: false, cancellationToken));
        if (await areas.KmlParaOScriptAsync(f.Id, zonas.Zonas, cancellationToken) is not { } kml) return BaseResult<ArquivoDto>.NaoEncontrado("KML não encontrado.");
        return BaseResult<ArquivoDto>.CreateSuccess(new(System.Text.Encoding.UTF8.GetBytes(kml), "application/vnd.google-earth.kml+xml",
            $"{Rebrota.Core.Servicos.ResultadoDoScript.NomeDeZona(f.Nome)}_areas_{relogio.Hoje:yyyy-MM-dd}.kml"));
    }
}
