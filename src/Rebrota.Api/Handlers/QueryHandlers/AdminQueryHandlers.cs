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
                f.TemDesenho ? Formatos.TarefasEHectares(f.Tarefas, f.AreaHa) : null, f.AConferir, AdminLinks.Fazenda(f.Id),
                f.TemDesenho ? f.Tarefas : null, f.TemDesenho ? f.AreaHa : null))],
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
            [.. pedidos.Select(p => new PedidoDeAcessoDto(p.Id, p.Nome, RegrasUsuario.FormatarLogin(p.Login), p.Acesso, Formatos.Instante(p.CriadoEm, fuso),
                p.AcessoDecididoEm is { } d ? Formatos.Instante(d, fuso) : null, [.. p.Criacoes.Select(c => c.Nome())]))],
            [.. acessos.Select(u => new AcessoNaAdminDto(u.Id, u.Nome, RegrasUsuario.FormatarLogin(u.Login), u.Perfil, u.Perfil.Nome(), u.Ativo, u.TrocarSenha,
                u.UltimoAcesso is { } ultimo ? Formatos.Instante(ultimo, fuso) : null,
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
                Tarefas.ParaCampo(a.TarefasInformadas), a.LeituraLiberada, Tarefas.ParaCampo(Tarefas.NaTela(a.Tarefas, null))))],
            [.. invadidas.Select(v => new VizinhaInvadidaDto(v.Nome, Formatos.Tarefas(v.Tarefas)))],
            reserva is { } r ? new ReservaLegalNaAdminDto(r.Percentual, r.AtingeMinimo, configuracaoGado.PercentualReservaLegal) : null,
            [.. divisoes.Select(d => new DivisaoNaAdminDto(d.Id, d.OriginalNome, d.NomeA, Formatos.Tarefas(d.TarefasA), d.NomeB, Formatos.Tarefas(d.TarefasB), d.Data,
                d.UsuarioNome, d.Aprovada, d.AprovadaEm is { } em ? Formatos.Instante(em, fuso) : null, d.AprovadaPorNome, d.AprovacaoAutomatica,
                d.ProcessamentoId, d.Desfeita, d.DesfeitaData))],
            new ZonasNaAdminDto([.. zonas.Zonas.Select(z => new ZonaNaAdminDto(z.Zona, z.Area.Nome))], [.. zonas.AguardandoAprovacao.Select(a => a.Nome)],
                [.. zonas.NomesRepetidos.Select(a => a.Nome)], f.AConferir ? null : $"/api/v1/admin/fazendas/{id}/zonas.kml"),
            resumoChuva.Dias > 0 ? new ChuvaGravadaNaAdminDto(resumoChuva.Dias, resumoChuva.Primeiro, resumoChuva.Ultimo) : null, conferencia, fontes,
            configuracao["Previsao:Contato"] is { Length: > 0 },
            [.. (await modelos.AvaliacoesAsync(id, cancellationToken)).Select(a =>
            {
                var portao = Rebrota.Core.Servicos.PortaoDoModelo.Avaliar(a.Avaliacao.Linha);
                return new AvaliacaoNaAdminDto(a.AreaNome, a.Avaliacao, portao.Aprovado, Formatos.Quando(a.GravadoEm, fuso, hoje), portao.Motivo);
            })],
            [.. todos.Where(u => u.Ativo || u.Id == f.UsuarioId).Select(u => new PessoaParaEscolherDto(u.Id, u.Nome, RegrasUsuario.FormatarLogin(u.Login)))],
            [.. membros.Select(m => new MembroNaAdminDto(m.Id, m.UsuarioId, m.Nome, RegrasUsuario.FormatarLogin(m.Login), m.Papel))],
            [.. todos.Where(u => u.Ativo && u.Perfil == Perfil.Produtor && u.Id != f.UsuarioId && membros.All(m => m.UsuarioId != u.Id))
                .Select(u => new PessoaParaEscolherDto(u.Id, u.Nome, RegrasUsuario.FormatarLogin(u.Login)))],
            f.TemDesenho ? Formatos.Tarefas(f.Tarefas) : null, Tarefas.ParaCampo(Tarefas.NaTela(f.Tarefas, null)),
            previsao is not null && Rebrota.Core.Servicos.ServicoPrevisaoDoTempo.NaoBatem(previsao, hoje) is { } mm
                ? new NaoBatemNaAdminDto((int)mm.Perto, (int)mm.Outra) : null,
            RegrasDaPrevisaoDto.Atuais));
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

