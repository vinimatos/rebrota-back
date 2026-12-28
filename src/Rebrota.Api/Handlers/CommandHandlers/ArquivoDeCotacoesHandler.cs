using System.Globalization;
using MediatR;
using Rebrota.Api.Application;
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
/// "Mandar o arquivo" do "Lançar o dia" (área técnica): lê o JSON das cotações, grava na hora o que a regra do Core
/// (<see cref="ArquivoDeCotacoes"/>) separou para lançar e devolve o formulário só com as praças repetidas, para a pessoa
/// escolher o preço e lançar como sempre (<c>POST cotacoes/dia</c>).
/// </summary>
public sealed class ArquivoDeCotacoesHandler(RepositorioCotacoes cotacoes, IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<LancarArquivoDoDiaCommand, BaseResult<CotacoesDoDiaDto>>
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Registros com problema citados pelo nome no detalhe; os demais vão em "e mais N".</summary>
    private const int DeForaCitados = 5;

    public async Task<BaseResult<CotacoesDoDiaDto>> Handle(LancarArquivoDoDiaCommand request, CancellationToken cancellationToken)
    {
        var categoria = request.Categoria ?? CategoriaCotacao.BoiGordo;
        if (!Enum.IsDefined(categoria)) return Erros.Campo<CotacoesDoDiaDto>("categoria", "Escolha a categoria.");
        var fonte = string.IsNullOrWhiteSpace(request.Fonte) ? CotacoesDaAdminQueryHandler.FonteAgrolink : request.Fonte.Trim();
        if (fonte.Length > ServicoCotacao.TamanhoMaximoFonte)
            return Erros.Campo<CotacoesDoDiaDto>("fonte", $"Use até {ServicoCotacao.TamanhoMaximoFonte} letras.");

        var conteudo = request.Arquivo?.Conteudo ?? [];
        var (lido, problema) = ArquivoDeCotacoes.Ler(conteudo);
        if (lido is null) return Erros.Campo<CotacoesDoDiaDto>("arquivo", problema!);
        if (ArquivoDeCotacoes.CategoriaDoProduto(lido.Produto) is { } doArquivo && doArquivo != categoria)
            return Erros.Campo<CotacoesDoDiaDto>("arquivo", $"O arquivo é de {doArquivo.Nome().ToLowerInvariant()}: mande na aba {doArquivo.Nome()}.");

        var hoje = relogio.Hoje;
        var datas = lido.Registros.Select(r => r.Data).OfType<DateOnly>().Where(d => d <= ServicoCotacao.UltimoDiaDoLancamento(hoje)).ToList();
        var noSistema = datas.Count == 0 ? [] : await cotacoes.PublicasNoPeriodoAsync(categoria, datas.Min(), datas.Max(), cancellationToken);
        var ultimas = await CotacoesDaAdminQueryHandler.UltimasDaCategoriaAsync(cotacoes, categoria, cancellationToken);
        var separado = ArquivoDeCotacoes.Separar(categoria, lido, noSistema, ultimas, ArquivoDeCotacoes.Envio(categoria, conteudo), hoje);
        if (separado.Lancar.Count == 0 && separado.Repetidas.Count == 0 && separado.JaEstavam == 0)
            return Erros.Campo<CotacoesDoDiaDto>("arquivo", $"Nenhuma cotação do arquivo deu para lançar. {DeFora(separado.DeFora)}");

        var lancadas = separado.Lancar.Count == 0 ? 0
            : await cotacoes.LancarVariasAsync(categoria, fonte, lido.Url, separado.Lancar, usuario.Id, cancellationToken);

        // As repetidas do dia mais novo vão para o formulário (ele lança um dia só); as de outro dia, citadas no detalhe
        var dia = separado.Repetidas.Count > 0 ? separado.Repetidas.Max(r => r.Data)
            : datas.GroupBy(d => d).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key).Select(g => g.Key).DefaultIfEmpty(hoje).First();
        var linhas = separado.Repetidas.Where(r => r.Data == dia)
            .SelectMany(r => r.Precos.Select(p => new LinhaDoDiaDto(r.Praca, r.Uf, p.ToString(p % 1 == 0 ? "0" : "0.00", PtBr), false,
                r.Ultima is { } u ? Numeros.Reais(u.Preco) : null, r.Ultima?.Data, r.Ultima?.Fonte,
                Confira: $"Veio com {r.Precos.Count} preços no arquivo ({string.Join(" e ", r.Precos.Select(Numeros.Reais))}): marque o certo.",
                DoPrint: true, Nova: r.Ultima is null)))
            .ToList();
        linhas.Add(new LinhaDoDiaDto(null, "BA", null, true, null, null, null));

        var arquivo = Resultado(categoria, separado, lancadas, datas, dia, hoje);
        return BaseResult<CotacoesDoDiaDto>.CreateSuccess(new CotacoesDoDiaDto(categoria, categoria.Nome(), dia, fonte, lido.Url, Guid.NewGuid(), linhas,
            CotacoesDaAdminQueryHandler.Categorias(), hoje, Arquivo: arquivo), arquivo.Resumo);
    }

    private static ArquivoDoDiaDto Resultado(CategoriaCotacao categoria, ArquivoSeparado separado, int lancadas, List<DateOnly> datas, DateOnly dia,
        DateOnly hoje)
    {
        // A que ia ser gravada mas já estava com o mesmo código (o mesmo arquivo de novo, ao mesmo tempo) também já estava
        var jaEstavam = separado.JaEstavam + separado.Lancar.Count - lancadas;
        var repetidas = separado.Repetidas.Count;
        var resumo = lancadas > 0 ? $"{Contar(lancadas, "cotação lançada", "cotações lançadas")} do arquivo."
            : repetidas > 0 ? "Nenhuma cotação nova no arquivo."
            : "As cotações do arquivo já estavam lançadas.";

        List<string> partes = [$"{categoria.Nome()}, {Dias(datas)}."];
        // O preço de amanhã (a coleta da noite) fica guardado: o produtor só vê quando o dia chega
        if (lancadas > 0 && separado.Lancar.Where(c => c.Data > hoje).Select(c => c.Data).Distinct().ToList() is [var amanha])
            partes.Add($"O preço de {Data(amanha, "dd/MM")} passa a valer à meia-noite.");
        var doDia = separado.Repetidas.Count(r => r.Data == dia);
        if (doDia > 0)
            partes.Add($"{Contar(doDia, "praça veio", "praças vieram")} com preços diferentes no mesmo dia: marque o preço certo abaixo e lance.");
        var outroDia = separado.Repetidas.Where(r => r.Data != dia).ToList();
        if (outroDia.Count > 0)
            partes.Add($"Repetidas em outro dia, para lançar à mão: {string.Join(", ", outroDia.Select(r => $"{r.Praca} ({Data(r.Data, "dd/MM")})"))}.");
        if (jaEstavam > 0 && (lancadas > 0 || repetidas > 0))
            partes.Add($"{Contar(jaEstavam, "já estava lançada", "já estavam lançadas")} com o mesmo preço.");
        var novas = lancadas > 0 ? separado.Novas : 0;
        if (novas > 0)
            partes.Add($"{Contar(novas, "praça nova", "praças novas")}: o ponto no mapa fica em Cotações, para o produtor ver a distância.");
        if (separado.DeFora.Count > 0) partes.Add(DeFora(separado.DeFora));
        return new ArquivoDoDiaDto(resumo, string.Join(" ", partes), lancadas, repetidas);
    }

    /// <summary>"Ficaram de fora, com problema no arquivo: Itabuna (preço), sem nome (praça) e mais 2."</summary>
    private static string DeFora(IReadOnlyList<RegistroDeFora> deFora)
    {
        var citados = string.Join(", ", deFora.Take(DeForaCitados).Select(d => $"{d.Praca ?? "sem nome"} ({d.Problema})"));
        var resto = deFora.Count > DeForaCitados ? $" e mais {deFora.Count - DeForaCitados}" : "";
        return $"{(deFora.Count == 1 ? "Ficou de fora" : "Ficaram de fora")}, com problema no arquivo: {citados}{resto}.";
    }

    /// <summary>"21/12/2026" ou "de 20/12 a 21/12/2026".</summary>
    private static string Dias(List<DateOnly> datas)
    {
        if (datas.Count == 0) return "sem dia válido";
        var (de, ate) = (datas.Min(), datas.Max());
        return de == ate ? Data(ate, "dd/MM/yyyy") : $"de {Data(de, de.Year == ate.Year ? "dd/MM" : "dd/MM/yyyy")} a {Data(ate, "dd/MM/yyyy")}";
    }

    private static string Data(DateOnly dia, string formato) => dia.ToString(formato, CultureInfo.InvariantCulture);

    private static string Contar(int n, string um, string varios) => $"{n} {(n == 1 ? um : varios)}";
}
