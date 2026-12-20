using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Infrastructure.Push;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// O aviso com o app fechado: inscrever e tirar o navegador de quem entrou. O endereço só pode ser de um serviço de push
/// conhecido (<see cref="ServicosDePush"/>), e as chaves têm de ser as do padrão: um ponto da curva P-256 e o segredo de 16
/// bytes (senão o envio nem consegue cifrar).
/// </summary>
public sealed class AparelhosCommandHandlers(RepositorioAparelhos aparelhos, IUsuarioAtual atual) :
    IRequestHandler<RegistrarAparelhoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<RemoverAparelhoCommand, BaseResult<AvisoDto>>
{
    public const int MaximoDoEndereco = 2000;

    public async Task<BaseResult<AvisoDto>> Handle(RegistrarAparelhoCommand request, CancellationToken cancellationToken)
    {
        var endpoint = request.Endpoint?.Trim();
        var erros = new Erros()
            .Se(endpoint is null || endpoint.Length > MaximoDoEndereco || !ServicosDePush.Permitido(endpoint), "endpoint",
                "O navegador não mandou um endereço de aviso aceito.")
            .Se(!CifraWebPush.ChaveDoNavegadorValida(Chave(request.P256dh, 65)), "p256dh", "A chave do navegador não é válida.")
            .Se(Chave(request.Auth, 16) is null, "auth", "A chave do navegador não é válida.");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        await aparelhos.RegistrarAsync(atual.Id, endpoint!, Normalizar(request.P256dh!), Normalizar(request.Auth!), cancellationToken);
        return BaseResult<AvisoDto>.CreateSuccess(new AvisoDto("Avisos ligados neste aparelho."), "Avisos ligados neste aparelho.");
    }

    /// <summary>Sem a inscrição (já tirada ou de outra conta), responde igual: sair da conta não pode falhar por isso.</summary>
    public async Task<BaseResult<AvisoDto>> Handle(RemoverAparelhoCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Endpoint) || request.Endpoint.Length > MaximoDoEndereco)
            return Erros.Campo<AvisoDto>("endpoint", "O navegador não mandou o endereço de aviso.");
        await aparelhos.RemoverAsync(atual.Id, request.Endpoint.Trim(), cancellationToken);
        return BaseResult<AvisoDto>.CreateSuccess(new AvisoDto("Avisos desligados neste aparelho."), "Avisos desligados neste aparelho.");
    }

    /// <summary>A chave em base64url sem o preenchimento (como o navegador dá); aceita também o base64 comum.</summary>
    public static string Normalizar(string chave) => chave.Trim().TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Os bytes da chave, se ela tem o tamanho do padrão (65 bytes a pública do navegador, 16 a de autenticação).</summary>
    public static byte[]? Chave(string? valor, int bytes)
    {
        if (string.IsNullOrWhiteSpace(valor) || valor.Length > 200) return null;
        var normal = Normalizar(valor);
        if (!System.Buffers.Text.Base64Url.IsValid(normal)) return null;
        var lido = System.Buffers.Text.Base64Url.DecodeFromChars(normal);
        return lido.Length == bytes ? lido : null;
    }
}
