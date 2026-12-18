using System.Globalization;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>O imóvel do CAR como a tela do cadastro mostra antes de virar fazenda.</summary>
/// <param name="Cancelado">Cancelado no SICAR: a fazenda não entra por ele.</param>
public sealed record PreviaFazendaCar(string Codigo, string Municipio, string Uf, decimal? Tarefas, string Situacao, bool Cancelado, string GeoJson);

/// <summary>O que a busca pelo GPS deu: o CAR (um só, com o produtor dentro), a lista para escolher ou a frase de por que não deu.</summary>
/// <summary>
/// O CAR achado pelo GPS. <paramref name="TentarDeNovo"/>: o cadastro oficial não respondeu, então o ponto marcado no
/// celular continua guardado lá para buscar de novo (o produtor pode já ter saído da fazenda); nos outros casos o ponto
/// teve resposta e sai do celular.
/// </summary>
public sealed record CarPeloGps(string? Codigo, IReadOnlyList<CandidatoLocal> Escolher, string? Erro, bool TentarDeNovo = false);

/// <summary>
/// Regras do cadastro do próprio produtor, sem banco e sem tela: a conta (nome, e-mail e senha) e a fazenda
/// pelo número do CAR (o imóvel do SICAR vira a prévia; o cancelado não entra) ou pelo GPS do celular (o CAR do lugar
/// onde o produtor está; o ponto não se grava).
/// </summary>
public sealed class ServicoCadastro(Frases frases, ServicoConsultaCar consulta)
{
    /// <summary>Quantas fazendas criadas pelo CAR o produtor pode ter esperando a conferência ao mesmo tempo.</summary>
    public const int MaximoAConferir = 3;

    private FrasesCadastro Textos => frases.Cadastro;

