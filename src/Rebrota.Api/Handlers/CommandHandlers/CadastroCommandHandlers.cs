using System.Text.Json.Nodes;
using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Infrastructure.Email;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// Criar meu acesso (porta do <c>Cadastro/Index</c> e do <c>ServicoAcesso.PedirAcessoAsync</c>): o Rebrota funciona por
/// convite, então a conta nasce em análise e não entra até a área técnica aprovar. Sem código de confirmação; o freio é
/// por IP (<see cref="LimiteCadastro"/>, 5 contas por hora). O login já usado (ou e-mail de outra conta) não cria nada.
/// O login é o e-mail, que vira o e-mail da conta (ainda sem confirmar: confirma no primeiro código) e recebe o aviso
/// de que o pedido chegou.
/// </summary>
public sealed class PedirAcessoCommandHandler(RepositorioUsuarios usuarios, ServicoCadastro cadastro, LimiteCadastro limite, IUsuarioAtual atual,
    AvisosPorEmail avisos, Frases frases) : IRequestHandler<PedirAcessoCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(PedirAcessoCommand request, CancellationToken cancellationToken)
    {
        var textos = frases.Cadastro;
        var (errosConta, login) = cadastro.ValidarConta(request.Nome, request.Login, request.Senha, request.Confirmar);
        var cria = Criacoes(request.Cria);
        var erros = new Erros().Juntar(errosConta).Se(cria.Count == 0, "cria", textos.CriaErro);
        if (erros.Algum) return erros.Falha<AvisoDto>();

        if (!limite.Conta(atual.Ip)) return BaseResult<AvisoDto>.CreateFailure(textos.Muitos, TipoErro.Conflito);
        if (await usuarios.CriarPedidoAsync(request.Nome!.Trim(), login!, null, Senhas.GerarHash(request.Senha!), cria, cancellationToken) is not { } id)
            return Erros.Campo<AvisoDto>("login", textos.LoginEmUso);
        await usuarios.RegistrarHistoricoAsync(ResultadoAcesso.CriouConta, id, login!, atual.Ip, atual.Aparelho);
        await avisos.PedidoRecebidoAsync(login!.Contains('@', StringComparison.Ordinal) ? login : null, request.Nome!, cancellationToken);
        return BaseResult<AvisoDto>.CreateSuccess(new AvisoDto(textos.EmAnaliseTitulo, Frases.Preencher(textos.EmAnaliseTexto, ("login", login!))),
            textos.EmAnaliseTitulo);
    }

    /// <summary>As opções marcadas que existem (o resto é ignorado), sem repetir.</summary>
    internal static IReadOnlyList<Criacao> Criacoes(IEnumerable<string>? marcadas) =>
        [.. (marcadas ?? []).Select(c => ValoresBanco.TentarDoBanco<Criacao>(c, out var v) ? (Criacao?)v : null).OfType<Criacao>().Distinct()];
}

/// <summary>
/// O imóvel no SICAR para o cadastro da fazenda (o <c>BuscarAsync</c> do <c>Cadastro/Fazenda</c>): o CAR já no Rebrota
/// nem pergunta ao SICAR; o que veio de fora é relido antes de virar mapa.
/// </summary>
public sealed class ImovelDoCadastro(RepositorioFazendas fazendas, IClienteSicar sicar, ServicoCadastro cadastro, Frases frases)
{
    public sealed record Achado(PreviaFazendaCar? Previa, string? Recusa, bool SemResposta)
    {
        public bool Serve => Previa is { Cancelado: false };
    }

    public async Task<Achado> BuscarAsync(string codigo, CancellationToken cancelamento)
    {
        if (await fazendas.ComOCarAsync(codigo, cancelamento) is not null) return new Achado(null, frases.Cadastro.JaCadastrado, false);
        var resultado = await sicar.BuscarAsync(codigo, cancelamento);
        var (previa, erro) = cadastro.Previa(resultado);
        return new Achado(previa, erro, ServicoCadastro.SemResposta(resultado));
    }

    /// <summary>{ imovel: GeoJSON, pontos: [o "Você está aqui" do GPS] } para o Leaflet; nulo sem desenho.</summary>
    public JsonObject? Mapa(Achado achado, Ponto? gps)
    {
        if (!achado.Serve || JsonNode.Parse(achado.Previa!.GeoJson) is not { } desenho) return null;
        var pontos = new JsonArray();
        if (gps is { } p) pontos.Add(new JsonObject { ["tipo"] = "local", ["lat"] = p.Lat, ["lon"] = p.Lon, ["rotulo"] = frases.Cadastro.GpsVoceAqui });
        return new JsonObject { ["imovel"] = desenho, ["pontos"] = pontos };
    }
}

