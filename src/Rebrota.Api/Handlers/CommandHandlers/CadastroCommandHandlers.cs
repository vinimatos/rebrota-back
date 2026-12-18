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
/// Criar meu acesso (porta do <c>Cadastro/Index</c>): por enquanto o Rebrota é só por convite, então a conta só nasce com
/// um código de convite válido, gerado pelo suporte. O convite é a aprovação: a conta já nasce aprovada (em nome de
/// quem gerou o convite) e recebe o e-mail de acesso aprovado. A tela confere o código antes
/// (<see cref="ConferirConviteCommandHandler"/>), mas é aqui que vale: o convite é conferido de novo e gasto na mesma
/// transação que cria a conta (<see cref="RepositorioConvites.CriarContaAsync"/>). Os freios são por IP
/// (<see cref="LimiteCadastro"/>): 20 códigos tentados e 5 contas por hora. O login já usado (ou e-mail de outra conta)
/// não cria nada e não gasta o convite. O login é o e-mail, que vira o e-mail da conta (confirma no primeiro código).
/// </summary>
public sealed class PedirAcessoCommandHandler(RepositorioConvites convites, RepositorioUsuarios usuarios, ServicoCadastro cadastro, LimiteCadastro limite,
    IUsuarioAtual atual, AvisosPorEmail avisos, Relogio relogio, Frases frases) : IRequestHandler<PedirAcessoCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(PedirAcessoCommand request, CancellationToken cancellationToken)
    {
        var textos = frases.Cadastro;
        var (codigo, erroConvite) = cadastro.LerConvite(request.Convite);
        var (errosConta, login) = cadastro.ValidarConta(request.Nome, request.Login, request.Senha, request.Confirmar);
        var cria = Criacoes(request.Cria);
        var erros = new Erros().Se(codigo is null, "convite", erroConvite ?? "").Juntar(errosConta).Se(cria.Count == 0, "cria", textos.CriaErro);
        if (erros.Algum) return erros.Falha<AvisoDto>();

        // O código, antes de gastar a conta do IP: quem tenta adivinhar esbarra no freio dos convites
        if (!limite.Convite(atual.Ip)) return BaseResult<AvisoDto>.CreateFailure(textos.ConviteMuitos, TipoErro.Conflito);
        var hash = RegrasConvite.Hash(codigo!);
        if ((await convites.ConferirAsync(hash, login, relogio.Agora, cancellationToken)).Recusa is { } recusa) return Recusado(recusa);
        if (!limite.Conta(atual.Ip)) return BaseResult<AvisoDto>.CreateFailure(textos.Muitos, TipoErro.Conflito);

        var conta = await convites.CriarContaAsync(hash, request.Nome!, login!, Senhas.GerarHash(request.Senha!), cria, relogio.Agora, cancellationToken);
        if (conta.Recusa is { } recusaNaHora) return Recusado(recusaNaHora);
        if (conta.Id is not { } id) return Erros.Campo<AvisoDto>("login", textos.LoginEmUso);

        await usuarios.RegistrarHistoricoAsync(ResultadoAcesso.CriouConta, id, login!, atual.Ip, atual.Aparelho);
        if (await usuarios.ObterAsync(id, cancellationToken) is { } criado) await avisos.AcessoAprovadoAsync(criado, cancellationToken);
        return BaseResult<AvisoDto>.CreateSuccess(new AvisoDto(textos.Criado, Frases.Preencher(textos.CriadoTexto, ("login", login!)), Id: id.ToString(),
            Link: new LinkDoAvisoDto(textos.CriadoEntrar, "/entrar")), textos.Criado);

        // O convite preso a outro e-mail marca o e-mail; os outros motivos, o código
        BaseResult<AvisoDto> Recusado(RecusaConvite motivo) =>
            Erros.Campo<AvisoDto>(motivo == RecusaConvite.OutroEmail ? "login" : "convite", cadastro.RecusaDoConvite(motivo));
    }

    /// <summary>As opções marcadas que existem (o resto é ignorado), sem repetir.</summary>
    internal static IReadOnlyList<Criacao> Criacoes(IEnumerable<string>? marcadas) =>
        [.. (marcadas ?? []).Select(c => ValoresBanco.TentarDoBanco<Criacao>(c, out var v) ? (Criacao?)v : null).OfType<Criacao>().Distinct()];
}

/// <summary>
/// Conferir o código do convite antes do resto do cadastro (sem login): diz se serve e, quando o convite é para um
/// e-mail só, qual (a tela preenche o campo). Não gasta o uso; o cadastro confere de novo. Conta no freio de códigos
/// tentados por IP (<see cref="LimiteCadastro.Convite"/>).
/// </summary>
public sealed class ConferirConviteCommandHandler(RepositorioConvites convites, ServicoCadastro cadastro, LimiteCadastro limite, IUsuarioAtual atual,
    Relogio relogio, Frases frases) : IRequestHandler<ConferirConviteCommand, BaseResult<ConviteDoCadastroDto>>
{
    public async Task<BaseResult<ConviteDoCadastroDto>> Handle(ConferirConviteCommand request, CancellationToken cancellationToken)
    {
        var (codigo, erro) = cadastro.LerConvite(request.Codigo);
        if (codigo is null) return Erros.Campo<ConviteDoCadastroDto>("codigo", erro!);
        if (!limite.Convite(atual.Ip)) return BaseResult<ConviteDoCadastroDto>.CreateFailure(frases.Cadastro.ConviteMuitos, TipoErro.Conflito);
        var conferido = await convites.ConferirAsync(RegrasConvite.Hash(codigo), null, relogio.Agora, cancellationToken);
        if (conferido.Recusa is { } recusa) return Erros.Campo<ConviteDoCadastroDto>("codigo", cadastro.RecusaDoConvite(recusa));
        return BaseResult<ConviteDoCadastroDto>.CreateSuccess(
            new ConviteDoCadastroDto(RegrasConvite.Formatar(codigo), conferido.Email, cadastro.ConviteAceito(conferido.Email, conferido.De, conferido.Fazenda)));
    }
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
