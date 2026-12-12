using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Handlers.QueryHandlers;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// O curral (porta de <c>OnPost</c> e <c>OnPostExcluir</c> de <c>Confinamento/Curral</c>): cadastrar (com <c>envio</c>),
/// corrigir no lugar (com a <c>versao</c>: 409 se outra pessoa corrigiu) e excluir (com gado dentro: 409).
/// </summary>
public sealed class CurralCommandHandlers(ContextoDaFazenda contexto, RepositorioCurrais currais, Frases frases, IUsuarioAtual usuario) :
    IRequestHandler<CurralCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirCurralCommand, BaseResult<AvisoDto>>
{
    private string Voltar => $"/fazenda/{contexto.Id}/confinamento";

    public async Task<BaseResult<AvisoDto>> Handle(CurralCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var t = frases.Confinamento;
        Curral? atual = null;
        if (q.CurralId is { } c && (atual = await currais.ObterAsync(id, c, cancelamento)) is null)
            return BaseResult<AvisoDto>.NaoEncontrado("Curral não encontrado.");
        var fontes = await currais.FontesDeAguaAsync(id, cancelamento);
        if (atual?.Fonte is { } fonte && !fontes.Any(o => o.Valor == fonte.Valor)) fontes = [.. fontes, fonte];
        var nomeEmUso = !string.IsNullOrWhiteSpace(q.Nome) && await currais.NomeEmUsoAsync(id, q.Nome, atual?.Id, cancelamento);
        var (novo, conferido) = ServicoCurral.Conferir(q.Nome, q.Comprimento, q.Largura, q.Cocho, q.CochoDoisLados, q.SombraComprimento, q.SombraLargura,
            q.Agua, fontes, nomeEmUso, q.Latitude, q.Longitude);
        if (novo?.Ponto is { } ponto && !await currais.PontoNaFazendaAsync(id, ponto, cancelamento)) conferido["Ponto"] = t.PontoFora;
        var erros = new Erros().Juntar(conferido);
        if (erros.Algum || novo is null) return erros.Falha<AvisoDto>();

        var link = new LinkDoAvisoDto(t.Titulo, Voltar);
        if (atual is { } a)
        {
            switch (await currais.CorrigirAsync(id, a.Id, novo, usuario.Id, q.Versao, cancelamento))
            {
                case ResultadoCorrecao.NaoEncontrado: return BaseResult<AvisoDto>.NaoEncontrado("Curral não encontrado.");
                case ResultadoCorrecao.AlteradoPorOutro: return BaseResult<AvisoDto>.CreateFailure(t.AlteradoPorOutro, TipoErro.Conflito);
            }
            return BaseResult<AvisoDto>.CreateSuccess(new(t.Corrigido, novo.Nome, Id: a.Id.ToString(), Link: link), t.Corrigido);
        }
        var novoId = await currais.CadastrarAsync(id, novo, usuario.Id, q.Envio, cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new(t.Cadastrado, novo.Nome, Destaque: t.Cadastrado.TrimEnd('.'), Id: novoId.ToString(), Link: link),
            t.Cadastrado);
    }

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirCurralCommand q, CancellationToken cancelamento)
    {
        var t = frases.Confinamento;
        if (await currais.ObterAsync(contexto.Id, q.CurralId, cancelamento) is not { } atual) return BaseResult<AvisoDto>.NaoEncontrado("Curral não encontrado.");
        switch (await currais.ExcluirAsync(contexto.Id, atual.Id, usuario.Id, cancelamento))
        {
            case ExclusaoDoCurral.NaoEncontrado: return BaseResult<AvisoDto>.NaoEncontrado("Curral não encontrado.");
            case ExclusaoDoCurral.ComGado: return BaseResult<AvisoDto>.CreateFailure(t.ExcluirComGado, TipoErro.Conflito);
        }
        return BaseResult<AvisoDto>.CreateSuccess(new(t.Excluido, atual.Nome, Link: new(t.Titulo, Voltar)), t.Excluido);
    }
}

