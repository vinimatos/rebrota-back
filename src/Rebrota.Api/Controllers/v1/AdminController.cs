using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Configurations;
using Rebrota.Api.Controllers.v1.Requests;
using Rebrota.Api.Infrastructure.Prints;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// A área técnica (porta de <c>Pages/Admin</c>): fazendas, acessos e o job do satélite. Só o administrador (e o suporte),
/// pela política <see cref="AutenticacaoConfig.PoliticaAdmin"/>; os outros recebem 403.
/// </summary>
[Route("api/v1/admin")]
[Authorize(Policy = AutenticacaoConfig.PoliticaAdmin)]
public sealed class AdminController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    /// <summary>O mesmo do protótipo para os arquivos da área técnica (o KML e os CSV do script): 10 MB.</summary>
    private const long LimiteDosArquivos = 10 * 1024 * 1024;
    private const long LimiteDosPrints = (ImagemDoPrint.MaximoDeArquivos + 1L) * ImagemDoPrint.MaximoDeBytes;
    // O dobro do arquivo de cotações: o que passa um pouco de 1 MB ainda chega ao handler, que responde com o motivo
    private const long LimiteDoArquivoDeCotacoes = 2L * ArquivoDeCotacoes.MaximoDeBytes;

    /// <summary>As fazendas, os donos para o cadastro, as divisões esperando a conferência e as tentativas de cerca dos últimos 30 dias.</summary>
    [HttpGet("fazendas")]
    public Task<ActionResult<BaseResult<FazendasDaAdminDto>>> Fazendas(CancellationToken cancelamento) =>
        Responder(new FazendasDaAdminQuery(), cancelamento);

    /// <summary>Nova fazenda (o KML vem depois). O aviso leva à fazenda.</summary>
    [HttpPost("fazendas")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CriarFazenda([FromBody] CriarFazendaNaAdminRequest corpo, CancellationToken cancelamento) =>
        Responder(new CriarFazendaNaAdminCommand(corpo.Nome, corpo.Municipio, corpo.Uf, corpo.DonoId, corpo.Tarefas), cancelamento);

    /// <summary>Nova fazenda pelo número do CAR, já conferida. CAR já cadastrado, cancelado, fora do ar ou que entra numa vizinha: 409.</summary>
    [HttpPost("fazendas/pelo-car")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CriarFazendaPeloCar([FromBody] CriarFazendaPeloCarNaAdminRequest corpo, CancellationToken cancelamento) =>
        Responder(new CriarFazendaPeloCarNaAdminCommand(corpo.Numero, corpo.Nome, corpo.DonoId), cancelamento);

    /// <summary>Os pedidos de acesso e os acessos, com as fazendas de cada um.</summary>
    [HttpGet("usuarios")]
    public Task<ActionResult<BaseResult<AcessosDaAdminDto>>> Usuarios(CancellationToken cancelamento) =>
        Responder(new AcessosDaAdminQuery(), cancelamento);

    /// <summary>Novo acesso com senha temporária. Login já usado: campo <c>login</c>.</summary>
    [HttpPost("usuarios")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CriarAcesso([FromBody] CriarAcessoRequest corpo, CancellationToken cancelamento) =>
        Responder(new CriarAcessoCommand(corpo.Nome, corpo.Login, corpo.Perfil, corpo.Senha), cancelamento);

    /// <summary>Redefinir a senha (troca no próximo acesso).</summary>
    [HttpPut("usuarios/{usuarioId:guid}/senha")]
    public Task<ActionResult<BaseResult<AvisoDto>>> RedefinirSenha(Guid usuarioId, [FromBody] RedefinirSenhaRequest corpo, CancellationToken cancelamento) =>
        Responder(new RedefinirSenhaCommand(usuarioId, corpo.Senha), cancelamento);

    /// <summary>Trocar o perfil. O próprio: 409; o mesmo perfil: <c>jaRegistrado</c>.</summary>
    [HttpPut("usuarios/{usuarioId:guid}/perfil")]
    public Task<ActionResult<BaseResult<AvisoDto>>> TrocarPerfil(Guid usuarioId, [FromBody] TrocarPerfilRequest corpo, CancellationToken cancelamento) =>
        Responder(new TrocarPerfilCommand(usuarioId, corpo.Perfil), cancelamento);

    /// <summary>Aprovar ou recusar um pedido de acesso. Já decidido: <c>jaRegistrado</c>.</summary>
    [HttpPost("usuarios/{usuarioId:guid}/decisao")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Decidir(Guid usuarioId, [FromBody] DecidirAcessoRequest corpo, CancellationToken cancelamento) =>
        Responder(new DecidirAcessoCommand(usuarioId, corpo.Aprovar), cancelamento);

    /// <summary>Desativar ou reativar um acesso. O próprio: 409.</summary>
    [HttpPut("usuarios/{usuarioId:guid}/ativo")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Ativar(Guid usuarioId, [FromBody] AtivarAcessoRequest corpo, CancellationToken cancelamento) =>
        Responder(new AtivarAcessoCommand(usuarioId, corpo.Ativo), cancelamento);

    /// <summary>As execuções do job do satélite, 50 por página.</summary>
    [HttpGet("processamentos")]
    public Task<ActionResult<BaseResult<ProcessamentosDto>>> Processamentos([FromQuery] int pagina, CancellationToken cancelamento) =>
        Responder(new ProcessamentosQuery(pagina), cancelamento);

    /// <summary>"Processar agora": grava um pedido na fila do job. Já há um: <c>jaRegistrado</c>; job fora do servidor: 409.</summary>
    [HttpPost("processamentos")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Processar(CancellationToken cancelamento) =>
        Responder(new PedirProcessamentoCommand(), cancelamento);

    /// <summary>
    /// A fazenda: dados, mapa da conferência, áreas (inclusive as desativadas), reserva legal, divisões, zonas do script,
    /// chuva, previsão, modelos e equipe. Não existe: 404.
    /// </summary>
    [HttpGet("fazendas/{id:guid}")]
    public Task<ActionResult<BaseResult<FazendaDaAdminDto>>> Fazenda(Guid id, CancellationToken cancelamento) =>
        Responder(new FazendaDaAdminQuery(id), cancelamento);

    /// <summary>Os dados da fazenda: nome, município, UF, dono e a área da planta em tarefas (vazia usa a do desenho).</summary>
    [HttpPut("fazendas/{id:guid}")]
    public Task<ActionResult<BaseResult<AvisoDto>>> AlterarFazenda(Guid id, [FromBody] CriarFazendaNaAdminRequest corpo, CancellationToken cancelamento) =>
        Responder(new AlterarFazendaNaAdminCommand(id, corpo.Nome, corpo.Municipio, corpo.Uf, corpo.DonoId, corpo.Tarefas), cancelamento);

    /// <summary>
    /// O KML com o desenho da fazenda e das áreas (<c>multipart</c>, campo <c>arquivo</c>). Área nova entra; a que já existe
    /// (pelo nome original) tem o desenho atualizado. KML inválido ou recusado pela trava do banco: erro no campo <c>arquivo</c>.
    /// </summary>
    [HttpPost("fazendas/{id:guid}/kml")]
    [RequestSizeLimit(LimiteDosArquivos)]
    [RequestFormLimits(MultipartBodyLengthLimit = LimiteDosArquivos)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<BaseResult<AvisoDto>>> ImportarKml(Guid id, IFormFile? arquivo, CancellationToken cancelamento)
    {
        byte[]? kml = null;
        if (arquivo is { Length: > 0 })
        {
            using var memoria = new MemoryStream();
            await arquivo.CopyToAsync(memoria, cancelamento);
            kml = memoria.ToArray();
        }
        return await Responder(new ImportarKmlCommand(id, kml), cancelamento);
    }

    /// <summary>O KML das áreas para o <c>analisar_fazenda.py</c>, com as partes divididas pelo produtor. Fazenda a conferir: 404.</summary>
    [HttpGet("fazendas/{id:guid}/zonas.kml")]
    public Task<IActionResult> ZonasKml(Guid id, CancellationToken cancelamento) => Arquivo(new ZonasKmlQuery(id), cancelamento);

    /// <summary>Uma área: nome, tipo, ativa, reserva legal e a área da planta. Nome repetido: campo <c>nome</c>; a trava do banco: 409.</summary>
    [HttpPut("fazendas/{id:guid}/areas/{areaId:guid}")]
    public Task<ActionResult<BaseResult<AvisoDto>>> AlterarArea(Guid id, Guid areaId, [FromBody] AlterarAreaNaAdminRequest corpo, CancellationToken cancelamento) =>
        Responder(new AlterarAreaNaAdminCommand(id, areaId, corpo.Nome, corpo.Tipo, corpo.Ativa, corpo.ReservaLegal, corpo.Tarefas), cancelamento);

    /// <summary>Conferir a fazenda que o produtor cadastrou pelo CAR. Já conferida (ou cadastrada aqui): <c>jaRegistrado</c>.</summary>
    [HttpPost("fazendas/{id:guid}/conferir")]
    public Task<ActionResult<BaseResult<AvisoDto>>> Conferir(Guid id, CancellationToken cancelamento) =>
        Responder(new ConferirFazendaCommand(id), cancelamento);

    /// <summary>Aprovar a divisão feita pelo produtor (as partes entram no KML do script). Já aprovada: <c>jaRegistrado</c>.</summary>
    [HttpPost("fazendas/{id:guid}/divisoes/{divisaoId:guid}/aprovar")]
    public Task<ActionResult<BaseResult<AvisoDto>>> AprovarDivisao(Guid id, Guid divisaoId, CancellationToken cancelamento) =>
        Responder(new AprovarDivisaoCommand(id, divisaoId), cancelamento);

    /// <summary>Pôr um acesso de produtor na equipe, como gerente ou vaqueiro. Já é da equipe: <c>jaRegistrado</c>; o banco recusou: 409.</summary>
    [HttpPost("fazendas/{id:guid}/equipe")]
    public Task<ActionResult<BaseResult<AvisoDto>>> PorNaEquipe(Guid id, [FromBody] PorNaEquipeRequest corpo, CancellationToken cancelamento) =>
        Responder(new PorNaEquipeCommand(id, corpo.UsuarioId, corpo.Papel), cancelamento);

    /// <summary>Tirar da equipe: deixa de ver a fazenda; o que lançou fica, com a pessoa como autora.</summary>
    [HttpDelete("fazendas/{id:guid}/equipe/{membroId:long}")]
    public Task<ActionResult<BaseResult<AvisoDto>>> TirarDaEquipe(Guid id, long membroId, CancellationToken cancelamento) =>
        Responder(new TirarDaEquipeNaAdminCommand(id, membroId), cancelamento);

    /// <summary>
    /// O resultado do script rodado localmente (<c>multipart</c>, um ou mais arquivos no campo <c>arquivos</c>): o
    /// <c>serie_cenas.csv</c> e, juntos ou sozinhos, o <c>serie_mensal.csv</c>, a chuva, a água das represas e os modelos.
    /// Mandar o mesmo arquivo de novo não duplica nada. Arquivo que não é do script: erro no campo <c>arquivos</c>.
    /// </summary>
    [HttpPost("fazendas/{id:guid}/resultado")]
    [RequestSizeLimit(LimiteDosArquivos)]
    [RequestFormLimits(MultipartBodyLengthLimit = LimiteDosArquivos)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<BaseResult<AvisoDto>>> ImportarResultado(Guid id, List<IFormFile> arquivos, CancellationToken cancelamento)
    {
        List<ArquivoEnviado> enviados = [];
        foreach (var arquivo in arquivos)
        {
            using var memoria = new MemoryStream();
            await arquivo.CopyToAsync(memoria, cancelamento);
            enviados.Add(new ArquivoEnviado(arquivo.FileName, memoria.ToArray()));
        }
        return await Responder(new ImportarResultadoCommand(id, enviados), cancelamento);
    }

    /// <summary>O gado de todas as fazendas numa tabela (<c>lotes</c>, <c>locais</c>, <c>pesagens</c> ou <c>suplementos</c>; até 200 linhas). Só o suporte.</summary>
    [HttpGet("gado")]
    [Authorize(Policy = AutenticacaoConfig.PoliticaSuporte)]
    public Task<ActionResult<BaseResult<GadoDaAdminDto>>> Gado([FromQuery] string? tabela, CancellationToken cancelamento) =>
        Responder(new GadoDaAdminQuery(tabela), cancelamento);

    /// <summary>A tabela do gado inteira em CSV para planilha brasileira (ponto e vírgula, vírgula decimal, UTF-8 com BOM). Só o suporte.</summary>
    [HttpGet("gado/csv")]
    [Authorize(Policy = AutenticacaoConfig.PoliticaSuporte)]
    public Task<IActionResult> GadoCsv([FromQuery] string? tabela, CancellationToken cancelamento) => Arquivo(new GadoCsvQuery(tabela), cancelamento);

    /// <summary>O catálogo de alimentos do confinamento.</summary>
    [HttpGet("alimentos")]
    public Task<ActionResult<BaseResult<AlimentosDaAdminDto>>> Alimentos(CancellationToken cancelamento) =>
        Responder(new AlimentosDaAdminQuery(), cancelamento);

    /// <summary>Corrigir um alimento do catálogo: vale para as cópias novas, não muda as que as fazendas já têm.</summary>
    [HttpPut("alimentos/{codigo}")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CorrigirAlimento(string codigo, [FromBody] CorrigirAlimentoRequest corpo, CancellationToken cancelamento) =>
        Responder(new CorrigirAlimentoCommand(codigo, corpo.Nome, corpo.Classe, corpo.NaoUsual, corpo.Ms, corpo.Pb, corpo.Ndt, corpo.Fdn, corpo.Ee, corpo.Fonte,
            corpo.AValidar), cancelamento);

    /// <summary>Os números de uma área: o que o produtor lê, a resposta à chuva, as leituras (50 por página), a faixa normal e o gráfico técnico.</summary>
    [HttpGet("areas/{id:guid}")]
    public Task<ActionResult<BaseResult<AreaDaAdminDto>>> Area(Guid id, [FromQuery] int pagina, CancellationToken cancelamento) =>
        Responder(new AreaDaAdminQuery(id, pagina), cancelamento);

    /// <summary>Os parâmetros do confinamento: valor, padrão, faixa, fonte, "a validar" e o histórico de cada um.</summary>
    [HttpGet("confinamento")]
    public Task<ActionResult<BaseResult<ConfinamentoDaAdminDto>>> Confinamento(CancellationToken cancelamento) =>
        Responder(new ConfinamentoDaAdminQuery(), cancelamento);

    /// <summary>Mudar um parâmetro do confinamento (vale para as fazendas sem número próprio), com o motivo. Chave desconhecida: 404.</summary>
    [HttpPut("confinamento/{chave}")]
    public Task<ActionResult<BaseResult<AvisoDto>>> MudarParametroConfinamento(string chave, [FromBody] MudarParametroConfinamentoRequest corpo,
        CancellationToken cancelamento) =>
        Responder(new MudarParametroConfinamentoCommand(chave, corpo.Valor, corpo.Motivo), cancelamento);

    /// <summary>Os parâmetros do pasto e do rebanho, a unidade animal e a matéria seca das reservas (só para ler).</summary>
    [HttpGet("pasto")]
    public Task<ActionResult<BaseResult<PastoDaAdminDto>>> Pasto(CancellationToken cancelamento) => Responder(new PastoDaAdminQuery(), cancelamento);

    /// <summary>Mudar um parâmetro do pasto (vale para todas as fazendas), com o motivo, a fonte e se é provisório. Chave desconhecida: 404.</summary>
    [HttpPut("pasto/{chave}")]
    public Task<ActionResult<BaseResult<AvisoDto>>> MudarParametroPasto(string chave, [FromBody] MudarParametroPastoRequest corpo, CancellationToken cancelamento) =>
        Responder(new MudarParametroPastoCommand(chave, corpo.Valor, corpo.Motivo, corpo.Fonte, corpo.Provisorio), cancelamento);

    /// <summary>O catálogo de protocolos e orientações, inclusive os não publicados.</summary>
    [HttpGet("protocolos")]
    public Task<ActionResult<BaseResult<ProtocolosDaAdminDto>>> Protocolos(CancellationToken cancelamento) =>
        Responder(new ProtocolosDaAdminQuery(), cancelamento);

    /// <summary>Cadastrar um modelo (com semanas) ou orientação (sem semanas). Nome repetido: campo <c>nome</c>.</summary>
    [HttpPost("protocolos")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CadastrarModelo([FromBody] ModeloProtocoloRequest corpo, CancellationToken cancelamento) =>
        Responder(Modelo(null, corpo), cancelamento);

    /// <summary>Corrigir um modelo: vale para quem usar daqui em diante; o que as fazendas já copiaram não muda.</summary>
    [HttpPut("protocolos/{modeloId:long}")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CorrigirModelo(long modeloId, [FromBody] ModeloProtocoloRequest corpo, CancellationToken cancelamento) =>
        Responder(Modelo(modeloId, corpo), cancelamento);

    /// <summary>As notas do clima na região e os fenômenos para escolher.</summary>
    [HttpGet("clima")]
    public Task<ActionResult<BaseResult<ClimaDaAdminDto>>> Clima(CancellationToken cancelamento) => Responder(new ClimaDaAdminQuery(), cancelamento);

    /// <summary>Criar uma nota do clima (o produtor vê no painel e no histórico enquanto vale).</summary>
    [HttpPost("clima")]
    public Task<ActionResult<BaseResult<AvisoDto>>> CriarNotaClima([FromBody] NotaClimaRequest corpo, CancellationToken cancelamento) =>
        Responder(new GravarNotaClimaCommand(null, corpo.Fenomeno, corpo.Texto, corpo.Fonte, corpo.Inicio, corpo.Fim, corpo.Ufs), cancelamento);

    /// <summary>Alterar uma nota do clima.</summary>
    [HttpPut("clima/{notaId:long}")]
    public Task<ActionResult<BaseResult<AvisoDto>>> AlterarNotaClima(long notaId, [FromBody] NotaClimaRequest corpo, CancellationToken cancelamento) =>
        Responder(new GravarNotaClimaCommand(notaId, corpo.Fenomeno, corpo.Texto, corpo.Fonte, corpo.Inicio, corpo.Fim, corpo.Ufs), cancelamento);

    /// <summary>Encerrar hoje: a nota sai do painel e continua no histórico do período em que valeu.</summary>
    [HttpPost("clima/{notaId:long}/encerrar")]
    public Task<ActionResult<BaseResult<AvisoDto>>> EncerrarNotaClima(long notaId, CancellationToken cancelamento) =>
        Responder(new EncerrarNotaClimaCommand(notaId), cancelamento);

    /// <summary>Apagar uma nota do clima (como no protótipo).</summary>
    [HttpDelete("clima/{notaId:long}")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ApagarNotaClima(long notaId, CancellationToken cancelamento) =>
        Responder(new ApagarNotaClimaCommand(notaId), cancelamento);

    private static GravarModeloProtocoloCommand Modelo(long? id, ModeloProtocoloRequest corpo) => new(id, corpo.Nome, corpo.Fase, corpo.Para, corpo.ComoDar,
        corpo.Cuidados, corpo.AvisoRegiao, corpo.Fonte, corpo.FonteLink, corpo.AValidar, corpo.Nota, corpo.Publicado, corpo.Ordem, corpo.Semanas);

    /// <summary>
    /// As cotações: praças sem atualização, a mais nova de cada praça, as buscas automáticas, a curva da bolsa, as praças com
    /// o ponto, o histórico (50 por página) e o formulário. Com <c>?praca=&amp;uf=</c>, o formulário vem preenchido.
    /// </summary>
    [HttpGet("cotacoes")]
    public Task<ActionResult<BaseResult<CotacoesDaAdminDto>>> Cotacoes([FromQuery] int pagina, [FromQuery] string? praca, [FromQuery] string? uf,
        CancellationToken cancelamento) =>
        Responder(new CotacoesDaAdminQuery(pagina, praca, uf), cancelamento);

    /// <summary>Lançar uma cotação de outra fonte. Reenvio com o mesmo <c>envio</c>: <c>jaRegistrado</c>.</summary>
    [HttpPost("cotacoes")]
    public Task<ActionResult<BaseResult<AvisoDto>>> LancarCotacao([FromBody] LancarCotacaoRequest corpo, CancellationToken cancelamento) =>
        Responder(new LancarCotacaoCommand(corpo.Categoria, corpo.Unidade, corpo.PesoReferenciaKg, corpo.Praca, corpo.Uf, corpo.Data, corpo.Preco, corpo.Fonte,
            corpo.Url, corpo.Envio), cancelamento);

    /// <summary>Excluir a cotação lançada por engano: sai das contas e fica no histórico. A da busca automática ou já excluída: 404.</summary>
    [HttpDelete("cotacoes/{cotacaoId:long}")]
    public Task<ActionResult<BaseResult<AvisoDto>>> ExcluirCotacao(long cotacaoId, CancellationToken cancelamento) =>
        Responder(new ExcluirCotacaoCommand(cotacaoId), cancelamento);

    /// <summary>Gravar (ou corrigir) o ponto de uma praça, colado do mapa ("latitude, longitude"): o produtor passa a ver a distância.</summary>
    [HttpPut("cotacoes/pracas/ponto")]
    public Task<ActionResult<BaseResult<AvisoDto>>> PontoDaPraca([FromBody] PontoDaPracaRequest corpo, CancellationToken cancelamento) =>
        Responder(new GravarPontoDaPracaCommand(corpo.Praca, corpo.Ponto), cancelamento);

    /// <summary>"Buscar agora" (<c>seagri</c>, <c>bolsa</c> ou <c>agrodoc</c>): roda por trás; as rodadas aparecem nas cotações. Fonte desconhecida: 404.</summary>
    [HttpPost("cotacoes/buscas/{fonte}")]
    public Task<ActionResult<BaseResult<AvisoDto>>> BuscarAgora(string fonte, CancellationToken cancelamento) =>
        Responder(new BuscarCotacoesAgoraCommand(fonte), cancelamento);

    /// <summary>"Lançar o dia" de uma categoria: as praças com o último preço já preenchido e a "Outra praça".</summary>
    [HttpGet("cotacoes/dia")]
    public Task<ActionResult<BaseResult<CotacoesDoDiaDto>>> CotacoesDoDia([FromQuery] CategoriaCotacao? categoria, CancellationToken cancelamento) =>
        Responder(new CotacoesDoDiaQuery(categoria), cancelamento);

    /// <summary>
    /// "Ler de prints": até 5 prints (PNG ou JPG, 5 MB cada, campo <c>arquivos</c>) de uma tabela de cotação, como a do
    /// Agrolink. Devolve o "Lançar o dia" preenchido (praça, preço, variação, dia), com o que precisa de conferência
    /// desmarcado e o motivo. Não grava: quem lança é a pessoa, pelo <c>POST cotacoes/dia</c>.
    /// </summary>
    [HttpPost("cotacoes/dia/prints")]
    [RequestSizeLimit(LimiteDosPrints)]
    [RequestFormLimits(MultipartBodyLengthLimit = LimiteDosPrints)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<BaseResult<CotacoesDoDiaDto>>> LerPrintsDoDia([FromQuery] CategoriaCotacao? categoria, List<IFormFile> arquivos,
        CancellationToken cancelamento)
    {
        List<ArquivoEnviado> enviados = [];
        // Arquivo a mais nem é copiado (o pedido inteiro já tem teto): o handler responde com o motivo
        foreach (var arquivo in arquivos.Take(ImagemDoPrint.MaximoDeArquivos + 1))
        {
            using var memoria = new MemoryStream();
            await arquivo.CopyToAsync(memoria, cancelamento);
            enviados.Add(new ArquivoEnviado(arquivo.FileName, memoria.ToArray()));
        }
        return await Responder(new LerPrintsDoDiaCommand(categoria, enviados), cancelamento);
    }

    /// <summary>
    /// "Mandar o arquivo": o JSON das cotações do dia que o job gera (campo <c>arquivo</c>, até 1 MB; <c>fonte</c>, a do
    /// formulário, vazia: Agrolink). Grava na hora cada praça com UF, dia e preço, sem conferência, e devolve o "Lançar o
    /// dia" só com as praças que vieram repetidas com preços diferentes, para escolher. O mesmo arquivo de novo não duplica.
    /// </summary>
    [HttpPost("cotacoes/dia/arquivo")]
    [RequestSizeLimit(LimiteDoArquivoDeCotacoes)]
    [RequestFormLimits(MultipartBodyLengthLimit = LimiteDoArquivoDeCotacoes)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<BaseResult<CotacoesDoDiaDto>>> LancarArquivoDoDia([FromQuery] CategoriaCotacao? categoria, IFormFile? arquivo,
        [FromForm] string? fonte, CancellationToken cancelamento)
    {
        ArquivoEnviado? enviado = null;
        if (arquivo is not null)
        {
            using var memoria = new MemoryStream();
            await arquivo.CopyToAsync(memoria, cancelamento);
            enviado = new ArquivoEnviado(arquivo.FileName, memoria.ToArray());
        }
        return await Responder(new LancarArquivoDoDiaCommand(categoria, fonte, enviado), cancelamento);
    }

    /// <summary>Gravar o dia: as praças marcadas, mesmo dia e mesma fonte, por arroba. Reenvio: <c>jaRegistrado</c>.</summary>
    [HttpPost("cotacoes/dia")]
    public Task<ActionResult<BaseResult<AvisoDto>>> LancarDia([FromBody] LancarDiaRequest corpo, CancellationToken cancelamento) =>
        Responder(new LancarDiaCommand(corpo.Categoria, corpo.Data, corpo.Fonte, corpo.Endereco, corpo.Envio, corpo.Linhas), cancelamento);
}