/// <summary>
/// O gado de todas as fazendas (porta do <c>Admin/Gado</c>): lotes, lugares, pesagens e o que comem, com o CSV. Base da
/// calibração futura; dados do produtor, por isso só o suporte. Tabela desconhecida: 404.
/// </summary>
public sealed class GadoDaAdminQueryHandler(RepositorioGado gado, Relogio relogio) :
    IRequestHandler<GadoDaAdminQuery, BaseResult<GadoDaAdminDto>>,
    IRequestHandler<GadoCsvQuery, BaseResult<ArquivoDto>>
{
    public const int LimiteNaTela = 200;
    private static readonly AbaDoGadoDto[] Abas =
        [new("lotes", "Lotes"), new("locais", "Onde estiveram"), new("pesagens", "Pesagens"), new("suplementos", "O que comem")];

    public async Task<BaseResult<GadoDaAdminDto>> Handle(GadoDaAdminQuery request, CancellationToken cancellationToken)
    {
        var tabela = request.Tabela ?? "lotes";
        if (!RepositorioGado.Tabelas.ContainsKey(tabela)) return BaseResult<GadoDaAdminDto>.NaoEncontrado("Tabela não encontrada.");
        var (colunas, linhas) = await gado.TabelaAsync(tabela, cancellationToken);
        return BaseResult<GadoDaAdminDto>.CreateSuccess(new GadoDaAdminDto(Abas, tabela, colunas,
            [.. linhas.Take(LimiteNaTela).Select(l => (IReadOnlyList<string>)[.. l.Select(Valor)])], linhas.Count, LimiteNaTela,
            $"/api/v1/admin/gado/csv?tabela={tabela}"));
    }

    /// <summary>CSV para planilha brasileira: ponto e vírgula, vírgula decimal, UTF-8 com BOM.</summary>
    public async Task<BaseResult<ArquivoDto>> Handle(GadoCsvQuery request, CancellationToken cancellationToken)
    {
        var tabela = request.Tabela ?? "lotes";
        if (!RepositorioGado.Tabelas.ContainsKey(tabela)) return BaseResult<ArquivoDto>.NaoEncontrado("Tabela não encontrada.");
        var (colunas, linhas) = await gado.TabelaAsync(tabela, cancellationToken);
        var texto = new System.Text.StringBuilder();
        texto.AppendLine(string.Join(';', colunas.Select(Celula)));
        foreach (var linha in linhas)
            texto.AppendLine(string.Join(';', linha.Select(v => Celula(Valor(v)))));
        var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(texto.ToString())).ToArray();
        return BaseResult<ArquivoDto>.CreateSuccess(new ArquivoDto(bytes, "text/csv; charset=utf-8", $"gado_{tabela}_{relogio.Hoje:yyyy-MM-dd}.csv"));
    }

    private string Valor(object? valor) => valor switch
    {
        null => "",
        DateTime d when d.TimeOfDay == TimeSpan.Zero && d.Kind != DateTimeKind.Utc => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        DateTime d => Formatos.Instante(new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Utc)), relogio.Fuso),
        DateTimeOffset d => Formatos.Instante(d, relogio.Fuso),
        decimal n => n.ToString("0.###", Formatos.PtBr),
        bool b => b ? "sim" : "não",
        _ => Convert.ToString(valor, System.Globalization.CultureInfo.InvariantCulture) ?? "",
    };

    private static string Celula(string texto) =>
        texto.AsSpan().IndexOfAny(";\"\n\r") >= 0 ? $"\"{texto.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : texto;
}

