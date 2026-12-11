# Migração do protótipo para a API

O protótipo (`pasto-satelite`, Razor Pages) tem 217 telas, e cada tela vira rotas aqui. O Core veio inteiro e não
muda de comportamento; o que muda é a camada de cima: o **PageModel vira um handler** (MediatR) e o **HTML sai da
API** (o `rebrota-front` desenha a tela com o JSON).

O protótipo fica como referência de tela e de regra até a última área sair dele. As duas aplicações podem usar o
mesmo banco durante a migração (as migrations são as mesmas, e o diário do DbUp herda os nomes do protótipo:
`Migracoes.HerdarDiarioDoPrototipo`). Só a 0096 (`sessao_api`) é nova, e o protótipo ignora a tabela.

## Como migrar uma tela

1. Leia o PageModel (`Pages/<Area>/<Tela>.cshtml.cs`) e a página. Cada `OnGet` vira uma consulta; cada `OnPost<X>`
   vira um comando.
2. Siga "Rota nova (passo a passo)" do `AGENTS.md`. Quanto ao acesso, os filtros do protótipo viram o atributo:
   - `FiltroEquipe` (lista `TelasDeDinheiro`) → `Dinheiro = true`;
   - `AcessoGado` → `DadosDoProdutor = true`;
   - `FiltroSoLeitura` (lista `OQueFez`) → `Uso = Gravar` com a `Trilha`, no mesmo texto do protótipo.
3. Classe de `Infraestrutura/` do protótipo que só junta repositórios e regras (sem `HttpContext`) vai para o Core
   (`Servicos/`) com teste. Se ela lê o usuário, o handler passa o que precisa.
4. Formulário de campo (`data-sem-sinal`, campo `envio`): a rota recebe o `envio` e grava uma vez só.
5. Upload (foto do retorno, KML, foto da melhoria): `multipart/form-data`, com os mesmos limites do protótipo.
6. Marque a linha abaixo e anote a rota.

### Do protótipo para a API (o que já ficou combinado)

- **Fluxo em etapas** (separar pastos, tirar cerca, mudar cerca): cada etapa que só confere vira um `POST .../previa`
  que devolve o que a tela mostra (partes, nomes sugeridos, lotes, mapa) sem gravar a fazenda; a gravação refaz a
  conferência inteira. O que o protótipo guardava em campo escondido (a linha, os dois pastos) volta no corpo.
- **`TempData.Avisar`** vira o `AvisoDto` da resposta (título, resto, `jaRegistrado`, destaque, `id` e o `link` que o aviso trazia, ex.: "Ver a conta da água").
- **Links**: onde a tela tinha link, a resposta traz o caminho da tela do front, igual ao do protótipo
  (`/fazenda/{id}/agua`, `/lote/{id}`); o front decide como abrir.
- **Mapa**: `JsonObject` pronto para o Leaflet (`DadosMapa`), com o GeoJSON do PostGIS.
- **Serviços de tela** do protótipo (`Infraestrutura/*DaFazenda*`) que montam a resposta com vários repositórios
  ficam em `Application/Servicos` (registrados sozinhos como scoped).

## Situação por área

Ordem sugerida: primeiro o que o produtor usa no campo (o app), depois a gestão, a consulta profissional e por fim a
área técnica.

