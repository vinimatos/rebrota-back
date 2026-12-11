using Rebrota.Api.Application.Dto;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// As frases do cartão "Quanto o lote vai dar" (porta do <c>Gado/_ContaDoLote</c> do protótipo, que montava as frases na
/// própria página): a API entrega tudo pronto, e o front só desenha.
/// </summary>
public static class ContaDoLoteNaTela
{
    public static ContaDoLoteDto Montar(ContaNaTela c, ServicoResultadoDoLote regra, Frases frases, DateOnly hoje)
    {
        var t = frases.ResultadoLote;
        var link = $"/lote/{c.Lote.Id}/conta";
        if (c.Resultado is not { } r)
            return new(c.FaltaCompra, c.FaltaGanho, null, null, null, null, null, null, [], null, [], null, [], [], regra.ComoFunciona, link);

        var selo = r.Situacao == SituacaoResultado.SemPreco ? null
            : new SeloDto(SeloDoResultado.Selo(r.Situacao).Banco(), SeloDoResultado.Texto(r.Situacao, t));
        var manchete = regra.Manchete(r);
        var deOndeVeio = regra.DeOndeVeio(r, c.CustoMesCabeca, c.OrigemCusto, c.Conta!.Suplemento is > 0, c.SuplementoDia).ToList();
        if (c.Arroba is { } praca)
            deOndeVeio.Add(Frases.Preencher(t.ArrobaDaPraca, ("valor", Numeros.Reais(praca.Preco)), ("praca", praca.Cotacao.Praca),
                ("data", Formatos.Data(praca.Cotacao.Data, hoje))));
        return new(false, false, selo, r.Situacao.Banco(), manchete ?? t.SemPreco,
            manchete is null ? null : regra.ComAArroba(r.Arroba!.Value, deHoje: true), regra.Equilibrio(r), regra.Venda(r, hoje),
            c.GanhoAbaixo is { } abaixo ? regra.FrasesGanhoAbaixo(abaixo, hoje) : [], regra.Fase(r.FaseAtual), regra.Fases(r, hoje), regra.Faixa(r),
            [.. regra.Custos(r).Select(x => new RotuloValorDto(x.Rotulo, x.Valor))], deOndeVeio, regra.ComoFunciona, link);
    }
}
