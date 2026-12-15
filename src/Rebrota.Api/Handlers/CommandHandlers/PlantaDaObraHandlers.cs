using System.Text.Json;
using System.Text.Json.Nodes;
using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Infrastructure.Planta;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// A planta do projeto na obra de curral: mandar a foto ou o PDF (vai para a fila de leitura e a rota volta na hora),
/// ver a leitura com a conferência do servidor, dizer "Está certo" e ler de novo. A leitura é feita em segundo plano
/// (<see cref="Jobs.LeituraDePlantas"/>); a tela pergunta de novo até sair de "lendo".
/// </summary>
public sealed class PlantaDaObraHandlers(ContextoDaFazenda contexto, RepositorioMelhorias melhorias, RepositorioPlantas plantas,
    ILeitorDePlanta leitor, FilaDePlantas fila, Frases frases, IUsuarioAtual usuario) :
    IRequestHandler<PlantaDaObraCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ConferirPlantaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<LerPlantaDeNovoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<PlantaDaObraQuery, BaseResult<PlantaDaObraDto>>,
    IRequestHandler<ArquivoDaPlantaQuery, BaseResult<ArquivoDto>>
{
    /// <summary>A foto vai inteira para a leitura, e a leitura não aceita imagem maior que isso.</summary>
    public const long TamanhoMaximoFoto = 5 * 1024 * 1024;

    private const string NaoEncontrada = "Obra não encontrada.";
    private const string SemPlanta = "Esta obra não tem planta.";
    private const string Arquivada = "Esta obra está arquivada: volte ela para a lista antes de mudar.";
    private FrasesPlanta T => frases.Planta;

    /// <summary>A obra de curral que pode mudar; senão, a falha (404, 409).</summary>
    private async Task<(Melhoria? Obra, BaseResult<AvisoDto>? Falha)> ObraAsync(long melhoria, CancellationToken cancelamento) =>
        await melhorias.ObterAsync(contexto.Id, melhoria, cancelamento) switch
        {
            null => (null, BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada)),
            { Arquivada: true } => (null, BaseResult<AvisoDto>.CreateFailure(Arquivada, TipoErro.Conflito)),
            { Tipo: not TipoMelhoria.Curral } => (null, BaseResult<AvisoDto>.CreateFailure(T.SoCurral, TipoErro.Conflito)),
            var obra => (obra, null),
        };

    public async Task<BaseResult<AvisoDto>> Handle(PlantaDaObraCommand q, CancellationToken cancelamento)
    {
        var (obra, falha) = await ObraAsync(q.Melhoria, cancelamento);
        if (falha is not null) return falha;
        if (!leitor.Ligado) return Erros.Campo<AvisoDto>("arquivo", T.SemLeitor);
        var tipo = q.Arquivo?.Tipo?.ToLowerInvariant();
        var limite = tipo == "application/pdf" ? RepositorioPlantas.TamanhoMaximo : TamanhoMaximoFoto;
        var erros = new Erros();
        if (q.Arquivo is not { Tamanho: > 0 } arquivo) erros.Add("arquivo", T.ArquivoFalta);
        else if (tipo is null || !RepositorioPlantas.Tipos.Contains(tipo)) erros.Add("arquivo", T.ArquivoTipo);
        else if (arquivo.Tamanho > limite || arquivo.Conteudo is null)
            erros.Add("arquivo", Frases.Preencher(T.ArquivoGrande, ("limite", $"{limite / (1024 * 1024)} MB")));
        else if (!ConteudoBate(tipo, arquivo.Conteudo)) erros.Add("arquivo", T.ArquivoTipo);
        if (erros.Algum) return erros.Falha<AvisoDto>();

        var guardada = await plantas.GuardarAsync(contexto.Id, obra!.Id, tipo!, q.Arquivo!.Conteudo!, q.Arquivo.Nome, usuario.Id, q.Envio, cancelamento);
        if (guardada is not { } g) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
        if (!g.Nova) return BaseResult<AvisoDto>.CreateSuccess(new(frases.SemSinal.JaRegistrado, JaRegistrado: true), frases.SemSinal.JaRegistrado);
        fila.Por(g.Id);
        return BaseResult<AvisoDto>.CreateSuccess(new(T.Mandada, Detalhe: T.Lendo), T.Mandada);
    }

    public async Task<BaseResult<AvisoDto>> Handle(ConferirPlantaCommand q, CancellationToken cancelamento)
    {
        var (obra, falha) = await ObraAsync(q.Melhoria, cancelamento);
        if (falha is not null) return falha;
        if (await plantas.ConferirAsync(contexto.Id, obra!.Id, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.CreateSuccess(new(T.ConferidaAviso), T.ConferidaAviso);
        // Já conferida (o mesmo toque duas vezes): tudo certo
        return await plantas.ValendoAsync(contexto.Id, obra.Id, cancelamento) switch
        {
            null => BaseResult<AvisoDto>.NaoEncontrado(SemPlanta),
            { Situacao: SituacaoPlanta.Conferida } => BaseResult<AvisoDto>.CreateSuccess(new(T.ConferidaAviso, JaRegistrado: true), T.ConferidaAviso),
            _ => BaseResult<AvisoDto>.CreateFailure("A planta ainda não foi lida.", TipoErro.Conflito),
        };
    }

    public async Task<BaseResult<AvisoDto>> Handle(LerPlantaDeNovoCommand q, CancellationToken cancelamento)
    {
        var (obra, falha) = await ObraAsync(q.Melhoria, cancelamento);
        if (falha is not null) return falha;
        if (!leitor.Ligado) return BaseResult<AvisoDto>.CreateFailure(T.SemLeitor, TipoErro.Conflito);
        if (await plantas.LerDeNovoAsync(contexto.Id, obra!.Id, cancelamento) is { } id)
        {
            fila.Por(id);
            return BaseResult<AvisoDto>.CreateSuccess(new(T.Mandada, Detalhe: T.Lendo), T.Mandada);
        }
        return await plantas.ValendoAsync(contexto.Id, obra.Id, cancelamento) is null
            ? BaseResult<AvisoDto>.NaoEncontrado(SemPlanta)
            : BaseResult<AvisoDto>.CreateSuccess(new(T.Lendo, JaRegistrado: true), T.Lendo);
    }

    public async Task<BaseResult<PlantaDaObraDto>> Handle(PlantaDaObraQuery q, CancellationToken cancelamento)
    {
        if (await melhorias.ObterAsync(contexto.Id, q.Melhoria, cancelamento) is not { } obra)
            return BaseResult<PlantaDaObraDto>.NaoEncontrado(NaoEncontrada);
        if (await plantas.ValendoAsync(contexto.Id, obra.Id, cancelamento) is not { } planta)
            return BaseResult<PlantaDaObraDto>.NaoEncontrado(SemPlanta);
        var leitura = planta.Situacao is SituacaoPlanta.Lida or SituacaoPlanta.Conferida ? LeituraDaPlanta.Ler(planta.Leitura) : null;
        var falha = planta.Falha switch
        {
            FalhaPlanta.NaoEntendida => T.FalhaNaoEntendida,
            FalhaPlanta.Indisponivel => T.FalhaIndisponivel,
            FalhaPlanta.Recusada => T.FalhaRecusada,
            _ => null,
        };
        return BaseResult<PlantaDaObraDto>.CreateSuccess(new(planta.Situacao.Banco(), falha, planta.Tipo, planta.NomeArquivo, planta.Tamanho,
            planta.CriadaEm, planta.LidaEm, planta.ConferidaEm, !contexto.SoLeitura && !obra.Arquivada, leitura,
            leitura is null ? null : ConferenciaDaPlanta.Conferir(leitura, T),
            leitura is null ? null : ModeloPronto(leitura, T),
            $"/api/v1/fazendas/{contexto.Id}/melhorias/{obra.Id}/planta/arquivo"));
    }

    public async Task<BaseResult<ArquivoDto>> Handle(ArquivoDaPlantaQuery q, CancellationToken cancelamento) =>
        await plantas.ArquivoAsync(contexto.Id, q.Melhoria, cancelamento) is { } arquivo
            ? BaseResult<ArquivoDto>.CreateSuccess(new(arquivo.Conteudo, arquivo.Tipo, arquivo.Nome))
            : BaseResult<ArquivoDto>.NaoEncontrado(SemPlanta);

    /// <summary>As peças da planta no formato dos modelos prontos do editor (o nome e o tamanho da obra no detalhe).</summary>
    public static JsonNode? ModeloPronto(LeituraDaPlanta leitura, FrasesPlanta t)
    {
        ArgumentNullException.ThrowIfNull(leitura);
        ArgumentNullException.ThrowIfNull(t);
        var detalhe = Frases.Preencher(t.TamanhoTotal, ("largura", Numeros.Metros((decimal)Math.Round(leitura.Envolvente.LarguraM, 2))),
            ("profundidade", Numeros.Metros((decimal)Math.Round(leitura.Envolvente.ProfundidadeM, 2))));
        return JsonSerializer.SerializeToNode(PlantaEmPecas.ParaOEditor(leitura, t.Titulo, detalhe));
    }

    /// <summary>O começo do arquivo bate com o tipo que veio (o tipo do navegador não basta).</summary>
    public static bool ConteudoBate(string tipo, byte[] conteudo)
    {
        ArgumentNullException.ThrowIfNull(conteudo);
        static bool Comeca(byte[] c, int de, params byte[] marca) => c.Length >= de + marca.Length && c.AsSpan(de, marca.Length).SequenceEqual(marca);
        return tipo switch
        {
            "application/pdf" => Comeca(conteudo, 0, "%PDF"u8.ToArray()),
            "image/jpeg" => Comeca(conteudo, 0, 0xFF, 0xD8, 0xFF),
            "image/png" => Comeca(conteudo, 0, 0x89, 0x50, 0x4E, 0x47),
            "image/webp" => Comeca(conteudo, 0, "RIFF"u8.ToArray()) && Comeca(conteudo, 8, "WEBP"u8.ToArray()),
            _ => false,
        };
    }
}
