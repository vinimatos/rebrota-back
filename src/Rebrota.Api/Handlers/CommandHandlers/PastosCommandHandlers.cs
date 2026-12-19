using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Handlers.QueryHandlers;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>Comentário e foto no retorno de uma área (porta do <c>OnPostComentario</c> de <c>Fazenda/Pastos</c>).</summary>
public sealed class ComentarRetornoCommandHandler(ItensDaFazenda itens, RepositorioRetornos retornos, IUsuarioAtual usuario)
    : IRequestHandler<ComentarRetornoCommand, BaseResult<AvisoDto>>
{
    public const int TamanhoMaximoComentario = 2000;

    public async Task<BaseResult<AvisoDto>> Handle(ComentarRetornoCommand request, CancellationToken cancelamento)
    {
        if (await itens.AreaAsync(request.AreaId, cancelamento) is null) return BaseResult<AvisoDto>.NaoEncontrado("Área não encontrada.");
        if (request.Comentario is { Length: > TamanhoMaximoComentario })
            return Erros.Campo<AvisoDto>("comentario", $"O comentário pode ter até {TamanhoMaximoComentario} letras.");
        FotoRetorno? foto = null;
        if (request.TamanhoDaFoto > 0)
        {
            if (request.TipoDaFoto is null || !RepositorioRetornos.TiposDeFoto.Contains(request.TipoDaFoto))
                return Erros.Campo<AvisoDto>("foto", "Esse arquivo não é uma foto. Escolha uma foto da câmera ou da galeria.");
            if (request.TamanhoDaFoto > RepositorioRetornos.TamanhoMaximoFoto || request.Foto is null)
                return Erros.Campo<AvisoDto>("foto", "A foto é grande demais. Tire outra ou escolha uma menor.");
            foto = new FotoRetorno(request.TipoDaFoto, request.Foto);
        }
        if (!await retornos.ComplementarAsync(request.RetornoId, request.AreaId, usuario.Id, request.Comentario, foto, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Resposta não encontrada.");
        return BaseResult<AvisoDto>.CreateSuccess(new("Obrigado! Recebemos o seu recado."), "Obrigado! Recebemos o seu recado.");
    }
}

/// <summary>Troca o nome dos pastos (porta do <c>Fazenda/Nomes</c>); erro por área em <c>campos["nomes.{área}"]</c>.</summary>
public sealed class RenomearPastosCommandHandler(ContextoDaFazenda contexto, RepositorioAreas areas, IUsuarioAtual usuario, Relogio relogio)
    : IRequestHandler<RenomearPastosCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(RenomearPastosCommand request, CancellationToken cancelamento)
    {
        var lista = await NomesQueryHandler.AreasAsync(areas, contexto.Id, cancelamento);
        var atuais = lista.ToDictionary(a => a.Id, a => a.Nome);
        // Área que não é desta fazenda não entra (como se não viesse)
        var pedidos = request.Nomes.Where(n => atuais.ContainsKey(n.Key)).ToDictionary(n => n.Key, n => n.Value);
        var (novos, erros) = NomesDosPastos.Conferir(pedidos, atuais, await areas.NomesEmUsoAsync(contexto.Id, cancelamento));
        if (erros.Count > 0)
        {
            var campos = new Erros();
            foreach (var (area, erro) in erros) campos.Add($"nomes.{area}", erro);
            return campos.Falha<AvisoDto>();
        }
        if (novos.Count == 0) return BaseResult<AvisoDto>.CreateSuccess(new("Nenhum nome mudou.") { Tipo = TipoDoAviso.Aviso }, "Nenhum nome mudou.");
        if (await areas.RenomearAsync(contexto.Id, novos, usuario.Id, relogio.Hoje, cancelamento) is { } problema)
            return BaseResult<AvisoDto>.CreateFailure(problema, TipoErro.Conflito);
        var titulo = novos.Count == 1 ? "Nome salvo." : $"{novos.Count} nomes salvos.";
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, string.Join("; ", novos.Select(n => $"{atuais[n.Key]} agora é {n.Value}"))), titulo);
    }
}
