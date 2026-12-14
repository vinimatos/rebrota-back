using System.Security.Cryptography;
using System.Text;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Os avisos do estoque de ração no sino ("de acordo com o que os lotes comem, o estoque acaba em X dias"), a partir da
/// situação já calculada (<see cref="ServicoEstoque.Calcular"/>):
/// <list type="bullet">
/// <item>vai acabar: um aviso em cada etapa (<see cref="Etapas"/>: 30, 15 e 7 dias), só a etapa de hoje;</item>
/// <item>acabou pela conta, com algum lote comendo (sem ninguém comendo, o produto só acabou: não há o que avisar);</item>
/// <item>chegou ao estoque mínimo que o produtor definiu;</item>
/// <item>a compra que já venceu, que vai sobrar vencida no ritmo de hoje, ou que vence parada em até 30 dias.</item>
/// </list>
/// A chave do aviso leva o produto, a etapa e a última compra ou contagem: rodar de novo não repete, e depois de
/// comprar ou contar o aviso volta a valer. A da validade leva a compra e a situação.
/// </summary>
public static class ServicoAvisosDoEstoque
{
    /// <summary>Faltando quantos dias o sino avisa (do maior para o menor dá a etapa: até 7, até 15, até 30).</summary>
    public static readonly IReadOnlyList<int> Etapas = [7, 15, 30];

    /// <summary>Compra parada (nenhum lote comendo) só vira aviso quando vence em até estes dias.</summary>
    public const int DiasDaValidadeParada = 30;

    public static IReadOnlyList<NovaNotificacao> Avisos(IEnumerable<SituacaoEstoque> situacao, Guid fazendaId, DateOnly hoje, FrasesEstoque t)
    {
        ArgumentNullException.ThrowIfNull(situacao);
        ArgumentNullException.ThrowIfNull(t);
        var link = $"/fazenda/{fazendaId}/estoque";
        var lista = new List<NovaNotificacao>();
        foreach (var s in situacao)
        {
            var nome = s.Produto.NomeNaTela;
            var produto = $"estoque:{Codigo(s.Produto)}";
            var marco = s.UltimaEntrada?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "-";
            NovaNotificacao Aviso(string chave, string titulo, string texto) => new(TipoNotificacao.Estoque, chave, hoje, titulo, texto, link);

            if (s.Nivel == NivelEstoque.Acabou)
            {
                if (s.ConsumoKgDia > 0)
                    lista.Add(Aviso($"{produto}:acabou:{marco}", Frases.Preencher(t.AvisoAcabou, ("produto", nome)), s.Frase));
            }
            else if (s.Ate is { } fim && s.ConsumoKgDia > 0 && Etapa(fim.DayNumber - hoje.DayNumber) is { } etapa)
            {
                var dias = fim.DayNumber - hoje.DayNumber;
                lista.Add(Aviso($"{produto}:{etapa}d:{marco}",
                    dias <= 1 ? Frases.Preencher(t.AvisoAcabaAmanha, ("produto", nome)) : Frases.Preencher(t.AvisoAcabaEm, ("produto", nome), ("dias", dias)),
                    s.Frase));
            }
            if (s.Nivel != NivelEstoque.Acabou && s.FraseMinimo is { } minimo)
                lista.Add(Aviso($"{produto}:minimo:{marco}", Frases.Preencher(t.AvisoMinimo, ("produto", nome)), minimo));

            foreach (var v in s.Validades.Where(v => Avisa(v, hoje)))
                lista.Add(Aviso($"validade:{v.CompraId}:{v.Nivel.Banco()}", Frases.Preencher(t.AvisoValidade, ("produto", nome)), v.Frase));
        }
        return lista;
    }

    /// <summary>A menor etapa que já chegou (nula: falta mais que a maior).</summary>
    public static int? Etapa(int diasQueFaltam) => Etapas.Where(e => diasQueFaltam <= e).Cast<int?>().FirstOrDefault();

    private static bool Avisa(ValidadeNoEstoque v, DateOnly hoje) => v.Nivel switch
    {
        NivelValidade.Vencida or NivelValidade.VaiSobrar => true,
        NivelValidade.SemConsumo => v.VenceEm.DayNumber - hoje.DayNumber <= DiasDaValidadeParada,
        _ => false,
    };

    /// <summary>O produto em poucas letras (o nome pode ser longo; a chave da notificação tem limite).</summary>
    private static string Codigo(ProdutoRacao produto)
    {
        var (tipo, nome) = produto.Chave;
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{tipo.Banco()}|{nome}")))[..16];
    }
}
