using System.Globalization;
using MediatR;
using Npgsql;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Handlers.QueryHandlers;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// Os convites do "Criar meu acesso", pelo suporte (o responsável pela ferramenta): gerar o código (aparece só na
/// resposta; o banco guarda o hash) e revogar. As duas ações vão para a trilha do suporte.
/// </summary>
public sealed class ConvitesDoSuporteCommandHandlers(RepositorioConvites convites, RepositorioUsuarios usuarios, RepositorioSuporte suporte,
    IUsuarioAtual atual, Relogio relogio, Frases frases) :
    IRequestHandler<CriarConviteCommand, BaseResult<ConviteCriadoDto>>,
    IRequestHandler<RevogarConviteCommand, BaseResult<AvisoDto>>,
    IRequestHandler<SalvarLimitesDeConviteCommand, BaseResult<AvisoDto>>,
    IRequestHandler<GravarRegraDeConvitesCommand, BaseResult<AvisoDto>>
{
    private FrasesConvites Textos => frases.Convites;

    /// <summary>Os limites padrão de "Convidar fazendeiros" (em branco: sem limite). Vai para a trilha só o que mudou.</summary>
    public async Task<BaseResult<AvisoDto>> Handle(SalvarLimitesDeConviteCommand request, CancellationToken cancellationToken)
    {
        var produtor = Limite(request.Produtor);
        var admin = Limite(request.Admin);
        var erro = Frases.Preencher(Textos.SuporteLimiteErro, ("limite", LimiteDeConvites.Maximo));
        var erros = new Erros().Se(!produtor.Valido, "produtor", erro).Se(!admin.Valido, "admin", erro);
        if (erros.Algum) return erros.Falha<AvisoDto>();

        var novos = new LimitesPadrao(produtor.Valor, admin.Valor);
        if (await convites.PadroesAsync(cancellationToken) == novos)
        {
            var igual = new AvisoDto("Nada mudou.", JaRegistrado: true);
            return BaseResult<AvisoDto>.CreateSuccess(igual, igual.Titulo);
        }
        await convites.GravarPadroesAsync(novos, atual.Id, relogio.Agora, cancellationToken);
        await suporte.RegistrarAsync(atual.Nome, null,
            $"Mudou os limites de convite: produtor {NomeDoLimite(novos.Produtor)}, administrador {NomeDoLimite(novos.Admin)}.", cancellationToken);
        var aviso = new AvisoDto(Textos.SuporteLimites,
            $"Produtor: {NomeDoLimite(novos.Produtor)}. Administrador: {NomeDoLimite(novos.Admin)}.");
        return BaseResult<AvisoDto>.CreateSuccess(aviso, aviso.Titulo);
    }

    /// <summary>A regra de convites de uma pessoa (só produtor e administrador convidam).</summary>
    public async Task<BaseResult<AvisoDto>> Handle(GravarRegraDeConvitesCommand request, CancellationToken cancellationToken)
    {
        if (await usuarios.ObterAsync(request.Id, cancellationToken) is not { } u) return BaseResult<AvisoDto>.NaoEncontrado("Acesso não encontrado.");
        if (LimiteDeConvites.PerfilDoPadrao(u.Perfil) is null)
            return BaseResult<AvisoDto>.CreateFailure($"{u.Perfil.Nome()} não manda convites: só o produtor e o administrador.", TipoErro.Conflito);
        var limite = Limite(request.Limite);
        var erros = new Erros()
            .Se(request.Regra is not { } r || !Enum.IsDefined(r), "regra", Textos.SuporteRegraErro)
            .Se(request.Regra == RegraDeConvites.Limite && (!limite.Valido || limite.Valor is null), "limite",
                Frases.Preencher(Textos.SuporteRegraLimiteErro, ("limite", LimiteDeConvites.Maximo)));
        if (erros.Algum) return erros.Falha<AvisoDto>();

        var regra = request.Regra!.Value;
        var numero = regra == RegraDeConvites.Limite ? limite.Valor : null;
        var antes = await convites.RegraAsync(u.Id, cancellationToken);
        if (antes is not null && antes.Regra == regra && antes.Limite == numero)
        {
            // Na ficha do acesso, como as outras ações do suporte: "Nada mudou." em verde
            var igual = new AvisoDto("Nada mudou.", JaRegistrado: true) { Tipo = TipoDoAviso.Sucesso };
            return BaseResult<AvisoDto>.CreateSuccess(igual, igual.Titulo);
        }
        await convites.GravarRegraAsync(u.Id, regra, numero, cancellationToken);
        var nomeDaRegra = regra switch
        {
            RegraDeConvites.SemLimite => Textos.RegraSemLimite,
            RegraDeConvites.Limite => Frases.Preencher(Textos.RegraLimite, ("limite", numero!.Value)),
            _ => Textos.RegraPadrao,
        };
        var frase = Frases.Preencher(Textos.SuporteRegra, ("nome", u.Nome), ("regra", nomeDaRegra));
        await suporte.RegistrarAsync(atual.Nome, u.Id, frase, cancellationToken);
        var aviso = new AvisoDto(frase);
        return BaseResult<AvisoDto>.CreateSuccess(aviso, aviso.Titulo);
    }

    private static string NomeDoLimite(int? limite) => limite is { } l ? l.ToString(CultureInfo.InvariantCulture) : "sem limite";

    /// <summary>O limite digitado: em branco, sem limite (nulo); de 0 a 1000; o resto não vale.</summary>
    private static (bool Valido, int? Valor) Limite(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? (true, null)
        : int.TryParse(texto.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n is >= 0 and <= LimiteDeConvites.Maximo ? (true, n)
        : (false, null);

    public async Task<BaseResult<ConviteCriadoDto>> Handle(CriarConviteCommand request, CancellationToken cancellationToken)
    {
        var para = string.IsNullOrWhiteSpace(request.Para) ? null : request.Para.Trim();
        var email = string.IsNullOrWhiteSpace(request.Email) ? null : RegrasUsuario.NormalizarEmail(request.Email);
        var dias = Inteiro(request.Dias, RegrasConvite.DiasPadrao);
        var usos = Inteiro(request.Usos, 1);
        var erros = new Erros()
            .Se(para is { Length: < 2 or > 120 }, "para", "Escreva para quem é o convite (de 2 a 120 letras) ou deixe em branco.")
            .Se(!string.IsNullOrWhiteSpace(request.Email) && email is null, "email", "Informe um e-mail válido ou deixe em branco.")
            .Se(dias is not (>= 1 and <= RegrasConvite.DiasMaximo), "dias", $"Informe de 1 a {RegrasConvite.DiasMaximo} dias.")
            .Se(usos is not (>= 1 and <= RegrasConvite.UsosMaximo), "usos", $"Informe de 1 a {RegrasConvite.UsosMaximo} contas.")
            .Se(email is not null && usos is > 1, "usos", "O convite para um e-mail cria uma conta só.");
        if (!erros.Algum && email is not null && await usuarios.EmailEmUsoAsync(email, null, cancellationToken))
            erros.Add("email", "Este e-mail já tem acesso ao Rebrota.");
        if (erros.Algum) return erros.Falha<ConviteCriadoDto>();

        var agora = relogio.Agora;
        var expiraEm = agora.AddDays(dias!.Value);
        // 60 bits ao acaso: repetir um código é quase impossível, mas o índice único garante
        for (var tentativa = 1; ; tentativa++)
        {
            var codigo = RegrasConvite.Gerar();
            var normalizado = RegrasConvite.Normalizar(codigo)!;
            try
            {
                var id = await convites.CriarAsync(RegrasConvite.Hash(normalizado), RegrasConvite.Final(normalizado), para, email, usos!.Value, expiraEm,
                    atual.Id, agora, cancellationToken);
                var convite = (await convites.ObterAsync(id, cancellationToken))!;
                var quem = para ?? email;
                var contas = usos == 1 ? "1 conta" : $"{usos} contas";
                var validade = Formatos.Instante(expiraEm, relogio.Fuso);
                await suporte.RegistrarAsync(atual.Nome, null,
                    $"Gerou um convite (final {convite.Final}){(quem is null ? "" : $" para {quem}")}: {contas}, vale até {validade}.", cancellationToken);
                var aviso = new AvisoDto("Convite gerado.", "Passe o código ou o link à pessoa: o código aparece só agora.",
                    Destaque: codigo, Id: id.ToString(CultureInfo.InvariantCulture));
                return BaseResult<ConviteCriadoDto>.CreateSuccess(new ConviteCriadoDto(aviso, codigo, $"/cadastro?convite={codigo}",
                    ConvitesDoSuporteQueryHandler.Dto(convite, relogio)), aviso.Titulo);
            }
            catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.UniqueViolation && tentativa < 3)
            {
            }
        }
    }

    public async Task<BaseResult<AvisoDto>> Handle(RevogarConviteCommand request, CancellationToken cancellationToken)
    {
        if (await convites.ObterAsync(request.Id, cancellationToken) is not { } convite) return BaseResult<AvisoDto>.NaoEncontrado("Convite não encontrado.");
        if (!await convites.RevogarAsync(convite.Id, atual.Id, relogio.Agora, cancellationToken))
        {
            var aviso = new AvisoDto("Este convite já estava revogado.", JaRegistrado: true);
            return BaseResult<AvisoDto>.CreateSuccess(aviso, aviso.Titulo);
        }
        var quem = convite.Para ?? convite.Email;
        await suporte.RegistrarAsync(atual.Nome, null, $"Revogou o convite (final {convite.Final}){(quem is null ? "" : $" para {quem}")}.",
            cancellationToken);
        var feito = new AvisoDto("Convite revogado.", "Ninguém mais cria conta com ele. As contas já criadas continuam.");
        return BaseResult<AvisoDto>.CreateSuccess(feito, feito.Titulo);
    }

    /// <summary>Número inteiro digitado; em branco, o padrão; texto que não é número, nulo.</summary>
    private static int? Inteiro(string? texto, int padrao) =>
        string.IsNullOrWhiteSpace(texto) ? padrao
        : int.TryParse(texto.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var valor) ? valor
        : null;
}