/// <summary>
/// "Buscar" e o botão GPS do <c>Cadastro/Fazenda</c>: pelo número, traz a prévia do imóvel; pelo GPS, acha o CAR do lugar
/// (um só, com o produtor dentro, vai direto para a prévia; mais de um, ele escolhe). Nada se grava. As recusas (fora do
/// ar, não achou, cancelado, já cadastrado, muitas buscas) voltam com 200 em <c>recusa</c>, como a tela mostrava;
/// <c>guardar</c> diz ao celular sem sinal se a busca guardada deve ficar para tentar de novo.
/// </summary>
public sealed class BuscarCarCommandHandler(RepositorioFazendas fazendas, ServicoCadastro cadastro, ServicoConsultaCar consulta,
    ConsultaPorLocal local, ImovelDoCadastro imovel, LimiteCadastro limite, IUsuarioAtual usuario, Frases frases)
    : IRequestHandler<BuscarCarCommand, BaseResult<BuscaDoCarDto>>
{
    public async Task<BaseResult<BuscaDoCarDto>> Handle(BuscarCarCommand request, CancellationToken cancellationToken)
    {
        if (!usuario.Produtor) return BaseResult<BuscaDoCarDto>.NaoEncontrado("Só o produtor cadastra a fazenda pelo CAR.");
        var textos = frases.Cadastro;
        if (await fazendas.AConferirDoProdutorAsync(usuario.Id, cancellationToken) >= ServicoCadastro.MaximoAConferir)
            return BaseResult<BuscaDoCarDto>.CreateFailure(Frases.Preencher(textos.Limite, ("n", ServicoCadastro.MaximoAConferir)), TipoErro.Conflito);

        var (ponto, precisao, erroGps) = cadastro.LerPonto(request.Lat, request.Lon, request.Precisao);
        string? numero = null;
        if (request.PeloGps)
        {
            // O mesmo ponto daria o mesmo erro: sai do celular, e o produtor marca de novo
            if (ponto is null) return Erros.Campo<BuscaDoCarDto>("gps", erroGps!);
        }
        else
        {
            var (codigo, erro) = consulta.Normalizar(request.Numero);
            if (codigo is null) return Erros.Campo<BuscaDoCarDto>("numero", erro!);
            numero = codigo;
        }
        if (!limite.Busca(usuario.Id)) return Ok(Vazio(numero, textos.Muitos, guardar: true));

        IReadOnlyList<CandidatoDoCarDto> escolher = [];
        string? recusa = null;
        var tentarDeNovo = false;
        if (request.PeloGps)
        {
            var achado = cadastro.PeloGps(await local.AcharAsync(ponto!.Value, precisao, cancellationToken), precisao);
            recusa = achado.Erro;
            tentarDeNovo = achado.TentarDeNovo;
            escolher = [.. achado.Escolher.Select(c => new CandidatoDoCarDto(c.Codigo, cadastro.LinhaDoCandidato(c), cadastro.SituacaoDoCandidato(c), c.Dentro))];
            numero = achado.Codigo;
        }
        if (numero is null) return Ok(Vazio(null, recusa, tentarDeNovo) with { Escolher = escolher });

        var resultado = await imovel.BuscarAsync(numero, cancellationToken);
        var previa = resultado.Previa;
        return Ok(new BuscaDoCarDto(numero, previa, previa is null ? null : cadastro.LinhaDaPrevia(previa),
            previa is null ? null : Frases.Preencher(textos.Situacao, ("status", previa.Situacao)), imovel.Mapa(resultado, ponto),
            escolher, resultado.Recusa ?? recusa, tentarDeNovo || resultado.SemResposta));
    }

    private static BuscaDoCarDto Vazio(string? numero, string? recusa, bool guardar) => new(numero, null, null, null, null, [], recusa, guardar);

    private static BaseResult<BuscaDoCarDto> Ok(BuscaDoCarDto busca) => BaseResult<BuscaDoCarDto>.CreateSuccess(busca);
}

/// <summary>
/// "Cadastrar" do <c>Cadastro/Fazenda</c>: busca de novo no SICAR (o desenho nunca vem do navegador), cria a fazenda com o
/// desenho e uma "Área aberta" e devolve o link do painel. A fazenda fica "a conferir": o satélite só começa depois que o
/// administrador conferir. O CAR já cadastrado, o cancelado e o que entra numa vizinha respondem 409.
/// </summary>
public sealed class CadastrarFazendaPeloCarCommandHandler(RepositorioFazendas fazendas, ServicoCadastro cadastro, ServicoConsultaCar consulta,
    ImovelDoCadastro imovel, IUsuarioAtual usuario, Frases frases) : IRequestHandler<CadastrarFazendaPeloCarCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(CadastrarFazendaPeloCarCommand request, CancellationToken cancellationToken)
    {
        if (!usuario.Produtor) return BaseResult<AvisoDto>.NaoEncontrado("Só o produtor cadastra a fazenda pelo CAR.");
        var textos = frases.Cadastro;
        if (await fazendas.AConferirDoProdutorAsync(usuario.Id, cancellationToken) >= ServicoCadastro.MaximoAConferir)
            return Conflito(Frases.Preencher(textos.Limite, ("n", ServicoCadastro.MaximoAConferir)));
        var (codigo, erro) = consulta.Normalizar(request.Numero);
        var erroNome = cadastro.ValidarNomeFazenda(request.Nome);
        var erros = new Erros().Se(codigo is null, "numero", erro ?? "").Se(erroNome is not null, "nome", erroNome ?? "");
        if (erros.Algum) return erros.Falha<AvisoDto>();

        var achado = await imovel.BuscarAsync(codigo!, cancellationToken);
        if (!achado.Serve) return Conflito(achado.Recusa ?? textos.Cancelado);
        var p = achado.Previa!;
        var resultado = await fazendas.CriarPeloCarAsync(request.Nome!.Trim(), p.Municipio, p.Uf, usuario.Id, p.Codigo, p.GeoJson, peloProdutor: true,
            cancellationToken);
        return resultado.Desfecho switch
        {
            DesfechoFazendaCar.CarJaCadastrado => Conflito(textos.JaCadastrado),
            DesfechoFazendaCar.EntraEmOutra => Conflito(textos.EntraEmOutra),
            _ => BaseResult<AvisoDto>.CreateSuccess(new AvisoDto(textos.Criada, textos.CriadaDetalhe, Destaque: textos.Criada.TrimEnd('.'),
                Id: resultado.FazendaId?.ToString(), Link: new LinkDoAvisoDto(request.Nome.Trim(), $"/fazenda/{resultado.FazendaId}")), textos.Criada),
        };
    }

    private static BaseResult<AvisoDto> Conflito(string mensagem) => BaseResult<AvisoDto>.CreateFailure(mensagem, TipoErro.Conflito);
}
