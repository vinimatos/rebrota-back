using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>Os convites do "Criar meu acesso" no painel de suporte: os mais novos primeiro, com a situação de cada um.</summary>
public sealed class ConvitesDoSuporteQueryHandler(RepositorioConvites convites, Relogio relogio)
    : IRequestHandler<ConvitesDoSuporteQuery, BaseResult<ConvitesDoSuporteDto>>
{
    public const int Limite = 200;

    public async Task<BaseResult<ConvitesDoSuporteDto>> Handle(ConvitesDoSuporteQuery request, CancellationToken cancellationToken)
    {
        var lista = await convites.ListarAsync(Limite, cancellationToken);
        var padroes = await convites.PadroesAsync(cancellationToken);
        return BaseResult<ConvitesDoSuporteDto>.CreateSuccess(new ConvitesDoSuporteDto([.. lista.Select(c => Dto(c, relogio))],
            RegrasConvite.DiasPadrao, RegrasConvite.DiasMaximo, RegrasConvite.UsosMaximo, padroes.Produtor, padroes.Admin, LimiteDeConvites.Maximo));
    }

    /// <summary>O convite como a lista do suporte mostra (datas no fuso da fazenda).</summary>
    public static ConviteNoSuporteDto Dto(Convite c, Relogio relogio)
    {
        var situacao = c.Situacao(relogio.Agora);
        return new ConviteNoSuporteDto(c.Id, c.Final, c.Para, c.Email, c.Usos, c.UsosMaximos, situacao, situacao.Nome(),
            Formatos.Instante(c.ExpiraEm, relogio.Fuso), Formatos.Instante(c.CriadoEm, relogio.Fuso), c.CriadoPorNome,
            c.UsadoPor is { Length: > 0 } nomes ? nomes.Split(';') : [], situacao == SituacaoConvite.Valendo);
    }
}
