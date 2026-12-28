using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Handlers.QueryHandlers;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// A terra de um pasto e o exame de solo. Pasto, piquete e caatinga; a represa não. Tudo é opcional: "não sei" é resposta,
/// e o exame só precisa do laudo ou de um número.
/// </summary>
public sealed class SoloCommandHandlers(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioAreas areas, RepositorioSolo solo, ServicoSolo regra,
    Frases frases, IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<ResponderSoloCommand, BaseResult<AvisoDto>>,
    IRequestHandler<GuardarExameSoloCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirExameSoloCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(ResponderSoloCommand request, CancellationToken cancelamento)
    {
        if (await itens.AreaAsync(request.AreaId, cancelamento) is not { } area || area.Tipo == TipoArea.Represa)
            return BaseResult<AvisoDto>.NaoEncontrado("Pasto não encontrado.");
        var r = request.Respostas;
        var lidos = new Dictionary<string, string>();
        var respostas = regra.Ler(new(r.Terra, r.Pedra, r.Rasa, r.Empoca, r.PartesDiferentes, r.Capim, r.CapimOutro), lidos);
        if (lidos.Count > 0) return new Erros().Juntar(lidos).Falha<AvisoDto>();
        return await solo.ResponderAsync(contexto.Id, area.Id, respostas, usuario.Id, request.Envio, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new(frases.Solo.Salvo), frases.Solo.Salvo)
            : JaRegistrado();
    }

    public async Task<BaseResult<AvisoDto>> Handle(GuardarExameSoloCommand request, CancellationToken cancelamento)
    {
        var textos = frases.Solo;
        var erros = new Erros();
        var arquivo = Laudo(request.Arquivo, textos, erros);
        var pastos = await PastosAsync(request.Pastos, textos, erros, cancelamento);
        var lidos = new Dictionary<string, string>();
        // O arquivo recusado já tem a mensagem dele: não pede o laudo de novo
        var numeros = regra.LerExame(request.Laudo, request.Data, arquivo is not null || request.Arquivo is not null, relogio.Hoje, lidos);
        erros.Juntar(lidos);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        return await solo.GuardarExameAsync(contexto.Id, request.Data!.Value, request.Laudo.Laboratorio, numeros, request.Laudo.Observacao, arquivo, pastos,
            usuario.Id, request.Envio, cancelamento) is null
            ? JaRegistrado()
            : BaseResult<AvisoDto>.CreateSuccess(new(textos.ExameSalvo), textos.ExameSalvo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirExameSoloCommand request, CancellationToken cancelamento) =>
        await solo.ExcluirExameAsync(contexto.Id, request.LaudoId, usuario.Id, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new(frases.Solo.ExameExcluido), frases.Solo.ExameExcluido)
            : BaseResult<AvisoDto>.NaoEncontrado("Exame não encontrado.");

    /// <summary>Os pastos marcados, só os que estão na lista da fazenda agora. Um que saiu (dividido, juntado) é erro, não some calado.</summary>
    private async Task<IReadOnlyList<Guid>> PastosAsync(string? marcados, FrasesSolo textos, Erros erros, CancellationToken cancelamento)
    {
        var partes = (marcados ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (partes.Length == 0)
        {
            erros.Add("pastos", textos.ErroPastos);
            return [];
        }
        var daFazenda = (await areas.ListarDoProdutorAsync(contexto.Id, cancelamento)).Where(a => a.Tipo != TipoArea.Represa).Select(a => a.Id).ToHashSet();
        var ids = new List<Guid>();
        foreach (var parte in partes)
            if (Guid.TryParse(parte, out var id) && daFazenda.Contains(id)) ids.Add(id);
            else erros.Add("pastos", textos.ErroPastoSaiu);
        return ids;
    }

    /// <summary>A foto ou o PDF do laudo. O PDF é conferido pelo começo do arquivo, não só pelo tipo que o celular disse.</summary>
    private static FotoRetorno? Laudo(FotoEnviada? enviado, FrasesSolo textos, Erros erros)
    {
        if (enviado is not { Tamanho: > 0 }) return null;
        var pdf = string.Equals(enviado.Tipo, SoloParaATela.TipoPdf, StringComparison.OrdinalIgnoreCase);
        if (enviado.Tipo is null || !(pdf || RepositorioRetornos.TiposDeFoto.Contains(enviado.Tipo))) erros.Add("arquivo", textos.ErroArquivo);
        else if (enviado.Tamanho > RepositorioRetornos.TamanhoMaximoFoto || enviado.Conteudo is null) erros.Add("arquivo", textos.ErroArquivoGrande);
        else if (pdf && !enviado.Conteudo.AsSpan().StartsWith("%PDF-"u8)) erros.Add("arquivo", textos.ErroArquivo);
        else return new FotoRetorno(enviado.Tipo, enviado.Conteudo);
        return null;
    }

    private BaseResult<AvisoDto> JaRegistrado() =>
        BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
}
