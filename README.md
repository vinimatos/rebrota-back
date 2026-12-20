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
| `Email__BrevoChave` | Chave da API da Brevo (e-mails e código de acesso); sem ela, nada sai e a verificação em duas etapas fica desligada |
| `Email__Remetente` / `__NomeRemetente` | Padrão `nao-responda@rebrota.app` e `Rebrota` (domínio autenticado na Brevo) |
| `Email__EnderecoDoApp` | Endereço do front (https): o botão dos e-mails e a marca no topo (`/img/marca/icone-192.png`, servida pelo front). Vazio: o e-mail vai sem botão e sem o ícone |
| `WebPush__ChavePublica` / `WebPush__ChavePrivada` | Par VAPID do aviso com o app fechado (Web Push, sem Firebase), gerado com `dotnet run --project src/Rebrota.Api -- gerar-chaves-push`. A privada só nos segredos do servidor, nunca no appsettings. Sem as duas, nada sai e o app segue só com o sino. Trocar o par desfaz as inscrições: cada aparelho se inscreve de novo ao abrir o app |
| `WebPush__Contato` | `mailto:` ou `https:` de quem manda, exigido pelos serviços de push; vazio: `Email__EnderecoDoApp` |
| `Seguranca__DoisFatores` | `false` desliga a verificação em duas etapas (liga sozinha com o e-mail) |
| `Seguranca__AparelhoConfiavelDias` | Dias sem pedir o código no aparelho lembrado (padrão 10) |
| `MediatR__LicenseKey` | Licença do MediatR (`docs/adr/0004-licenca-do-mediatr.md`) |
| `Sistema__FusoHorario` | Padrão `America/Bahia` |
| `Sistema__AdministradorInicial__Login` / `__Senha` / `__Nome` | Primeiro administrador, só em banco vazio |
| `Banco__AplicarMigracoes` | `false` para não aplicar as migrations ao subir |
| `Rotinas__Ligadas` | `true` liga as rotinas em segundo plano (`Jobs/`); padrão `false` (local e testes) |
| `Processamento__JobLeFila` | `true` quando o job do satélite atende a fila ("Processar agora") |
| `Previsao__Contato` | Contato pedido pelo MET Norway; sem ele, só a Open-Meteo |
| `ConsultaCar__AlertaEmail` / `__AlertaSenha` | Conta do MapBiomas Alerta |
| `ConsultaCar__UrlRecortes` / `__ChaveRecortes` / `__SegundosRecortes` | Serviço de recortes (`rebrota-recortes`) |

Nada disso vai para o `appsettings*.json` do repositório.

## Publicar

`render.yaml` cria a `rebrota-api` (Docker, `healthCheckPath: /saude`) e o pipeline do satélite (`rebrota-recortes`,
`rebrota-carga-sigmine` e `rebrota-job-satelite`). `/saude/banco` confere a conexão e `/versao` mostra o commit em
execução. Em produção a API roda as rotinas em segundo plano (`Rotinas__Ligadas=true` no blueprint); antes de
sincronizar o blueprint pela primeira vez, suspenda os serviços do protótipo (ordem em `docs/migracao.md`, "Virada").

No servidor próprio (Docker atrás do proxy, `--env-file ~/rebrota.env`), publique a partir da sua máquina:

```bash
REBROTA_SERVIDOR=ubuntu@<ip-do-servidor> ./deploy.sh
```

O script compila a imagem localmente (o servidor, com 412 MB de RAM, não aguenta o `dotnet publish`), envia por SSH,
troca o container e espera o `/saude/banco`. A versão que estava no ar fica como `rebrota-api:anterior`; se a nova não
responder, o script mostra o log e o comando para voltar. Precisa de acesso SSH por chave ao servidor.

## Pipeline do satélite

Ver `pipeline/LEIA-ME.md` e o contrato com o job em `docs/prototipo/README-do-prototipo.md` ("Contrato com o job
Python"). A variável de conexão do job agora é `ConnectionStrings__Rebrota`.