/// <summary>
/// Os números do confinamento da fazenda (porta de <c>OnPost</c> e <c>OnPostSistema</c> de <c>Confinamento/Numeros</c>):
/// mudar grava um número só desta fazenda, com o motivo; voltar solta a fazenda. Nada se apaga.
/// </summary>
public sealed class NumerosDoConfinamentoCommandHandlers(ContextoDaFazenda contexto, RepositorioParametros parametros, IUsuarioAtual usuario) :
    IRequestHandler<MudarNumeroDoConfinamentoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<VoltarNumeroDoConfinamentoCommand, BaseResult<AvisoDto>>
{
    private string Endereco => $"/fazenda/{contexto.Id}/confinamento/numeros";

    public async Task<BaseResult<AvisoDto>> Handle(MudarNumeroDoConfinamentoCommand q, CancellationToken cancelamento)
    {
        if (CatalogoParametros.Obter(q.Chave) is not { } parametro) return BaseResult<AvisoDto>.NaoEncontrado("Número não encontrado.");
        var motivo = q.Motivo?.Trim() ?? "";
        var erros = new Erros()
            .Se(CatalogoParametros.ValidarValor(parametro, Numeros.Ler(q.Valor)) is not null, "valor", CatalogoParametros.ValidarValor(parametro, Numeros.Ler(q.Valor)) ?? "")
            .Se(motivo.Length < 3, "motivo", "Diga por que mudou (ex.: boletim da Embrapa de 2027, conferido pelo zootecnista).")
            .Se(motivo.Length > 300, "motivo", "Use até 300 letras.");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var valor = Numeros.Ler(q.Valor)!.Value;
        await parametros.GravarAsync(parametro.Chave, contexto.Id, valor, q.Motivo, usuario.Id, cancelamento);
        var titulo = $"{parametro.Nome}: agora {CatalogoParametros.Formatar(valor)} {parametro.Unidade} nesta fazenda.";
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, "Vale para as contas desta fazenda daqui em diante. A mudança fica no histórico.",
            Link: new("Números do confinamento", Endereco)), titulo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(VoltarNumeroDoConfinamentoCommand q, CancellationToken cancelamento)
    {
        if (CatalogoParametros.Obter(q.Chave) is not { } parametro) return BaseResult<AvisoDto>.NaoEncontrado("Número não encontrado.");
        var (_, doSistema, daFazenda, _) = await NumerosDoConfinamentoQueryHandler.LerAsync(parametros, contexto.Id, cancelamento);
        if (!daFazenda.Contains(parametro.Chave))
            return BaseResult<AvisoDto>.CreateFailure("Esta fazenda já usa o número do sistema.", TipoErro.Conflito);
        await parametros.GravarAsync(parametro.Chave, contexto.Id, null, "Voltou ao número do sistema", usuario.Id, cancelamento);
        var titulo = $"{parametro.Nome}: voltou ao número do sistema ({CatalogoParametros.Formatar(doSistema[parametro.Chave])} {parametro.Unidade}).";
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, Link: new("Números do confinamento", Endereco)), titulo);
    }
}