/// <summary>O catálogo de alimentos do confinamento (porta do OnGet do <c>Admin/Alimentos</c>), com os números como no formulário.</summary>
public sealed class AlimentosDaAdminQueryHandler(RepositorioIngredientes ingredientes, Relogio relogio) :
    IRequestHandler<AlimentosDaAdminQuery, BaseResult<AlimentosDaAdminDto>>
{
    public async Task<BaseResult<AlimentosDaAdminDto>> Handle(AlimentosDaAdminQuery request, CancellationToken cancellationToken)
    {
        static string P(decimal valor) => valor.ToString("#,##0.##", Numeros.PtBr);
        var catalogo = await ingredientes.CatalogoAsync(cancellationToken);
        return BaseResult<AlimentosDaAdminDto>.CreateSuccess(new AlimentosDaAdminDto([.. catalogo.Select(c => new AlimentoDoCatalogoDto(c.Codigo, c.Nome, c.Classe,
            c.NaoUsual, P(c.Composicao.MsPct), P(c.Composicao.PbPct), P(c.Composicao.NdtPct), P(c.Composicao.FdnPct), P(c.Composicao.EePct), c.Fonte, c.AValidar,
            c.AtualizadoEm is { } em ? Formatos.Instante(em, relogio.Fuso) : null, c.AtualizadoPor))]));
    }
}

/// <summary>
/// Os números de uma área (porta do <c>Admin/Area</c>): o que o produtor lê hoje, a resposta à chuva (a mesma conta do
/// "O que pode vir", aberta para conferir), as leituras de cada imagem, a faixa normal e o gráfico técnico. Inclusive
/// área desativada. Não existe: 404.
/// </summary>
public sealed class AreaDaAdminQueryHandler(RepositorioAreas areas, RepositorioFazendas fazendas, RepositorioLeituras leituras,
    Rebrota.Core.Servicos.ServicoPainel painel, RepositorioChuva chuva, Relogio relogio) :
    IRequestHandler<AreaDaAdminQuery, BaseResult<AreaDaAdminDto>>
{
    private static readonly string RegraDaChuva = FormattableString.Invariant(
        $"Verdejou = o NDVI subiu {Rebrota.Core.Servicos.ServicoChuva.SubidaQueVerdeja:0.00} ou mais até {Rebrota.Core.Servicos.ServicoChuva.JanelaDeResposta} dias depois, comparado com a última leitura de até {Rebrota.Core.Servicos.ServicoChuva.LeituraAntesMaxima} dias antes.");

    public async Task<BaseResult<AreaDaAdminDto>> Handle(AreaDaAdminQuery request, CancellationToken cancellationToken)
    {
        var id = request.Id;
        var area = await areas.ObterAsync(id, cancellationToken);
        var fazenda = area is null ? null : await fazendas.ObterAsync(area.FazendaId, cancellationToken);
        if (area is null || fazenda is null) return BaseResult<AreaDaAdminDto>.NaoEncontrado("Área não encontrada.");
        var hoje = relogio.Hoje;
        var situacao = (await painel.DaAreaAsync(area, hoje, cancellationToken)).Situacao;

        var serie = await chuva.ChuvaAsync(fazenda.Id, Rebrota.Core.Servicos.ServicoPainel.InicioDoHistorico, hoje, cancellationToken);
        Rebrota.Core.Servicos.RespostaAChuva? resposta = null;
        IReadOnlyList<PulsoNaAdminDto> pulsos = [];
        if (serie.Count > 0)
        {
            var validas = (await leituras.ValidasAsync([id], Rebrota.Core.Servicos.ServicoPainel.InicioDoHistorico, cancellationToken))[id];
            resposta = Rebrota.Core.Servicos.ServicoChuva.Aprender(serie, validas);
            pulsos = [.. Rebrota.Core.Servicos.ServicoChuva.PulsosAvaliados(serie, validas).OrderByDescending(p => p.Inicio)
                .Select(p => new PulsoNaAdminDto(p.Inicio, p.Mm.ToString("0", Formatos.PtBr), p.Verdejou))];
        }
        var pagina = await leituras.ListarDaAreaAsync(id, Paginas.Normalizar(request.Pagina), cancellationToken);
        var faixas = await leituras.FaixasTecnicasAsync(id, cancellationToken);
        var pontos = await leituras.PontosTecnicosAsync(id, cancellationToken);
        static string Pct(double valor) => valor.ToString("0.#", Formatos.PtBr);

        return BaseResult<AreaDaAdminDto>.CreateSuccess(new AreaDaAdminDto(area.Id, area.Nome, area.Tipo, Formatos.Tarefas(area.Tarefas), area.Ativa,
            fazenda.Id, fazenda.Nome, AdminLinks.Fazenda(fazenda.Id),
            new SeloDto(situacao.Selo.Banco(), situacao.Selo.Nome()), situacao.FrasePrincipal, [.. situacao.Frases], situacao.Situacao?.ToString(),
            situacao.PosicaoEntreAnos, situacao.AnosComparados, RegraDaChuva, serie.Count, resposta, pulsos,
            [.. pagina.Itens.Select(l => new LeituraNaAdminDto(l.Data, l.Satelite, l.CenaId, Formatos.Indice(l.Ndvi), Formatos.Indice(l.Ndti), Pct(l.PctLimpa), l.Valida))],
            pagina.Total, pagina.Numero, pagina.TotalPaginas,
            [.. faixas.Select(f => new FaixaNaAdminDto(f.Indice, f.Mes, Formatos.Indice(f.Menor), Formatos.Indice(f.P25), Formatos.Indice(f.Mediana),
                Formatos.Indice(f.P75), Formatos.Indice(f.Maior), f.AnosUsados, [.. f.Anos().Keys.Order()],
                f.AnosUsados < Rebrota.Core.Servicos.LeituraDoPastoService.MinimoAnos))],
            [.. pontos.Where(p => p.Valida).Select(p => new PontoTecnicoDto(p.Data, p.Ndvi, p.Ndti))],
            [.. pontos.Where(p => !p.Valida).Select(p => new PontoTecnicoDto(p.Data, p.Ndvi, null))], RegraDoPulsoDto.Atual));
    }
}

