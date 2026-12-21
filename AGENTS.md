# AGENTS.md — Rebrota (back-end)

> ASP.NET Core Web API (.NET 10) · MediatR · PostgreSQL + PostGIS (Neon) + Dapper + DbUp · JWT com renovação · xUnit.
> Idioma único pt-BR. Estrutura no padrão do ClinicCloud-api. O front (web, tablet e o app Android/iOS) fica no
> `rebrota-front` e só fala com esta API. Visão geral no `README.md`; plano da migração do protótipo em
> `docs/migracao.md`; decisões em `docs/adr/`; regras de produto já validadas em `docs/prototipo/`.

## Mapa

- `src/Rebrota.Core`: domínio (`Dominio/`), regras (`Servicos/`), repositórios Dapper (`Dados/`) e frases
  (`Textos/frases.pt-BR.json`). Sem nada de ASP.NET: um worker futuro pode referenciar este projeto.
- `src/Rebrota.Api`: só orquestra, no padrão do ClinicCloud:
  - `Controllers/v1/`: um controller por área, herdando de `RebrotaControllerBase` (login obrigatório). Corpo dos
    pedidos em `Controllers/v1/Requests/`.
  - `Application/Commands` e `Application/Queries`: um `record` por pedido (`IRequest<BaseResult<T>>`).
    `Application/Dto`: o que sai em JSON. `Application/Authorization`: `[AcessoFazenda]`, `ContextoDaFazenda` e a
    senha temporária.
  - `Handlers/CommandHandlers` e `Handlers/QueryHandlers`: o que o PageModel do protótipo fazia, sem HTML.
  - `Configurations/`: injeção de dependência, autenticação, limite de pedidos e Swagger.
  - `Infrastructure/`: `Relogio`, logs, migrations (DbUp), tokens e o usuário atual, filtro de erro.
  - `Shared/`: o envelope `BaseResult` e a versão.
- `db/migrations/NNNN_descricao.sql`: estrutura do banco (DbUp, embutido na API). Nunca editar um já aplicado.
- `pipeline/`: scripts Python que processam as imagens. A API nunca acessa o satélite; o job nunca acessa a API.
- `tests/Rebrota.Core.Tests`: regras e repositórios (os de banco com `[FatoComBanco]`).
- `tests/Rebrota.Api.Tests`: arquitetura (reflexão), tokens e integração com a API inteira (`[FatoComApi]`).

## Rota nova (passo a passo)

1. A regra vai no Core (`Servicos/` ou `Dominio/`), pura e com teste. O SQL vai num repositório do Core.
2. Comando ou consulta em `Application/`, handler em `Handlers/`, DTO em `Application/Dto`.
3. Rota no controller: `Responder(new XCommand(...), cancelamento)`. Nada de regra no controller.
4. Rota com `{fazendaId}` leva `[AcessoFazenda(Uso, DadosDoProdutor = ..., Dinheiro = ..., Trilha = "...")]`
   (o teste de arquitetura recusa sem). O handler pega a fazenda de `ContextoDaFazenda`, nunca a lê de novo nem
   compara `fazenda.UsuarioId` com o usuário. Item da fazenda (área, lote, animal) vindo do corpo ou da rota: confira
   que é desta fazenda, senão 404.
5. Gravação: `Uso = Gravar` (ou `SoDono`) e `Trilha` com o que foi feito ("cadastrou um lote"): é o que aparece na
   trilha do suporte. Dado do produtor (gado, estoque, custos): `DadosDoProdutor = true`. Preço, custo, venda, conta:
   `Dinheiro = true` (o vaqueiro não vê).
6. Teste de integração cobrindo o acesso (dono, de outro → 404, administrador comum → 403 ao gravar, suporte → trilha)
   e a regra principal. Atualize `docs/migracao.md`.

## Convenções

- **Resposta:** sempre o envelope `{ success, message, errors, data }` (`BaseResult<T>`), com `campos` (nome → mensagem)
  no erro de validação. O handler classifica a falha (`TipoErro`) e o filtro troca o status: 400 validação, 401 sem
  sessão, 403 só leitura/proibido, 404 não encontrado ou de outro, 409 conflito. Exceção vira 500 sem detalhe.