| # | Área do protótipo | Telas | Situação | Rotas |
|---|---|---|---|---|
| 0 | Conta (entrar, sair, senha) | 6 | **Feito** (entrar, renovar, sair, eu, senha). Falta: criar acesso (`Criacao`, com `LimiteCadastro`), preferências (`Index`) e o termo de uso (`Termo` + o bloqueio até aceitar) | `api/v1/auth/*` |
| 1 | Fazenda | 16 | **Feito**. O menu fica no front (sai do `AcessoDto`) | `api/v1/fazendas`, `.../{fazendaId}`, `.../inicio`, `.../mapa`, `.../pastos` (+ `mapa`, `{areaId}/retorno`, comentário, `mudou`, `nomes`, `medir`), `.../agua` (represas, ponto, qualidade, mapa para enviar), `.../dividir`, `.../divisoes/{id}/desfazer`, `.../juntar`, `.../mudar-cerca`, `.../equipe`, `.../dados`, `.../primeiros-passos` |
| 2 | Área (detalhe, capim, vedação, saídas) | 4 | **Feito** | `.../{fazendaId}/areas/{areaId}` (+ `retornos/{id}/foto`, `capim/medidas`, `capim/cortes`, `capim/usar-corte`, `capim/fotos/{de}/{id}`, `vedacao`, `vedacao/{id}/liberar|cancelar`, `saidas`) |
| 3 | Gado (lotes, pesagem, mudar, ração, escore, leite, reprodução…) | 25 | **Em andamento**: rebanho, cadastrar, ficha do lote (com "Quanto o lote vai dar" já em frases), editar, encerrar, apagar de vez (suporte), mudar, pesagem e o que se apaga na ficha; o que ele come (começar, trocar, corrigir), nota do corpo, água do lote, cor do olho (Famacha; o lote que não é de cabras ou ovelhas abre com `temFamacha` falso em vez de 404), raça e fase das fêmeas, animais pelo brinco (cadastrar, média do dia como pesagem), a folha da guia de trânsito e a reprodução (estação de monta, diagnóstico, anular exame; o reenvio de "marcar estação" agora é conferido antes da validação, que no protótipo o recusava por cruzar com ela mesma). a compra e as metas do lote (grava com `envio`, corrige com a `versao`, 409 se outro corrigiu antes) e "É uma boa compra?" (GET que não grava; os erros vêm dentro do `data`, só para o que foi escrito errado). "Vender, segurar ou confinar?" (a comparação e a conta inteira do técnico saem prontas em `ComparacaoDto`, para o confinamento e o Mercado usarem também), "O suplemento se paga?", vender (parte, todos, carência, engorda que encerra com o link) e vendas com a margem. Falta: leite (lançar, vender, vendas) | `.../gado`, `.../gado/novo`, `.../lotes`, `.../lotes/{loteId}` (+ `editar`, `encerrar`, `apagar-de-vez`, `mudar`, `pesagem`, `pesagens`, `escores/{id}`, `comida/{id}`, `racao`, `escore`, `agua`, `famacha`, `detalhe`, `animais`, `animais/media`, `guia`), `.../gado/reproducao` (+ `estacao`, `estacoes`, `diagnostico`, `exames`), `.../lotes/{loteId}/conta`, `.../gado/compra`, `.../lotes/{loteId}/comparar`, `.../gado/suplemento`, `.../lotes/{loteId}/venda`, `.../lotes/{loteId}/vendas`, `.../gado/vendas` |
| 4 | Animal | 1 | A fazer | |
| 5 | Chuva | 2 | A fazer | |
| 6 | Saúde | 3 | A fazer | |
| 7 | Estoque | 5 | A fazer | |
| 8 | Manejo (protocolos) | 2 | A fazer | |
| 9 | Calendário, Histórico, Notificações | 6 | A fazer | |
| 10 | Custos | 8 | A fazer | |
| 11 | Manutenção, Melhorias | 7 | A fazer | |
| 12 | Autonomia, Simulador, Mercado | 4 | A fazer | |
| 13 | Confinamento | 11 | A fazer | |
| 14 | Crédito (no banco, CAR, dados) | 3 | A fazer | |
| 15 | Cadastro pelo CAR | 3 | A fazer | |
| 16 | Consulta por CAR e pela localização (técnico e agente de crédito) | 5 | A fazer (política própria, como o `FiltroConsulta`) | |
| 17 | Área técnica (`Admin`) | 13 | A fazer (política `admin`) | |
| 18 | Painel de suporte | 4 | A fazer (política `suporte`, ações na trilha) | |
| — | Sem sinal (`SemSinal`, service worker) | 1 | Fica no front: a fila do celular chama as mesmas rotas com o `envio` | |

## Rotinas em segundo plano (ainda no protótipo)

Estas rodam hoje dentro do protótipo (`BackgroundService`). Vêm para cá, em `Jobs/` (como no ClinicCloud), na virada;
até lá, **só uma das duas aplicações** pode rodá-las, para não buscar e gravar em dobro.

- `BuscaPrevisao` (previsão do tempo, Open-Meteo e MET Norway)
- `RotinaDeCotacoes` (SEAGRI-BA, B3, AgroDoc)
- `GeradorDeNotificacoes` (sino)
- `LimpezaDeAcessos` (histórico com mais de 6 meses; incluir aqui a `sessao_api` vencida)
- `RecalculoDaFaixaNormal` (depois do job do satélite)

Os clientes das fontes públicas (`ClientesConsultaCar.cs` e os do mercado) já estão no Core; falta registrá-los com o
`AddHttpClient` junto com a área que os usa.

## Virada (quando o front estiver no ar)

1. Ligar as rotinas aqui e desligar no protótipo.
2. Trazer os serviços do pipeline (`pasto-recortes`, `pasto-carga-sigmine`, `pasto-job-satelite`) para o
   `render.yaml` deste repositório, com `ConnectionStrings__Rebrota`, e tirar do blueprint do protótipo.
3. Arquivar o `pasto-satelite`.
