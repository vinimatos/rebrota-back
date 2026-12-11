using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Como ficou o ponto depois da busca; <see cref="ConsultaId"/> quando virou consulta.</summary>
/// <param name="Novo">Falso quando o mesmo ponto chegou de novo (reenvio do celular): nada foi buscado.</param>
public sealed record ResultadoLocal(Guid LocalId, SituacaoLocal Situacao, Guid? ConsultaId = null, string? Motivo = null, bool Novo = true);

/// <summary>
/// Consulta pela localização: grava o ponto marcado (sempre, mesmo se a busca falhar), procura no SICAR os imóveis em
/// volta dele nas camadas das UFs do ponto, mede no PostGIS a distância de cada um e, com um só CAR com o ponto dentro,
/// faz a consulta por CAR de sempre (<see cref="ConsultaPorCar"/>, que reaproveita a das últimas horas). Mais de um, o
/// profissional escolhe; o SICAR fora do ar deixa o ponto esperando, com o motivo, para buscar de novo.
/// </summary>
public sealed class ConsultaPorLocal(ServicoConsultaLocal regras, ConsultaPorCar consulta, IClienteSicar sicar,
    RepositorioConsultaLocal repositorio, ConfiguracaoConsultaCar configuracao)
{
    private FrasesConsultaLocal T => regras.Textos;

    /// <summary>Grava o ponto e busca o CAR. O mesmo ponto de novo (mesmo envio) só devolve como ele está.</summary>
    public async Task<ResultadoLocal> MarcarAsync(Guid usuarioId, PontoMarcado ponto, DateTimeOffset agora, CancellationToken cancelamento = default)
    {
        var (id, novo) = await repositorio.CriarAsync(usuarioId, ponto, agora, cancelamento);
        var local = (await repositorio.ObterAsync(id, cancelamento))!;
        if (!novo) return Resultado(local) with { Novo = false };
        return await BuscarAsync(local, agora, cancelamento);
    }

    /// <summary>Busca (ou busca de novo) o CAR do ponto. O ponto que já virou consulta fica como está.</summary>
    public async Task<ResultadoLocal> BuscarAsync(ConsultaLocal local, DateTimeOffset agora, CancellationToken cancelamento = default)
    {
        if (local.Situacao == SituacaoLocal.Consultado) return Resultado(local);
        if (await repositorio.BuscasDesdeAsync(local.UsuarioId, agora.AddHours(-1), cancelamento) >= configuracao.LimitePorHora)
            return await RegistrarAsync(local, SituacaoLocal.Esperando, Frases.Preencher(T.MotivoLimite, ("limite", configuracao.LimitePorHora)),
                null, null, buscou: false, agora, cancelamento);

        var (situacao, candidatos, foraDoAr) = await AcharAsync(local.Ponto, local.PrecisaoM, cancelamento);
        if (foraDoAr is not null)
            return await RegistrarAsync(local, SituacaoLocal.Esperando, Frases.Preencher(T.MotivoSicar, ("motivo", foraDoAr)),
                null, null, buscou: true, agora, cancelamento);
        if (situacao == SituacaoLocal.Consultado)
            return await ConsultarAsync(local, candidatos[0].Codigo, candidatos, SituacaoLocal.Esperando, buscou: true, agora, cancelamento);
        return await RegistrarAsync(local, situacao, null, candidatos, null, buscou: true, agora, cancelamento);
    }

    /// <summary>
    /// Os CARs no ponto e em volta dele (até o raio da precisão), sem gravar nada: a busca da consulta pela localização e
    /// a do produtor que cadastra a fazenda pelo GPS. <see cref="CarsNoPonto.ForaDoAr"/>: o SICAR de alguma UF do ponto
    /// não respondeu (a situação fica "esperando", nunca "nenhum").
    /// </summary>
    public async Task<CarsNoPonto> AcharAsync(Ponto ponto, int precisaoM, CancellationToken cancelamento = default)
    {
        var raio = ServicoConsultaLocal.Raio(precisaoM);
        var retangulo = ServicoConsultaLocal.RetanguloDeBusca(ponto, raio);
        var respostas = await Task.WhenAll(ServicoConsultaLocal.UfsDoPonto(ponto)
            .Select(uf => sicar.BuscarNoRetanguloAsync(uf, retangulo, cancelamento)));
        // Uma UF que não respondeu pode ser a do imóvel: não dá para dizer que só há os das outras
        if (respostas.FirstOrDefault(r => r.Situacao != SituacaoFonte.Ok) is { } falhou)
            return new CarsNoPonto(SituacaoLocal.Esperando, [], falhou.Motivo ?? "");

        List<ImovelSicar> imoveis = [.. respostas.SelectMany(r => r.Valor ?? []).DistinctBy(i => i.Codigo, StringComparer.Ordinal)];
        var distancias = await repositorio.DistanciasAsync(ponto, imoveis, cancelamento);
        var (situacao, candidatos) = ServicoConsultaLocal.Decidir(imoveis.Where(i => distancias.ContainsKey(i.Codigo))
            .Select(i => new CandidatoLocal(i.Codigo, i.Municipio, i.AreaHa, i.Status, distancias[i.Codigo])), raio);
        return new CarsNoPonto(situacao, candidatos, null);
    }

    /// <summary>O profissional escolheu um dos CARs da lista. Nulo: o código não é da lista (ou o ponto não está para escolher).</summary>
    public async Task<ResultadoLocal?> EscolherAsync(ConsultaLocal local, string? codigo, DateTimeOffset agora, CancellationToken cancelamento = default)
    {
        if (local.Situacao != SituacaoLocal.Escolher || local.Candidatos.FirstOrDefault(c => c.Codigo == codigo) is not { } escolhido) return null;
        return await ConsultarAsync(local, escolhido.Codigo, local.Candidatos, SituacaoLocal.Escolher, buscou: false, agora, cancelamento);
    }

    /// <summary>
    /// A consulta por CAR do código achado ou escolhido. Sem ela (SICAR fora do ar, limite por hora), o ponto volta para
    /// <paramref name="seNaoDer"/> com o motivo.
    /// </summary>
    private async Task<ResultadoLocal> ConsultarAsync(ConsultaLocal local, string codigo, IReadOnlyList<CandidatoLocal> candidatos,
        SituacaoLocal seNaoDer, bool buscou, DateTimeOffset agora, CancellationToken cancelamento)
    {
        var r = await consulta.ConsultarAsync(local.UsuarioId, codigo, deNovo: false, agora, cancelamento);
        if (r.Desfecho is DesfechoConsulta.Feita or DesfechoConsulta.Reaproveitada)
            return await RegistrarAsync(local, SituacaoLocal.Consultado, null, candidatos, r.Id, buscou, agora, cancelamento);
        var motivo = r.Desfecho switch
        {
            DesfechoConsulta.SicarForaDoAr or DesfechoConsulta.Limite => r.Mensagem,
            _ => T.MotivoNaoAchado,
        };
        return await RegistrarAsync(local, seNaoDer, motivo, candidatos, null, buscou, agora, cancelamento);
    }

    private async Task<ResultadoLocal> RegistrarAsync(ConsultaLocal local, SituacaoLocal situacao, string? motivo,
        IReadOnlyList<CandidatoLocal>? candidatos, Guid? consultaId, bool buscou, DateTimeOffset agora, CancellationToken cancelamento)
    {
        if (await repositorio.RegistrarAsync(local.Id, situacao, motivo, candidatos, consultaId, buscou, agora, cancelamento))
            return new ResultadoLocal(local.Id, situacao, consultaId, motivo);
        // Outra busca do mesmo ponto (toque duplo) chegou antes e já fez a consulta: vale a dela
        return Resultado((await repositorio.ObterAsync(local.Id, cancelamento))!);
    }

    private static ResultadoLocal Resultado(ConsultaLocal l) => new(l.Id, l.Situacao, l.ConsultaId, l.Motivo);
}
