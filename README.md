# rebrota-back

API do **Rebrota**: o acompanhamento dos pastos pelo satélite, do rebanho e da gestão da fazenda, para o produtor do
semiárido. Serve o front (`rebrota-front`: computador, tablet e celular) e, depois, o app Android/iOS.

Nasceu do protótipo `pasto-satelite` (Razor Pages): o `Rebrota.Core` (regras, repositórios e frases, com mais de
1.500 testes) veio inteiro, e a camada de tela está virando rotas, área por área (`docs/migracao.md`). A estrutura
segue o ClinicCloud-api (`docs/adr/0001-estrutura-da-api.md`).

## Estrutura

```
src/Rebrota.Core     domínio, regras, repositórios Dapper e frases (sem ASP.NET)
src/Rebrota.Api      Controllers/v1 → Application (Commands/Queries) → Handlers → Core
db/migrations        estrutura do banco (DbUp, aplicada pela API ao subir)
pipeline/            job Python do satélite e cargas (conversa com a API só pelo banco)
tests/               Rebrota.Core.Tests e Rebrota.Api.Tests (xUnit)
docs/                migração, ADRs e as decisões do protótipo (docs/prototipo)
```

Convenções e o passo a passo de uma rota nova: `AGENTS.md`.

## Como rodar

Precisa do SDK .NET 10 e do Docker (para o banco).

```bash
docker compose up -d                       # PostgreSQL 16 + PostGIS (usuário rebrota / rebrota_dev)
cp src/Rebrota.Api/appsettings.Development.exemplo.json src/Rebrota.Api/appsettings.Development.json
dotnet run --project src/Rebrota.Api       # aplica as migrations e cria o administrador inicial
```

O Swagger abre em `http://localhost:5080/swagger`. O administrador inicial entra com o login e a senha do
`appsettings.Development.json` e precisa trocar a senha no primeiro acesso (`PUT /api/v1/auth/senha`).

### Testes

```bash
export REBROTA_TESTE_BANCO="Host=localhost;Username=rebrota;Password=rebrota_dev;Database=postgres"
dotnet build Rebrota.slnx      # avisos são erros
dotnet test Rebrota.slnx
```

Sem `REBROTA_TESTE_BANCO`, os testes que usam o banco aparecem como pulados. Cada classe cria e apaga o próprio banco.

## Contrato com o front

- Base: `/api/v1`. Respostas sempre em `{ success, message, errors, data }`; erro de campo em `campos`
  (`{ "senha": "Informe a senha." }`). Status: 400 validação, 401 sem sessão (renove ou entre de novo), 403 só leitura
  ou senha temporária, 404 não encontrado ou de outra pessoa, 409 corrigido por outra pessoa, 429 muitas tentativas.
- OpenAPI em `/swagger/v1/swagger.json` (também em produção, sem a tela): gere os tipos do front a partir dele.
- Sessão: `POST /auth/entrar` devolve `tokenAcesso` (30 min, no `Authorization: Bearer`) e `tokenRenovacao`
  (60 dias, guardado no aparelho). Quando der 401, chame `POST /auth/renovar` uma vez; o token de renovação muda a cada
  uso. `POST /auth/sair` encerra o aparelho. Detalhes em `docs/adr/0002-sessao-por-token.md`.
- Cada fazenda traz `acesso` (dono, papel, `soLeitura`, `semDinheiro`, `veDadosDoProdutor`, `emNomeDe`) para o front
  esconder botões; o servidor confere de novo em cada pedido.
- Sem sinal: cadastro de campo leva o `envio` (Guid gerado no aparelho), e o reenvio não duplica.

## Configuração

| Variável | Para quê |
|---|---|
| `ConnectionStrings__Rebrota` | Banco (URL do Neon `postgresql://…?sslmode=require` ou `Host=…`) |
| `Tokens__Chave` | Chave do token de acesso (32+ caracteres) |
| `Cors__Origens` | Endereços do front e do app, separados por vírgula |
| `MediatR__LicenseKey` | Licença do MediatR (`docs/adr/0004-licenca-do-mediatr.md`) |
| `Sistema__FusoHorario` | Padrão `America/Bahia` |
| `Sistema__AdministradorInicial__Login` / `__Senha` / `__Nome` | Primeiro administrador, só em banco vazio |
| `Banco__AplicarMigracoes` | `false` para não aplicar as migrations ao subir |

Nada disso vai para o `appsettings*.json` do repositório.

## Publicar

`render.yaml` cria a `rebrota-api` (Docker, `healthCheckPath: /saude`). `/saude/banco` confere a conexão e `/versao`
mostra o commit em execução. O pipeline do satélite continua no blueprint do protótipo até a virada
(`docs/migracao.md`).

## Pipeline do satélite

Ver `pipeline/LEIA-ME.md` e o contrato com o job em `docs/prototipo/README-do-prototipo.md` ("Contrato com o job
Python"). A variável de conexão do job agora é `ConnectionStrings__Rebrota`.