/// <summary>
/// Os parâmetros das contas na área técnica (porta dos OnGet do <c>Admin/Confinamento</c> e do <c>Admin/Pasto</c>): cada
/// um com o valor que vale, o padrão, a faixa aceita, a fonte e o histórico de quem mudou e por quê.
/// </summary>
public sealed class ParametrosDaAdminQueryHandler(RepositorioParametros parametros, RepositorioParametrosPasto parametrosPasto,
    RepositorioIngredientes ingredientes, ConfiguracaoGado gado, Relogio relogio) :
    IRequestHandler<ConfinamentoDaAdminQuery, BaseResult<ConfinamentoDaAdminDto>>,
    IRequestHandler<PastoDaAdminQuery, BaseResult<PastoDaAdminDto>>
{
    public async Task<BaseResult<ConfinamentoDaAdminDto>> Handle(ConfinamentoDaAdminQuery request, CancellationToken cancellationToken)
    {
        var historico = await parametros.HistoricoAsync(null, null, cancellationToken);
        var valores = ParametrosConfinamento.Montar(historico);
        var porChave = historico.ToLookup(v => v.Chave);
        return BaseResult<ConfinamentoDaAdminDto>.CreateSuccess(new ConfinamentoDaAdminDto([.. CatalogoParametros.Todos.OrderBy(p => p.Grupo).ThenBy(p => p.Ordem)
            .Select(p => new ParametroNaAdminDto(p.Chave, p.Grupo.Nome(), p.Nome, p.Unidade, CatalogoParametros.Formatar(valores[p.Chave]),
                CatalogoParametros.Formatar(p.Padrao), Faixa(p.Minimo, p.Maximo), valores.Mudou(p.Chave), p.AValidar, p.Fonte,
                [.. porChave[p.Chave].Select(v => new MudancaDeParametroDto(v.Valor is { } x ? CatalogoParametros.Formatar(x) : "padrão",
                    Formatos.Instante(v.Em, relogio.Fuso), v.Usuario, v.Motivo))]))]));
    }

    public async Task<BaseResult<PastoDaAdminDto>> Handle(PastoDaAdminQuery request, CancellationToken cancellationToken)
    {
        var historico = await parametrosPasto.HistoricoAsync(null, cancellationToken);
        var valores = ParametrosPasto.Montar(historico);
        var porChave = historico.ToLookup(v => v.Chave);
        var reservas = (await ingredientes.CatalogoAsync(cancellationToken))
            .Where(i => i.Codigo is CodigosIngrediente.Palma or CodigosIngrediente.SilagemSorgo or CodigosIngrediente.FenoBuffel);
        return BaseResult<PastoDaAdminDto>.CreateSuccess(new PastoDaAdminDto([.. CatalogoParametrosPasto.Todos.OrderBy(p => p.Grupo).ThenBy(p => p.Ordem)
            .Select(p => new ParametroNaAdminDto(p.Chave, p.Grupo.Nome(), p.Nome, p.Unidade, CatalogoParametros.Formatar(valores.Valor(p.Chave)),
                CatalogoParametros.Formatar(p.Padrao), Faixa(p.Minimo, p.Maximo), !valores.NoPadrao(p.Chave), valores.Provisorio(p.Chave),
                valores.Fonte(p.Chave) ?? "Fonte a preencher",
                [.. porChave[p.Chave].Select(v => new MudancaDeParametroDto(CatalogoParametros.Formatar(v.Valor), Formatos.Instante(v.Em, relogio.Fuso),
                    v.Usuario, v.Motivo, v.Fonte, v.Provisorio))]))],
            CatalogoParametros.Formatar(gado.KgPorUa),
            [.. reservas.Select(i => new ReservaNaAdminDto(i.Nome, CatalogoParametros.Formatar(i.Composicao.MsPct), i.AValidar, "/admin/alimentos"))]));
    }

    private static string Faixa(decimal minimo, decimal maximo) => $"{CatalogoParametros.Formatar(minimo)} a {CatalogoParametros.Formatar(maximo)}";
}