- **Texto do produtor só em `Textos/frases.pt-BR.json`.** A API entrega as frases prontas; o front não inventa texto de
  regra. O arquivo é a fonte única também das frases que só o front usa: o `rebrota-front` copia ele com
  `npm run frases` (o teste do front falha se a cópia ficar diferente), então frase de tela nova entra aqui. Nada de sigla, índice ou número técnico nas rotas do produtor (eles ficam nas rotas da área técnica).
  Exceção, por decisão do responsável: "O que mudou" mostra o verde medido nas duas fotos (0 a 1, duas casas) e a
  diferença, sempre com o "O que é este número?" (`mudou.verdeExplica`). Área sempre em tarefas. Datas em ISO no
  JSON (`2026-12-08`); o front escreve por extenso ("8 de dezembro").
- **Gravação responde `AvisoDto`** (título e resto do aviso do protótipo, `jaRegistrado` no reenvio, `id` do que
  criou, `link` quando o aviso tinha botão). Erros de campo com `Erros` (`new Erros().Se(...).Add(...)`, `Erros.Campo<T>(campo, mensagem)`); a chave sai
  em camelCase, e item de lista como `nomes.{id}` ou `parteDoLote.{id}`.
- **Número digitado vai como texto** ("2,5", como a pessoa escreveu) e é lido no handler (`Numeros.Ler` ou o leitor
  do Core): a mensagem de erro é a mesma do protótipo.
- **Item da fazenda na rota ou no corpo** (área, represa, lote): `ItensDaFazenda` (nulo → 404). Rótulos dos enums para
  o front em `GET api/v1/textos/rotulos`; as frases em `GET api/v1/textos`.
- **Sem tupla nem delegate na resposta** (o teste de arquitetura percorre os DTOs): use um record.
- **Enum no pedido só pelo nome** (`EnumSoPeloNome` no corpo, `EnumSoPeloNomeNaRota` na rota e na query): número e
  vírgula dão 400. Mesmo assim, o handler confere `Enum.IsDefined` e nunca dá o perfil de mais poder por falta de valor.
- **Enums no JSON** como o banco grava: minúsculas com sublinhado (`.Banco()`: `nao_bate`, `sem_dados`). Selo vai
  com código e texto (`SeloDto`): cor nunca é o único sinal.
- **Banco:** SQL explícito com parâmetros. Geometria em EPSG:4674; GeoJSON sai do PostGIS (`ST_AsGeoJSON`); área
  calculada no banco. **Regras críticas também no banco** (CHECK, índices únicos, gatilhos): índices entre −1 e 1,
  leitura válida só com 80% limpa, um processamento pendente por vez, desenho trocado apaga leituras.
- **"Hoje"** sempre por `Relogio.Hoje` (fuso da Bahia). Agora: `Relogio.Agora`.
- **Sessão:** token de acesso JWT (30 min) no `Authorization: Bearer`; token de renovação (60 dias) só como hash em
  `sessao_api`, com rotação (reuso encerra a entrada inteira); no corpo para o app e também no cookie HttpOnly
  `Path=/api/v1/auth` para o front web (`CookieRenovacao`, ADR 0002). Cada pedido confere no banco o carimbo do usuário:
  trocar a senha, desativar ou "encerrar as sessões" derruba os tokens. Senha temporária: só as rotas com
  `[LiberadoComSenhaTemporaria]` respondem. Rota sem login só as da entrada (teste de arquitetura).
- **Duas etapas** (ADR 0005): quem tem e-mail recebe um código depois da senha (`auth/entrar` devolve `verificacao`;
  termina em `auth/verificar`; `auth/reenviar` manda outro). Código só como HMAC em `codigo_verificacao`; aparelho
  lembrado por 10 dias (cookie `rebrota_aparelho` ou `tokenAparelho`) só como SHA-256 em `aparelho_confiavel`, preso
  ao carimbo e ao navegador; o suporte sempre recebe o código. Código errado soma nas falhas da senha. E-mail só pela
  `IEnvioDeEmail` (Brevo por HTTP; nos testes, `EmailDeTeste`), com as frases em `emails`.
