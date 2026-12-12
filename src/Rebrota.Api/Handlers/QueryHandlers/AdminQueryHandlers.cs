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
