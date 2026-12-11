using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Como terminou o pedido de consulta.</summary>
public enum DesfechoConsulta { Feita, Reaproveitada, CodigoInvalido, Limite, NaoAchado, SicarForaDoAr }

/// <summary>O desfecho, a consulta (feita ou reaproveitada) e a mensagem para o campo quando não deu.</summary>
public sealed record ResultadoConsultaCar(DesfechoConsulta Desfecho, Guid? Id = null, string? Mensagem = null, DateTimeOffset? Quando = null);

/// <summary>
/// Faz a consulta: confere o código, reaproveita a do mesmo CAR feita há pouco, respeita o limite por hora, busca o imóvel
/// no SICAR e, com o contorno, busca ao mesmo tempo o bioma e os polígonos do INPE, os embargos e os autos de infração do
/// IBAMA e os focos de queimada do INPE, os alertas do MapBiomas Alerta, o que o CAR declara, as parcelas certificadas do
/// INCRA e, pelo serviço de recortes, o relevo, o uso do solo e a pastagem, e grava tudo de uma vez (os processos minerários
/// saem da base da ANM no banco). Cada fonte tem o próprio tempo limite e a que falha não segura as outras. Sem o imóvel do
/// SICAR nada é gravado (não há contorno para cruzar); com o SICAR e sem outra fonte, a consulta sai com o que veio e diz o
/// que faltou. Cliente nulo: a fonte não é consultada (situação nula, como nas consultas de antes dela).
/// </summary>
public sealed class ConsultaPorCar(ServicoConsultaCar regras, IClienteSicar sicar, IClienteInpe inpe, IClienteIbama ibama,
    IClienteQueimadas queimadas, RepositorioConsultaCar repositorio, ConfiguracaoConsultaCar configuracao,
    IClienteAlerta? alerta = null, IClienteCarTemas? carTemas = null, IClienteIncra? incra = null, IClienteRecortes? recortes = null)
{
    public async Task<ResultadoConsultaCar> ConsultarAsync(Guid usuarioId, string? numero, bool deNovo, DateTimeOffset agora,
        CancellationToken cancelamento = default)
    {
        var (codigo, erro) = regras.Normalizar(numero);
        if (codigo is null) return new(DesfechoConsulta.CodigoInvalido, Mensagem: erro);
        var t = regras.Textos;

        if (!deNovo && await repositorio.RecenteAsync(usuarioId, codigo, agora.AddHours(-configuracao.HorasParaReaproveitar), cancelamento) is { } recente)
            return new(DesfechoConsulta.Reaproveitada, recente.Id, Quando: recente.Quando);
        if (await repositorio.ContarDesdeAsync(usuarioId, agora.AddHours(-1), cancelamento) >= configuracao.LimitePorHora)
            return new(DesfechoConsulta.Limite, Mensagem: Frases.Preencher(t.Limite, ("limite", configuracao.LimitePorHora)));

        var imovel = await sicar.BuscarAsync(codigo, cancelamento);
        if (imovel.Situacao == SituacaoFonte.ForaDoAr)
            return new(DesfechoConsulta.SicarForaDoAr, Mensagem: Frases.Preencher(t.SicarForaDoAr, ("motivo", imovel.Motivo ?? "")));
        if (imovel.Valor is not { } achado) return new(DesfechoConsulta.NaoAchado, Mensagem: t.NaoAchado);

        var (ponto, retangulo) = await repositorio.PontoERetanguloAsync(achado.GeometriaGeoJson, cancelamento);
        // Pontos a até 1 km também entram (o foco é o centro de um pixel de ~1 km; o auto, onde o fiscal estava)
        var emVolta = retangulo.Ampliado(ServicoConsultaCar.MetrosAoRedor);
        var noInpe = BuscarNoInpeAsync(codigo[..2], ponto, retangulo, cancelamento);
        var embargos = ibama.EmbargosAsync(retangulo, cancelamento);
        var autos = ibama.AutosAsync(emVolta, cancelamento);
        var focos = queimadas.FocosAsync(emVolta, configuracao.QueimadasDesde, HorarioOficial.Dia(agora).Year, cancelamento);
        var uf = codigo[..2];
        var alertas = Talvez(alerta, c => c.AlertasAsync(codigo, cancelamento));
        var temas = Talvez(carTemas, c => c.TemasAsync(codigo, cancelamento));
        var certificadas = Talvez(incra, c => c.CertificadasAsync(uf, retangulo, cancelamento));
        var relevo = Talvez(recortes, c => c.RelevoAsync(achado.GeometriaGeoJson, uf, cancelamento));
        var cobertura = Talvez(recortes, c => c.CoberturaAsync(achado.GeometriaGeoJson, uf, cancelamento));
        var pastagem = Talvez(recortes, c => c.PastagemAsync(achado.GeometriaGeoJson, uf, cancelamento));
        var baseMineracao = repositorio.BaseMineracaoAsync(uf, cancelamento);
        var (bioma, prodes, areas, poligonos) = await noInpe;
        var (e, a, f) = (await embargos, await autos, await focos);
        var (al, te, ce, re, co, pa, mi) = (await alertas, await temas, await certificadas, await relevo, await cobertura, await pastagem, await baseMineracao);

        var situacoes = new SituacoesConsulta(prodes, areas, e.Situacao, a.Situacao, f.Situacao, configuracao.QueimadasDesde);
        var complemento = new ComplementoConsulta
        {
            Alertas = al?.Situacao,
            // Base da ANM nunca carregada: a fonte não está ligada; carregada, mas não para a UF: não dá para dizer que não há processo
            Mineracao = !mi.Ligada ? null : mi.CarregadaEm is null ? SituacaoFonte.ForaDoAr : SituacaoFonte.Ok,
            MineracaoBaseEm = mi.CarregadaEm,
            CarTemas = te?.Situacao,
            CarRetificacoes = te?.Valor?.Retificacoes,
            CarUltimaRetificacao = te?.Valor?.UltimaRetificacao,
            Certificacao = ce?.Situacao,
            CertificacaoSnci = ce is null ? null : configuracao.ConsultaSnci,
            Relevo = re?.Situacao,
            DadosRelevo = re?.Valor,
            Cobertura = co?.Situacao,
            CoberturaReferencia = co?.Valor?.Referencia,
            CoberturaAno = co?.Valor?.Ano,
            Pastagem = pa?.Situacao,
            PastagemReferencia = pa?.Valor?.Referencia,
            PastagemAno = pa?.Valor?.Ano,
            // Mapa que veio pela metade não entra: a área de cada classe ficaria errada
            Camadas = [.. Inteiras(te?.Situacao, te?.Valor?.Camadas), .. Inteiras(re?.Situacao, re?.Valor?.Classes),
                .. Inteiras(co?.Situacao, co?.Valor?.Camadas), .. Inteiras(pa?.Situacao, pa?.Valor?.Camadas)],
        };
        var id = await repositorio.GravarAsync(usuarioId, achado, bioma, situacoes,
            [.. poligonos, .. e.Valor ?? [], .. al?.Valor ?? [], .. ce?.Valor ?? []],
            [.. a.Valor ?? [], .. f.Valor ?? []], complemento, cancelamento);
        return new(DesfechoConsulta.Feita, id);
    }

    /// <summary>Busca na fonte se o cliente existe; sem ele, a fonte não é consultada (nulo).</summary>
    private static async Task<ResultadoFonte<T>?> Talvez<TCliente, T>(TCliente? cliente, Func<TCliente, Task<ResultadoFonte<T>>> buscar)
        where TCliente : class =>
        cliente is null ? null : await buscar(cliente);

    private static IEnumerable<CamadaFonte> Inteiras(SituacaoFonte? situacao, IReadOnlyList<CamadaFonte>? camadas) =>
        situacao == SituacaoFonte.Ok ? camadas ?? [] : [];

    private async Task<(Bioma? Bioma, SituacaoFonte Prodes, SituacaoFonte Areas, IReadOnlyList<PoligonoFonte> Poligonos)> BuscarNoInpeAsync(
        string uf, Ponto ponto, Retangulo retangulo, CancellationToken cancelamento)
    {
        var daUf = ServicoConsultaCar.BiomasDaUf.TryGetValue(uf, out var lista) ? lista : [];
        var bioma = await inpe.BiomaAsync(ponto, daUf, cancelamento);
        // Na divisa entre biomas o ponto pode cair num bioma que a UF quase não tem: procura nos outros
        if (bioma is { Situacao: SituacaoFonte.Ok, Valor: null })
            bioma = await inpe.BiomaAsync(ponto, [.. Enum.GetValues<Bioma>().Except(daUf)], cancelamento);
        if (bioma.Situacao != SituacaoFonte.Ok) return (null, SituacaoFonte.ForaDoAr, SituacaoFonte.ForaDoAr, []);
        if (bioma.Valor is not { } achado) return (null, SituacaoFonte.SemDado, SituacaoFonte.SemDado, []);

        var desmatamento = inpe.DesmatamentoAsync(achado, retangulo, cancelamento);
        var areas = inpe.AreasProtegidasAsync(achado, retangulo, cancelamento);
        var (d, a) = (await desmatamento, await areas);
        return (achado, d.Situacao, a.Situacao, [.. d.Valor ?? [], .. a.Valor ?? []]);
    }
}