/// <summary>
/// O catálogo de protocolos e orientações (porta do OnGet do <c>Admin/Protocolos</c>), inclusive os não publicados, com
/// os campos como no formulário. Com semanas é modelo (a fazenda copia); sem semanas, orientação.
/// </summary>
public sealed class ProtocolosDaAdminQueryHandler(RepositorioModelosProtocolo catalogo, Relogio relogio) :
    IRequestHandler<ProtocolosDaAdminQuery, BaseResult<ProtocolosDaAdminDto>>
{
    public async Task<BaseResult<ProtocolosDaAdminDto>> Handle(ProtocolosDaAdminQuery request, CancellationToken cancellationToken)
    {
        static string P(decimal v) => v.ToString("0.0#", Numeros.PtBr);
        var modelos = await catalogo.ListarAsync(soPublicados: false, cancellationToken);
        return BaseResult<ProtocolosDaAdminDto>.CreateSuccess(new ProtocolosDaAdminDto([.. modelos.Select(m => new ModeloNaAdminDto(m.Id,
            m.Semanas.Count == 0 ? "Orientação" : "Modelo", m.Nome, m.Fase.Banco(), [.. m.Para.Select(c => c.Banco())], m.ComoDar, m.Cuidados, m.AvisoRegiao,
            m.Fonte, m.FonteLink, m.AValidar, m.Nota, m.Publicado, m.Ordem.ToString(Numeros.PtBr),
            [.. m.Semanas.Select(s => new SemanaNaAdminDto(P(s.PctMin), s.PctMax == s.PctMin ? null : P(s.PctMax)))],
            m.AtualizadoEm is { } em ? Formatos.Instante(em, relogio.Fuso) : null))],
            Rebrota.Core.Servicos.ServicoProtocolo.MaximoDeSemanas));
    }
}

