using MediatR;
using Npgsql;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Infrastructure.Email;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// Convidar fazendeiros: mandar, reenviar e cancelar. O convite vai preso ao e-mail, vale 30 dias e cria uma conta só;
/// o código aparece só na resposta (o banco guarda o hash) e vai no e-mail, com o botão do "Criar meu acesso". O e-mail
/// que não sai não desfaz o convite: quem convidou manda o link pelo WhatsApp. Quando quem convida é do suporte, a
/// ação vai para a trilha.
/// </summary>
public sealed class ConvitesCommandHandlers(RepositorioConvites convites, ConvitesDaPessoa regras, RepositorioSuporte suporte, IEnvioDeEmail email,
    ModelosDeEmail modelos, IUsuarioAtual atual, Relogio relogio, Frases frases) :
    IRequestHandler<ConvidarCommand, BaseResult<ConviteEnviadoDto>>,
    IRequestHandler<ReenviarConviteCommand, BaseResult<ConviteEnviadoDto>>,
    IRequestHandler<CancelarConviteCommand, BaseResult<AvisoDto>>
{
    private const int NomeMinimo = 2;
    private const int NomeMaximo = 120;

    private FrasesConvites Textos => frases.Convites;

    public async Task<BaseResult<ConviteEnviadoDto>> Handle(ConvidarCommand request, CancellationToken cancellationToken)
    {
        if (await regras.AvaliarAsync(atual.Id, cancellationToken) is not { } a) return BaseResult<ConviteEnviadoDto>.NaoEncontrado("Acesso não encontrado.");
        if (!a.Convida) return Recusado(a.Bloqueio!.Value, a.Limite);

        var endereco = RegrasUsuario.NormalizarEmail(request.Email);
        var nome = string.IsNullOrWhiteSpace(request.Nome) ? null : request.Nome.Trim();
        var fazendaId = request.FazendaId ?? (a.FazendaObrigatoria && a.Fazendas.Count == 1 ? a.Fazendas[0].Id : null);
        var fazenda = fazendaId is { } id ? a.Fazendas.FirstOrDefault(f => f.Id == id) : null;
        var erros = new Erros()
            .Se(endereco is null, "email", Textos.EmailErro)
            .Se(nome is { Length: < NomeMinimo or > NomeMaximo }, "nome", Textos.NomeErro)
            .Se(fazendaId is not null ? fazenda is null : a.FazendaObrigatoria, "fazendaId", Textos.FazendaErro);
        if (erros.Algum) return erros.Falha<ConviteEnviadoDto>();
        // O limite e o freio do dia seguram antes de gerar (e o banco confere de novo, travado)
        if (a.Bloqueio is { } bloqueio) return Recusado(bloqueio, a.Limite);

        return await MandarAsync(endereco!, nome, fazenda, a.Limite, null, cancellationToken);
    }

    public async Task<BaseResult<ConviteEnviadoDto>> Handle(ReenviarConviteCommand request, CancellationToken cancellationToken)
    {
        if (await convites.ObterDaPessoaAsync(request.Id, atual.Id, cancellationToken) is not { } antigo)
            return BaseResult<ConviteEnviadoDto>.NaoEncontrado(Textos.NaoEncontrado);
        if (!LimiteDeConvites.PodeReenviar(antigo.Situacao(relogio.Agora)))
            return BaseResult<ConviteEnviadoDto>.CreateFailure(Textos.NaoReenvia, TipoErro.Conflito);
        if (await regras.AvaliarAsync(atual.Id, cancellationToken) is not { } a) return BaseResult<ConviteEnviadoDto>.NaoEncontrado("Acesso não encontrado.");
        if (!a.Convida) return Recusado(a.Bloqueio!.Value, a.Limite);

        var fazenda = antigo.FazendaId is { } id && antigo.FazendaNome is { } nomeDaFazenda ? new FazendaDoConvite(id, nomeDaFazenda) : null;
        return await MandarAsync(antigo.Email, antigo.Para, fazenda, a.Limite, antigo.Id, cancellationToken);
    }

    public async Task<BaseResult<AvisoDto>> Handle(CancelarConviteCommand request, CancellationToken cancellationToken)
    {
        if (await convites.ObterDaPessoaAsync(request.Id, atual.Id, cancellationToken) is not { } convite)
            return BaseResult<AvisoDto>.NaoEncontrado(Textos.NaoEncontrado);
        switch (convite.Situacao(relogio.Agora))
        {
            case SituacaoConvite.Revogado:
                var ja = new AvisoDto(Textos.JaCancelado, JaRegistrado: true);
                return BaseResult<AvisoDto>.CreateSuccess(ja, ja.Titulo);
            case SituacaoConvite.Usado:
                return BaseResult<AvisoDto>.CreateFailure(Textos.NaoCancela, TipoErro.Conflito);
        }
        if (!await convites.CancelarDaPessoaAsync(convite.Id, atual.Id, relogio.Agora, cancellationToken))
            return BaseResult<AvisoDto>.CreateFailure(Textos.NaoCancela, TipoErro.Conflito);
        if (atual.Suporte)
            await suporte.RegistrarAsync(atual.Nome, null, $"Cancelou o convite que mandou para {convite.Email}.", cancellationToken);
        var limite = (await convites.RegraAsync(atual.Id, cancellationToken))?.Efetivo;
        var aviso = new AvisoDto(Textos.CanceladoTitulo, limite is null ? Textos.CanceladoDetalhe : Textos.CanceladoVaga,
            Id: convite.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return BaseResult<AvisoDto>.CreateSuccess(aviso, aviso.Titulo);
    }

    /// <summary>Gera o código, grava (o banco confere e-mail, limite e freio, travado), manda o e-mail e monta a resposta.</summary>
    private async Task<BaseResult<ConviteEnviadoDto>> MandarAsync(string endereco, string? nome, FazendaDoConvite? fazenda, int? limite, long? substitui,
        CancellationToken cancelamento)
    {
        var agora = relogio.Agora;
        var expiraEm = agora.AddDays(RegrasConvite.DiasPadrao);
        string codigo;
        ConviteCriado criado;
        // 60 bits ao acaso: repetir um código é quase impossível, mas o índice único garante
        for (var tentativa = 1; ; tentativa++)
        {
            codigo = RegrasConvite.Gerar();
            var normalizado = RegrasConvite.Normalizar(codigo)!;
            try
            {
                criado = await convites.CriarDaPessoaAsync(atual.Id,
                    new NovoConvite(RegrasConvite.Hash(normalizado), RegrasConvite.Final(normalizado), endereco, nome, fazenda?.Id, expiraEm),
                    limite, substitui, agora, cancelamento);
                break;
            }
            catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.UniqueViolation && tentativa < 3)
            {
            }
        }
        if (criado.Recusa is { } recusa) return Recusado(recusa, limite, substitui is null);

        var id = criado.Id!.Value;
        var validade = regras.Dia(expiraEm);
        var saiu = await email.EnviarAsync(modelos.Convite(endereco, nome, atual.Nome, fazenda?.Nome, codigo, validade), cancelamento);
        if (saiu) await convites.MarcarEmailEnviadoAsync(id, relogio.Agora, cancelamento);
        if (atual.Suporte)
            await suporte.RegistrarAsync(atual.Nome, null,
                $"{(substitui is null ? "Mandou" : "Reenviou")} um convite para {endereco}{(fazenda is null ? "" : $" ({fazenda.Nome})")}.", cancelamento);

        var (titulo, detalhe) = (substitui is null, saiu) switch
        {
            (true, true) => (Textos.EnviadoTitulo, Textos.EnviadoDetalhe),
            (true, false) => (Textos.NaoSaiuTitulo, Textos.NaoSaiuDetalhe),
            (false, true) => (Textos.ReenviadoTitulo, Textos.ReenviadoDetalhe),
            (false, false) => (Textos.ReenviadoNaoSaiuTitulo, Textos.ReenviadoNaoSaiuDetalhe),
        };
        var aviso = new AvisoDto(Frases.Preencher(titulo, ("email", endereco)), Frases.Preencher(detalhe, ("validade", validade)),
            Id: id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var convite = (await convites.ObterDaPessoaAsync(id, atual.Id, cancelamento))!;
        return BaseResult<ConviteEnviadoDto>.CreateSuccess(new ConviteEnviadoDto(aviso, codigo, $"/cadastro?convite={codigo}", validade, saiu,
            regras.Dto(convite)), aviso.Titulo);
    }

    /// <summary>O e-mail com conta ou já convidado é erro no campo (no convite novo); o resto (direito, limite, freio), 409.</summary>
    private BaseResult<ConviteEnviadoDto> Recusado(RecusaNovoConvite recusa, int? limite, bool noCampo = true) =>
        noCampo && recusa is RecusaNovoConvite.EmailComConta or RecusaNovoConvite.EmailJaConvidado or RecusaNovoConvite.EmailJaConvidadoPorVoce
            ? Erros.Campo<ConviteEnviadoDto>("email", regras.Recusa(recusa, limite))
            : BaseResult<ConviteEnviadoDto>.CreateFailure(regras.Recusa(recusa, limite), TipoErro.Conflito);
}