- **Acesso** (`RegrasDeAcesso` no Core, aplicadas pelo `[AcessoFazenda]`): o produtor só vê as próprias fazendas e as
  em que é da equipe (fazenda de outro responde 404). O administrador vê todas, mas não os dados do produtor e não
  grava (403, só leitura). O suporte (`usuario.suporte`, também admin) vê e grava tudo; gravação dele numa fazenda que
  não é dele vai para a trilha (`RepositorioSuporte.RegistrarAsync`). Equipe (`fazenda_acesso`): gerente faz tudo menos
  a equipe; vaqueiro não vê dinheiro (404). Equipe e "baixar os dados": só o dono e o suporte (`UsoDaFazenda.SoDono`).
  As telas do pasto (`AreasController`): só quem é da fazenda, o dono e a equipe (`SoQuemEDaFazenda`); o administrador
  e o suporte que não são da fazenda recebem 404 (decisão do responsável).
  `/admin` com a política `admin`; painel de suporte com a política `suporte`.
  Papéis do token em `PapelNoSistema` (0 = `Nenhum`, nunca emitido); confira com `nameof(PapelNoSistema.X)`, nunca com
  texto solto. `usuario.suporte` só muda pelo console do banco (migração 0118): nenhum pedido ou comando leva o campo.
- **Perfis profissionais** `tecnico`, `credito` e `tecnico_credito` (este recebe os papéis `Tecnico` e `Credito`;
  confira o papel, nunca o perfil): só as rotas da consulta por CAR (404 para os outros; o admin também entra). Cada um
  vê só as próprias consultas, que o banco não deixa alterar nem apagar. As regras da consulta por CAR, das fontes
  públicas, da consulta pela localização, do envio ao produtor e da autorização de dados para o agente de crédito são
  as do protótipo (`docs/prototipo/AGENTS-do-prototipo.md`, item **Acesso**) e valem igual aqui.
- **Lançamentos (estoque de ração, custos fixos, despesas):** corrigem-se no lugar e excluem-se de forma lógica
  (`cancelado_em`); nunca `DELETE`. O gatilho grava o antes e o depois em `alteracao`, com quem fez
  (`RepositorioAlteracoes.DefinirResponsavelAsync` na transação). Cadastro leva o campo `envio`; correção leva a
  `Versao` e é recusada com 409 se outra pessoa corrigiu antes (`ResultadoCorrecao.AlteradoPorOutro`).
- **Sem sinal (o app):** todo cadastro feito na roça recebe o `envio` (um Guid gerado no aparelho) e grava uma vez só
  (índice único ou conferência com o registro travado): o reenvio da fila do celular devolve o mesmo registro, com
  200, sem duplicar. Resposta que vale "uma por dia" usa `PUT` (o "Isso bate?").
- **Corte e leite:** a finalidade é do lote (`lote.finalidade`), não da fazenda. Rota de dinheiro do leite com
  `Dinheiro = true`.
- **Configuração:** nada de conexão, chave ou senha em `appsettings*.json`. Conexão em `ConnectionStrings__Rebrota`,
  chave do token em `Tokens__Chave` (32+ caracteres), licença do MediatR em `MediatR__LicenseKey`, chave da Brevo em
  `Email__BrevoChave`, chave do bucket da cópia do CAR em `ConsultaCar__ChaveCopiaCar` e `ConsultaCar__SegredoCopiaCar`.

## Antes de entregar

`dotnet build Rebrota.slnx` (avisos são erros) e `dotnet test Rebrota.slnx` com `REBROTA_TESTE_BANCO` apontando para um
PostgreSQL com PostGIS (o do `docker compose`), para os testes de banco não ficarem pulados. Rota nova: confira no
Swagger (`/swagger` em Development) e com um pedido de verdade.

## Não fazer

- Não adicionar pacotes NuGet sem combinar com o responsável pelo projeto.
- Não processar imagem de satélite na API.
- Não colocar a conexão do Neon, a chave do token nem senhas em `appsettings*.json`.
- Não devolver HTML nem montar texto de regra no front: a frase vem do Core.