/// <summary>As notas do clima na região (porta do OnGet do <c>Admin/Clima</c>): o produtor vê no painel e no histórico enquanto valem.</summary>
public sealed class ClimaDaAdminQueryHandler(RepositorioClima clima, Relogio relogio) : IRequestHandler<ClimaDaAdminQuery, BaseResult<ClimaDaAdminDto>>
{
    public async Task<BaseResult<ClimaDaAdminDto>> Handle(ClimaDaAdminQuery request, CancellationToken cancellationToken)
    {
        var hoje = relogio.Hoje;
        var notas = await clima.ListarAsync(cancellationToken);
        return BaseResult<ClimaDaAdminDto>.CreateSuccess(new ClimaDaAdminDto(
            [.. notas.Select(n => new NotaDoClimaDto(n.Id, n.Fenomeno, n.Fenomeno.Nome(), n.Texto, n.Fonte, n.Inicio, n.Fim, n.Ufs, n.ValeEntre(hoje, hoje)))],
            hoje, [.. Enum.GetValues<FenomenoClima>().Select(f => new OpcaoNaAdminDto(f.ToString(), f.Nome()))],
            Rebrota.Core.Servicos.ContextoClimatico.TamanhoMaximoTexto, Rebrota.Core.Servicos.ContextoClimatico.TamanhoMaximoFonte));
    }
}