    /// <summary>A conta nova: erros por campo ("Nome", "Login", "Senha", "Confirmar") e o e-mail normalizado (o login).</summary>
    public (Dictionary<string, string> Erros, string? Login) ValidarConta(string? nome, string? login, string? senha, string? confirmar)
    {
        var erros = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(nome) || nome.Trim().Length < 2 || nome.Trim().Length > 80) erros["Nome"] = Textos.NomeErro;
        // A conta nova entra pelo e-mail, que também é o meio de falar com o produtor; o celular (WhatsApp) vem depois
        var normalizado = login?.Contains('@', StringComparison.Ordinal) == true ? RegrasUsuario.NormalizarLogin(login) : null;
        if (normalizado is null) erros["Login"] = Textos.LoginErro;
        if (RegrasUsuario.ValidarSenha(senha) is { } erroSenha) erros["Senha"] = erroSenha;
        else if (senha != confirmar) erros["Confirmar"] = Textos.ConfirmarErro;
        return (erros, normalizado);
    }

    /// <summary>O código de convite digitado, normalizado (12 letras e números, sem os tracinhos), e o erro de formato.</summary>
    public (string? Codigo, string? Erro) LerConvite(string? digitado) =>
        RegrasConvite.Normalizar(digitado) is { } codigo ? (codigo, null) : (null, Textos.ConviteErro);

    /// <summary>Por que o convite não serve, em palavras.</summary>
    public string RecusaDoConvite(RecusaConvite recusa) => recusa switch
    {
        RecusaConvite.Usado => Textos.ConviteUsado,
        RecusaConvite.Vencido => Textos.ConviteVencido,
        RecusaConvite.Revogado => Textos.ConviteRevogado,
        RecusaConvite.OutroEmail => Textos.ConviteOutroEmail,
        _ => Textos.ConviteNaoExiste,
    };

    /// <summary>"Convite aceito" (com o e-mail, quando o convite é só para ele).</summary>
    /// <summary>"Convite aceito": com o e-mail a que está preso e, no convite que uma pessoa mandou, de quem (e de qual fazenda).</summary>
    public string ConviteAceito(string? email, string? de = null, string? fazenda = null) =>
        email is null ? Textos.ConviteAceito
        : de is null ? Frases.Preencher(Textos.ConviteAceitoEmail, ("email", email))
        : fazenda is null ? Frases.Preencher(Textos.ConviteAceitoDe, ("quem", de), ("email", email))
        : Frases.Preencher(Textos.ConviteAceitoDeFazenda, ("quem", de), ("fazenda", fazenda), ("email", email));

    /// <summary>O nome da fazenda: de 2 a 80 letras. Erro em palavras ou nulo.</summary>
    public string? ValidarNomeFazenda(string? nome) =>
        string.IsNullOrWhiteSpace(nome) || nome.Trim().Length < 2 || nome.Trim().Length > 80 ? Textos.NomeFazendaErro : null;

    /// <summary>
    /// O que o SICAR devolveu, para a tela: a prévia, ou a frase de por que não deu (fora do ar, número que não existe).
    /// A UF vem do número; o município, do SICAR (ou o código do IBGE, se veio sem nome).
    /// </summary>
    public (PreviaFazendaCar? Previa, string? Erro) Previa(ResultadoFonte<ImovelSicar> resultado)
    {
        if (resultado.Situacao == SituacaoFonte.ForaDoAr)
            return (null, Frases.Preencher(Textos.ForaDoAr, ("motivo", resultado.Motivo ?? "sem resposta")));
        if (resultado.Valor is not { } imovel) return (null, Textos.NaoAchou);
        var cancelado = imovel.Status == "CA";
        var municipio = string.IsNullOrWhiteSpace(imovel.Municipio) ? imovel.Codigo[3..10] : imovel.Municipio.Trim();
        return (new PreviaFazendaCar(imovel.Codigo, municipio, imovel.Codigo[..2], imovel.AreaHa is { } ha ? ServicoConsultaCar.EmTarefas(ha) : null,
            NomeDaSituacao(imovel.Status), cancelado, imovel.GeometriaGeoJson), cancelado ? Textos.Cancelado : null);
    }

    /// <summary>
    /// A busca pelo número ficou sem resposta (o cadastro oficial não respondeu): o que o produtor mandou do celular sem
    /// sinal continua guardado lá para buscar de novo. Não achou, cancelado ou achou: teve resposta.
    /// </summary>
    public static bool SemResposta(ResultadoFonte<ImovelSicar> resultado) => resultado.Situacao == SituacaoFonte.ForaDoAr;

    /// <summary>A situação em palavras, sem o código do SICAR ("Ativo", não "Ativo (AT)").</summary>
    private string NomeDaSituacao(string? status) =>
        status is not null && consulta.Textos.Status.TryGetValue(status, out var nome) ? nome : frases.CarNaFazenda.SituacaoDesconhecida;

    /// <summary>
    /// A localização que o celular mandou (latitude e longitude com ponto decimal, precisão em metros): o ponto e a
    /// precisão, ou a frase do erro (não veio, imprecisa demais, fora do Brasil).
    /// </summary>
    public (Ponto? Ponto, int PrecisaoM, string? Erro) LerPonto(string? lat, string? lon, string? precisao)
    {
        static double? Numero(string? texto) =>
            double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
        var (la, lo, pr) = (Numero(lat), Numero(lon), Numero(precisao));
        if (la is null || lo is null || pr is null || pr < 0 || la is < -90 or > 90 || lo is < -180 or > 180) return (null, 0, Textos.GpsErro);
        if (pr > ServicoConsultaLocal.PrecisaoMaximaM)
            return (null, 0, Frases.Preencher(Textos.GpsImpreciso, ("metros", Math.Round(pr.Value).ToString("#,##0", Numeros.PtBr))));
        var ponto = new Ponto(Math.Round(lo.Value, 7), Math.Round(la.Value, 7));
        if (ServicoConsultaLocal.UfsDoPonto(ponto).Count == 0) return (null, 0, Textos.GpsForaDoBrasil);
        return (ponto, (int)Math.Ceiling(pr.Value), null);
    }

    /// <summary>
    /// Os CARs achados onde o produtor está, para a tela: um só, com ele dentro, vai direto para a prévia; mais de um (ou
    /// um só perto, sem ele dentro), a lista para escolher; nenhum ou o SICAR fora do ar, a frase.
    /// </summary>
    public CarPeloGps PeloGps(CarsNoPonto achados, int precisaoM) => achados switch
    {
        { ForaDoAr: { } motivo } => new(null, [], Frases.Preencher(Textos.ForaDoAr, ("motivo", motivo.Length > 0 ? motivo : "sem resposta")), TentarDeNovo: true),
        { Situacao: SituacaoLocal.Consultado, Candidatos: [var unico, ..] } => new(unico.Codigo, [], null),
        { Situacao: SituacaoLocal.Escolher, Candidatos.Count: > 0 } => new(null, achados.Candidatos, null),
        _ => new(null, [], Frases.Preencher(Textos.GpsNenhum, ("metros", ServicoConsultaLocal.Raio(precisaoM)))),
    };

    /// <summary>"Jacobina/BA · 329,5 tarefas · você está dentro dela", para escolher entre os CARs achados pelo GPS.</summary>
    public string LinhaDoCandidato(CandidatoLocal c)
    {
        var municipio = string.IsNullOrWhiteSpace(c.Municipio) ? c.Codigo[3..Math.Min(10, c.Codigo.Length)] : c.Municipio.Trim();
        var tarefas = c.AreaHa is { } ha ? ServicoConsultaCar.EmTarefas(ha) : (decimal?)null;
        var distancia = c.Dentro ? Textos.GpsDentro : Frases.Preencher(Textos.GpsADistancia, ("metros", c.DistanciaM.ToString("#,##0", Numeros.PtBr)));
        return Frases.Preencher(Textos.PreviaLinha, ("municipio", municipio), ("uf", c.Codigo[..2]), ("tarefas", Tarefas.Formatar(tarefas)))
            + " · " + distancia;
    }

    /// <summary>"Situação no CAR: Cancelado." ao lado do CAR achado que não está ativo; nulo para o ativo.</summary>
    public string? SituacaoDoCandidato(CandidatoLocal c) =>
        c.Status is null or "AT" ? null : Frases.Preencher(Textos.Situacao, ("status", NomeDaSituacao(c.Status)));

    /// <summary>"Jacobina/BA · 329,5 tarefas".</summary>
    public string LinhaDaPrevia(PreviaFazendaCar p) =>
        Frases.Preencher(Textos.PreviaLinha, ("municipio", p.Municipio), ("uf", p.Uf), ("tarefas", Tarefas.Formatar(p.Tarefas)));
}
