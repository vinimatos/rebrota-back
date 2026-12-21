using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Handlers.QueryHandlers;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Infrastructure.Prints;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// "Ler de prints" do "Lançar o dia" (área técnica): confere os arquivos, lê cada print e devolve o formulário
/// preenchido pela regra do Core (<see cref="LeituraDePrintDeCotacao"/>). Não grava nada.
/// </summary>
public sealed class PrintsDeCotacaoHandler(ILeitorDeImagem leitor, RepositorioCotacoes cotacoes, Relogio relogio) :
    IRequestHandler<LerPrintsDoDiaCommand, BaseResult<CotacoesDoDiaDto>>
{
    private static readonly System.Globalization.CultureInfo PtBr = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");

    public async Task<BaseResult<CotacoesDoDiaDto>> Handle(LerPrintsDoDiaCommand request, CancellationToken cancellationToken)
    {
        var categoria = request.Categoria ?? CategoriaCotacao.BoiGordo;
        if (!Enum.IsDefined(categoria)) return Erros.Campo<CotacoesDoDiaDto>("categoria", "Escolha a categoria.");
        var arquivos = request.Arquivos;
        var problema = arquivos.Count == 0 ? "Escolha o print da tabela de cotação."
            : arquivos.Count > ImagemDoPrint.MaximoDeArquivos ? $"Mande até {ImagemDoPrint.MaximoDeArquivos} prints de uma vez."
            : arquivos.Select(a => ImagemDoPrint.Problema(a.Conteudo)).FirstOrDefault(p => p is not null);
        if (problema is not null) return Erros.Campo<CotacoesDoDiaDto>("arquivos", problema);

        List<PrintLido> prints = [];
        var semLeitura = 0;
        foreach (var arquivo in arquivos)
        {
            var lido = await leitor.LerAsync(arquivo.Conteudo, cancellationToken);
            if (lido.SemLeitor)
                return BaseResult<CotacoesDoDiaDto>.CreateFailure("A leitura de prints não está instalada neste servidor. Lance os preços à mão.", TipoErro.Conflito);
            if (lido.Texto is null) semLeitura++;
            prints.Add(LeituraDePrintDeCotacao.Ler(lido.Texto));
        }
        var hoje = relogio.Hoje;
        var ultimas = await CotacoesDaAdminQueryHandler.UltimasDaCategoriaAsync(cotacoes, categoria, cancellationToken);
        var dia = LeituraDePrintDeCotacao.Montar(prints, ultimas, hoje);
        if (dia.Lidas == 0)
            return Erros.Campo<CotacoesDoDiaDto>("arquivos", semLeitura == arquivos.Count
                ? "Não deu para ler o print. Tente de novo com um print mais nítido, só da tabela."
                : "Não achei nenhuma praça com preço. Mande o print da tabela, com o nome da praça e o preço.");

        var manual = ultimas.Where(c => c.Origem == OrigemCotacao.Manual).MaxBy(c => c.CriadoEm);
        var linhas = dia.Linhas.Select(l => new LinhaDoDiaDto(l.Praca, l.Uf, l.Preco.ToString(l.Preco % 1 == 0 ? "0" : "0.00", PtBr), l.Lancar,
            l.Ultima is { } u ? Numeros.Reais(u.Preco) : null, l.Ultima?.Data, l.Ultima?.Fonte, l.Variacao, l.Confira, l.DoPrint, l.Nova)).ToList();
        linhas.Add(new LinhaDoDiaDto(null, "BA", null, true, null, null, null));
        return BaseResult<CotacoesDoDiaDto>.CreateSuccess(new CotacoesDoDiaDto(categoria, categoria.Nome(), dia.Data,
            manual?.Fonte ?? CotacoesDaAdminQueryHandler.FonteAgrolink, manual?.Url, Guid.NewGuid(), linhas, CotacoesDaAdminQueryHandler.Categorias(), hoje,
            Leitura(dia, arquivos.Count, semLeitura)));
    }

    private static LeituraDosPrintsDto Leitura(DiaLidoDosPrints dia, int prints, int semLeitura)
    {
        var doPrint = dia.Linhas.Where(l => l.DoPrint).ToList();
        var marcadas = doPrint.Count(l => l.Lancar);
        var conferir = doPrint.Count(l => l.Confira is not null);
        var novas = doPrint.Count(l => l.Nova && l.Confira is null);
        List<string> partes = [marcadas == 0 ? "nenhuma marcada para lançar" : $"{Contar(marcadas, "marcada", "marcadas")} para lançar"];
        if (conferir > 0) partes.Add($"{conferir} para conferir");
        if (novas > 0) partes.Add(Contar(novas, "praça nova", "praças novas"));
        var resumo = $"Li {Contar(doPrint.Count, "praça", "praças")} em {Contar(prints, "print", "prints")}: "
            + (partes.Count == 1 ? partes[0] : $"{string.Join(", ", partes[..^1])} e {partes[^1]}") + ".";
        List<string> avisos = [];
        if (dia.NaoLidas > 0)
            avisos.Add($"{Contar(dia.NaoLidas, "linha parecia", "linhas pareciam")} de praça mas não deu para ler: confira no print e lance em \"Outra praça\".");
        if (semLeitura > 0) avisos.Add($"{Contar(semLeitura, "print não deu", "prints não deram")} para ler: tente de novo com um mais nítido.");
        return new LeituraDosPrintsDto(resumo, avisos.Count == 0 ? null : string.Join(" ", avisos));
    }

    private static string Contar(int n, string um, string varios) => $"{n} {(n == 1 ? um : varios)}";
}