/// <summary>
/// As cotações na área técnica (porta dos OnGet do <c>Admin/Cotacoes</c> e do <c>Admin/CotacoesDoDia</c>). Cotação não se
/// edita: a lançada à mão por engano sai com "Excluir"; a da busca automática não se exclui.
/// </summary>
public sealed class CotacoesDaAdminQueryHandler(RepositorioCotacoes cotacoes, RepositorioParametros parametros, RepositorioPrecoFuturo futuros,
    Rebrota.Core.Servicos.ConfiguracaoCotacoes configuracao, Relogio relogio) :
    IRequestHandler<CotacoesDaAdminQuery, BaseResult<CotacoesDaAdminDto>>,
    IRequestHandler<CotacoesDoDiaQuery, BaseResult<CotacoesDoDiaDto>>
{
    /// <summary>A fonte das praças acompanhadas: o preço vem do site do Agrolink, lançado à mão.</summary>
    public const string FonteAgrolink = "Agrolink";
    private static readonly System.Globalization.CultureInfo PtBr = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");

    public async Task<BaseResult<CotacoesDaAdminDto>> Handle(CotacoesDaAdminQuery request, CancellationToken cancellationToken)
    {
        var hoje = relogio.Hoje;
        var semAtualizacao = await cotacoes.PracasSemAtualizacaoAsync(hoje, Rebrota.Core.Servicos.ServicoCotacao.DiasSemAtualizarPraca, cancellationToken);
        var ultimas = await cotacoes.UltimasPorPracaAsync(cancellationToken);
        List<FonteDeCotacaoDto> fontes = [];
        foreach (var (codigo, nome, codigoBusca) in BuscaDeCotacoesAgora.Fontes)
            fontes.Add(new FonteDeCotacaoDto(codigo, nome, [.. (await cotacoes.BuscasAsync(codigoBusca, 5, cancellationToken)).Select(b => new BuscaNaAdminDto(
                Formatos.Instante(b.Inicio, relogio.Fuso), b.Fim is { } fim ? Formatos.Instante(fim, relogio.Fuso) : null, b.Desde, b.Ate, b.Status, b.Lidas, b.Novas,
                b.UltimaData, b.Mensagem, b.Usuario))]));
        var curva = await futuros.UltimaCurvaAsync(hoje, cancellationToken);
        var pracas = await cotacoes.PracasAsync(cancellationToken);
        var historico = await cotacoes.HistoricoAsync(null, Paginas.Normalizar(request.Pagina), cancellationToken);
        var validade = (int)(await parametros.ParametrosAsync(null, cancellationToken)).CotacaoValidadeDias;

        var pedida = !string.IsNullOrWhiteSpace(request.Praca) && request.Praca.Trim().Length <= Rebrota.Core.Servicos.ServicoCotacao.TamanhoMaximoPraca;
        var sugestao = new SugestaoDeCotacaoDto(CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, pedida ? request.Praca!.Trim() : null,
            pedida && request.Uf is { Length: 2 } uf && uf.All(char.IsAsciiLetter) ? uf.ToUpperInvariant() : "BA", hoje, pedida ? FonteAgrolink : null,
            Guid.NewGuid(), pedida);

        return BaseResult<CotacoesDaAdminDto>.CreateSuccess(new CotacoesDaAdminDto(hoje, validade,
            [.. semAtualizacao.Select(p => new PracaSemAtualizacaoDto(p.Praca, p.Uf, p.UltimaCotacao, p.DiasSemAtualizar,
                $"/admin/cotacoes?praca={Uri.EscapeDataString(p.Praca)}&uf={p.Uf}"))],
            [.. ultimas.Select(Cotacao)], fontes, configuracao.EstadosAgroDoc,
            [.. curva.Select(c => new VencimentoNaAdminDto(Rebrota.Core.Servicos.LeitorB3.Contrato(c.Vencimento), c.Vencimento, c.Pregao, Numeros.Reais(c.Ajuste)))],
            [.. pracas.Select(p => new PracaDaCotacaoDto($"{p.Uf}|{p.PracaChave}", p.Praca, p.Uf, p.Latitude, p.Longitude))],
            [.. historico.Itens.Select(Cotacao)], historico.Total, historico.Numero, historico.TotalPaginas, sugestao, Categorias(),
            Rebrota.Core.Servicos.ServicoCotacao.DiasSemAtualizarPraca));
    }

    public async Task<BaseResult<CotacoesDoDiaDto>> Handle(CotacoesDoDiaQuery request, CancellationToken cancellationToken)
    {
        var categoria = request.Categoria ?? CategoriaCotacao.BoiGordo;
        if (!Enum.IsDefined(categoria)) return BaseResult<CotacoesDoDiaDto>.NaoEncontrado("Categoria não encontrada.");
        var hoje = relogio.Hoje;
        var ultimas = await UltimasDaCategoriaAsync(cotacoes, categoria, cancellationToken);
        // A fonte de costume: a da cotação lançada à mão mais nova
        var manual = ultimas.Where(c => c.Origem == OrigemCotacao.Manual).MaxBy(c => c.CriadoEm);
        return BaseResult<CotacoesDoDiaDto>.CreateSuccess(new CotacoesDoDiaDto(categoria, categoria.Nome(), hoje, manual?.Fonte, manual?.Url, Guid.NewGuid(),
            [.. ultimas.Select(c => new LinhaDoDiaDto(c.Praca, c.Uf, c.Preco.ToString(c.Preco % 1 == 0 ? "0" : "0.00", PtBr),
                c.Data < hoje, // a que já tem o preço de hoje vem desmarcada
                Numeros.Reais(c.Preco), c.Data, c.Fonte)),
             new LinhaDoDiaDto(null, "BA", null, true, null, null, null)],
            Categorias(), hoje));
    }

    /// <summary>As praças públicas da categoria com preço por arroba, a mais nova de cada uma, em ordem de nome.</summary>
    public static async Task<List<Cotacao>> UltimasDaCategoriaAsync(RepositorioCotacoes cotacoes, CategoriaCotacao categoria, CancellationToken cancelamento) =>
        [.. (await cotacoes.UltimasPorPracaAsync(cancelamento))
            .Where(c => c.Categoria == categoria && c.Unidade == UnidadeCotacao.Arroba && c.FazendaId is null)
            .OrderBy(c => c.Uf, StringComparer.Ordinal).ThenBy(c => c.Praca, StringComparer.CurrentCulture)];

    private static CotacaoNaAdminDto Cotacao(Cotacao c) => new(c.Id, c.Categoria, c.Categoria.Nome(), Numeros.Reais(c.Preco),
        c.Unidade.Nome() + (c.PesoReferenciaKg is { } kg ? $" de {Numeros.Kg(kg)}" : ""), c.Praca, c.Uf, c.Data, c.Origem.Nome(), c.Fonte, c.Url, c.Usuario,
        c.Valendo, c.Valendo && c.Origem != OrigemCotacao.Automatica);

    internal static OpcaoNaAdminDto[] Categorias() => [.. Enum.GetValues<CategoriaCotacao>().Select(c => new OpcaoNaAdminDto(c.ToString(), c.Nome()))];
}
