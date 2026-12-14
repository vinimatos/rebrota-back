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

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// Os convites do "Criar meu acesso", pelo suporte (o responsável pela ferramenta): gerar o código (aparece só na
/// resposta; o banco guarda o hash) e revogar. As duas ações vão para a trilha do suporte.
/// </summary>
public sealed class ConvitesDoSuporteCommandHandlers(RepositorioConvites convites, RepositorioUsuarios usuarios, RepositorioSuporte suporte,
    IUsuarioAtual atual, Relogio relogio) :
    IRequestHandler<CriarConviteCommand, BaseResult<ConviteCriadoDto>>,
    IRequestHandler<RevogarConviteCommand, BaseResult<AvisoDto>>
{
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