/// <summary>
/// Os alimentos do confinamento (porta de <c>OnPostAdicionar</c> de <c>Confinamento/Alimentos</c> e dos POST de
/// <c>Confinamento/Alimento</c>): adicionar do catálogo, cadastrar, corrigir (com a <c>versao</c>), excluir (em uso: 409),
/// gravar o preço do quilo e excluir um preço errado. O alimento excluído só abre para consulta (409 ao gravar).
/// </summary>
public sealed class AlimentoCommandHandlers(ContextoDaFazenda contexto, RepositorioIngredientes ingredientes, RepositorioEstoque estoque,
    RepositorioAlteracoes alteracoes, Frases frases, IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<AdicionarAlimentoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<AlimentoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirAlimentoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<PrecoDoAlimentoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirPrecoDoAlimentoCommand, BaseResult<AvisoDto>>
{
    private const string NaoEncontrado = "Alimento não encontrado.";
    private const string Excluido = "Este alimento foi excluído: abre só para consulta.";
    private FrasesConfinamento T => frases.Confinamento;
    private string Lista => $"/fazenda/{contexto.Id}/confinamento/alimentos";
    private string DoAlimento(long id) => $"/fazenda/{contexto.Id}/confinamento/alimento/{id}";

    public async Task<BaseResult<AvisoDto>> Handle(AdicionarAlimentoCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var jaTem = (await ingredientes.ListarAsync(id, cancelamento)).Select(a => a.Codigo).OfType<string>().ToHashSet();
        if ((await ingredientes.CatalogoAsync(cancelamento)).FirstOrDefault(c => c.Codigo == q.Codigo && !jaTem.Contains(c.Codigo)) is not { } item)
            return Erros.Campo<AvisoDto>("codigo", "Escolha um alimento da lista.");
        var (resultado, novoId) = await ingredientes.AdicionarDoCatalogoAsync(id, item.Codigo, usuario.Id, q.Envio, cancelamento);
        var adicionado = Frases.Preencher(T.Adicionado, ("nome", item.Nome));
        return resultado switch
        {
            ResultadoIngrediente.Gravado => BaseResult<AvisoDto>.CreateSuccess(new(adicionado, T.SemPreco, Destaque: adicionado.TrimEnd('.'),
                Id: novoId?.ToString(System.Globalization.CultureInfo.InvariantCulture), Link: new(T.Alimentos, Lista)), adicionado),
            ResultadoIngrediente.Repetido => BaseResult<AvisoDto>.CreateSuccess(new(T.AlimentoRepetido, JaRegistrado: true, Link: new(T.Alimentos, Lista)),
                T.AlimentoRepetido),
            ResultadoIngrediente.NomeEmUso => BaseResult<AvisoDto>.CreateFailure(T.NomeEmUso, TipoErro.Conflito),
            _ => BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrado),
        };
    }

    public async Task<BaseResult<AvisoDto>> Handle(AlimentoCommand q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        Ingrediente? atual = null;
        if (q.AlimentoId is { } numero)
        {
            if ((atual = await ingredientes.ObterAsync(id, numero, cancelamento)) is null) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrado);
            if (atual.Rastro.Excluido) return BaseResult<AvisoDto>.CreateFailure(Excluido, TipoErro.Conflito);
        }
        var (ms, pb, ndt, fdn, ee) = (Numeros.Ler(q.Ms), Numeros.Ler(q.Pb), Numeros.Ler(q.Ndt), Numeros.Ler(q.Fdn), Numeros.Ler(q.Ee));
        var erros = new Erros().Juntar(ServicoDieta.ValidarIngrediente(q.Nome, q.Classe, ms, pb, ndt, fdn, ee, q.Laudo));
        ProdutoRacao? produto = null;
        if (!string.IsNullOrEmpty(q.Produto))
        {
            produto = (await AlimentoQueryHandler.ProdutosAsync(estoque, id, atual, cancelamento)).FirstOrDefault(p => AlimentoQueryHandler.ValorProduto(p) == q.Produto);
            erros.Se(produto is null, "produto", "Escolha um produto da lista.");
        }
        if (erros.Algum) return erros.Falha<AvisoDto>();

        var dados = new DadosIngrediente(q.Nome!.Trim(), q.Classe!.Value, q.NaoUsual, new ComposicaoIngrediente(ms!.Value, pb!.Value, ndt!.Value, fdn!.Value, ee!.Value),
            q.Laudo, produto);
        if (atual is { } a)
        {
            var ultima = await alteracoes.UltimaAsync(id, RegistroAlterado.Ingrediente, a.Id, cancelamento);
            var resultado = await ingredientes.CorrigirAsync(id, a.Id, dados, usuario.Id, q.Versao, cancelamento);
            if (Recusa(resultado) is { } recusa) return recusa;
            if (resultado == ResultadoIngrediente.AlteradoPorOutro) return BaseResult<AvisoDto>.CreateFailure(T.AlimentoAlteradoPorOutro, TipoErro.Conflito);
            return BaseResult<AvisoDto>.CreateSuccess(new(T.AlimentoCorrigido, ServicoAlteracoes.AvisoDaCorrecao(ultima,
                await alteracoes.UltimaAsync(id, RegistroAlterado.Ingrediente, a.Id, cancelamento), relogio.Hoje), Link: new(a.Nome, DoAlimento(a.Id))),
                T.AlimentoCorrigido);
        }

        var (cadastro, novoId) = await ingredientes.CadastrarAsync(id, dados, usuario.Id, q.Envio, cancelamento);
        if (Recusa(cadastro) is { } recusou) return recusou;
        var link = new LinkDoAvisoDto(dados.Nome, novoId is { } n ? DoAlimento(n) : Lista);
        return cadastro == ResultadoIngrediente.Gravado
            ? BaseResult<AvisoDto>.CreateSuccess(new(T.AlimentoCadastrado, produto is null ? T.SemPreco : null, Destaque: T.AlimentoCadastrado.TrimEnd('.'),
                Id: novoId?.ToString(System.Globalization.CultureInfo.InvariantCulture), Link: link), T.AlimentoCadastrado)
            : BaseResult<AvisoDto>.CreateSuccess(new(T.AlimentoRepetido, JaRegistrado: true, Link: link), T.AlimentoRepetido);
    }

    private BaseResult<AvisoDto>? Recusa(ResultadoIngrediente resultado) => resultado switch
    {
        ResultadoIngrediente.NaoEncontrado => BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrado),
        ResultadoIngrediente.NomeEmUso => Erros.Campo<AvisoDto>("nome", T.NomeEmUso),
        ResultadoIngrediente.ProdutoEmUso => Erros.Campo<AvisoDto>("produto", T.ProdutoEmUso),
        _ => null,
    };

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirAlimentoCommand q, CancellationToken cancelamento)
    {
        if (await ingredientes.ObterAsync(contexto.Id, q.AlimentoId, cancelamento) is not { } atual) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrado);
        if (atual.Rastro.Excluido) return BaseResult<AvisoDto>.CreateFailure(Excluido, TipoErro.Conflito);
        return await ingredientes.ExcluirAsync(contexto.Id, atual.Id, usuario.Id, cancelamento) switch
        {
            ResultadoIngrediente.NaoEncontrado => BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrado),
            ResultadoIngrediente.EmUso => BaseResult<AvisoDto>.CreateFailure($"{T.AlimentoEmUso} {atual.Nome}", TipoErro.Conflito),
            _ => BaseResult<AvisoDto>.CreateSuccess(new(T.AlimentoExcluido, atual.Nome, Link: new(T.Alimentos, Lista)), T.AlimentoExcluido),
        };
    }

    public async Task<BaseResult<AvisoDto>> Handle(PrecoDoAlimentoCommand q, CancellationToken cancelamento)
    {
        if (await ingredientes.ObterAsync(contexto.Id, q.AlimentoId, cancelamento) is not { } atual) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrado);
        if (atual.Rastro.Excluido) return BaseResult<AvisoDto>.CreateFailure(Excluido, TipoErro.Conflito);
        var hoje = relogio.Hoje;
        var preco = Numeros.Ler(q.PrecoKg);
        var erros = new Erros()
            .Se(preco is not { } p || p <= 0 || p > 1000, "precoKg", "Informe o preço do quilo, de R$ 0,01 a R$ 1.000.")
            .Se(q.Data is not { } d || d > hoje, "data", "Informe o dia do preço (hoje ou antes).");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var link = new LinkDoAvisoDto(atual.Nome, DoAlimento(atual.Id));
        return await ingredientes.GravarPrecoAsync(contexto.Id, atual.Id, preco!.Value, q.Data!.Value, usuario.Id, q.Envio, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new(T.PrecoGravado, $"{Numeros.Reais(preco.Value)} o quilo, {Formatos.Data(q.Data.Value, hoje)}.", Link: link),
                T.PrecoGravado)
            : BaseResult<AvisoDto>.CreateSuccess(new(T.PrecoRepetido, JaRegistrado: true, Link: link), T.PrecoRepetido);
    }

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirPrecoDoAlimentoCommand q, CancellationToken cancelamento)
    {
        if (await ingredientes.ObterAsync(contexto.Id, q.AlimentoId, cancelamento) is not { } atual) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrado);
        if (atual.Rastro.Excluido) return BaseResult<AvisoDto>.CreateFailure(Excluido, TipoErro.Conflito);
        if (!await ingredientes.ExcluirPrecoAsync(contexto.Id, atual.Id, q.PrecoId, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Preço não encontrado.");
        return BaseResult<AvisoDto>.CreateSuccess(new(T.PrecoExcluido, Link: new(atual.Nome, DoAlimento(atual.Id))), T.PrecoExcluido);
    }
}
