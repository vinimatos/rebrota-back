using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

using Rebrota.Api.Infrastructure;

namespace Rebrota.Api.Application.Servicos;

/// <summary>O relatório do CAR pronto para a tela do produtor: o texto de campo, o relatório de base, o mapa e quem mandou.</summary>
public sealed record TelaCarNaFazenda(RelatorioCarNaFazenda Relatorio, RelatorioCar Base, string Mapa, string EnviadoPor, FrasesCarNaFazenda Textos);

/// <summary>
/// Monta o relatório do CAR que foi enviado ao produtor (fase 2), para o aceite no sino e para a fazenda: lê a consulta
/// gravada, monta o relatório (<see cref="ServicoConsultaCar"/>) e passa para a linguagem de campo
/// (<see cref="ServicoCarNaFazenda"/>), com o mapa de rótulos sem siglas e em tarefas.
/// </summary>
public sealed class CarNaFazendaWeb(RepositorioConsultaCar repositorio, ServicoConsultaCar regras, ServicoCarNaFazenda campo, Relogio relogio)
{
    public FrasesCarNaFazenda Textos => campo.Textos;

    public async Task<TelaCarNaFazenda?> MontarAsync(EnvioCar envio, CancellationToken cancelamento)
    {
        if (await repositorio.ObterAsync(envio.ConsultaId, cancelamento) is not { } consulta) return null;
        var ocorrencias = await repositorio.OcorrenciasAsync(consulta.Id, cancelamento);
        var pontos = await repositorio.PontosAsync(consulta.Id, cancelamento);
        var hoje = relogio.Hoje;
        var base_ = regras.Montar(consulta, ocorrencias, pontos);
        var t = campo.Textos;
        var mapa = MapaConsultaCar.Montar(consulta, ocorrencias, pontos,
            o => o.Fonte switch
            {
                FonteOcorrencia.Prodes => Frases.Preencher(t.RotuloMata, ("ano", o.Ano ?? 0), ("area", ServicoCarNaFazenda.Area(o.AreaDentroHa))),
                FonteOcorrencia.AlertaMapbiomas => Frases.Preencher(t.RotuloMata, ("ano", o.DataEvento?.Year ?? 0), ("area", ServicoCarNaFazenda.Area(o.AreaDentroHa))),
                FonteOcorrencia.EmbargoIbama or FonteOcorrencia.EmbargoIcmbio => Frases.Preencher(t.RotuloEmbargo, ("area", ServicoCarNaFazenda.Area(o.AreaDentroHa))),
                _ => Frases.Preencher(t.RotuloProtegida, ("nomes", o.Nome ?? "")),
            },
            p => Frases.Preencher(p.Fonte == FontePonto.AutoInfracao ? t.RotuloMulta : t.RotuloFogo,
                ("quando", p.Data is { } d ? Datas.PorExtenso(d, hoje) : t.SemData), ("onde", campo.Onde(p))), produtor: true);
        var quem = Frases.Preencher(t.EnviadoPor, ("nome", envio.EnviadoPorNome), ("perfil", envio.EnviadoPorPerfil.Nome().ToLowerInvariant()),
            ("data", Datas.PorExtenso(HorarioOficial.Dia(envio.EnviadoEm), hoje)));
        return new(campo.Montar(base_, hoje), base_, mapa, quem, t);
    }

    /// <summary>O cartão da Visão geral do relatório mais novo aceito na fazenda (nulo se ele não mostra o que trava o crédito).</summary>
    public async Task<AlertaCarNaFazenda?> AlertaAsync(EnvioCar envio, CancellationToken cancelamento)
    {
        if (await repositorio.ObterAsync(envio.ConsultaId, cancelamento) is not { } consulta) return null;
        var ocorrencias = await repositorio.OcorrenciasAsync(consulta.Id, cancelamento);
        return campo.Alerta(regras.Montar(consulta, ocorrencias));
    }

    public string Selo(NivelSumario nivel) => nivel switch
    {
        NivelSumario.Ok => Textos.SeloOk,
        NivelSumario.Atencao => Textos.SeloAtencao,
        NivelSumario.Alerta => Textos.SeloAlerta,
        _ => Textos.SeloFaltou,
    };
}
