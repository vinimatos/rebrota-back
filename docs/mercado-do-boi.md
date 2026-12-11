# Mercado do boi: plano

Uma área da fazenda que junta **o preço do boi hoje, o preço do mercado para os próximos meses e a conta de cada
lote**, e explica o resultado na língua do produtor. Parecido com o que outros produtos chamam de "agente de IA", mas
com os números e o texto saindo das regras do Core, sem IA. As fases 0a, 0b, 1 e 3 estão prontas (veja "Situação");
as seções seguintes são o plano original, mantido para referência.

## Situação

**Fase 0a pronta** (o que ficou diferente do plano abaixo):
- **Menu:** o item "Mercado do boi" aparece para todo mundo que vê dinheiro, e não só para fazenda com lote de corte.
  Saber se a fazenda tem lote de corte pediria uma consulta a mais em cada página. Sem lote, a tela mostra o preço e
  um convite para cadastrar o lote.
- **Início:** o atalho ficou como uma linha "Como está o mercado do boi" no bloco "Quanto o gado vai dar", e não no
  "Mais informações". Esse bloco já mostra os lotes e só aparece para quem vê dinheiro.
- **Cartões dos lotes:** usam a conta de cada lote (`ContasDosLotes`, o mesmo número do Rebanho e da página do lote),
  com o selo de lucro, empate ou prejuízo e o mês da venda.
- **Praça da região:** a da cidade da fazenda ou uma até 200 km. Sem a distância (fazenda sem desenho), vale uma do
  mesmo estado. Sem praça na região, a tela diz que ainda não há preço, em vez de mostrar o de outro estado.
- **Boi magro:** só aparece com uma cotação por cabeça lançada na área técnica, do mesmo estado ou oferecida à
  fazenda, que ainda valha. Hoje a busca automática só traz o boi gordo, e a referência do documento técnico, de
  São Paulo, fica de fora.
- **Milho:** ficou fora da 0a. Falta conferir se a página da SEAGRI traz o milho na Bahia.

**Fase 1 pronta** (avisos, só para quem pedir; o que ficou diferente do plano abaixo):
- **A caixa:** "Avisos do mercado" na tela, depois dos lotes, com o botão "Quero receber os avisos" e, depois de
  pedir, "Você recebe os avisos desde…" e "Parar os avisos". Só o dono e o gerente veem a caixa, e cada um pede para
  si. O suporte não pede em nome do dono. O pedido não se apaga: parar grava a data (`mercado_aviso_pedido`).
- **O aviso é só de quem pediu:** a notificação ganhou a pessoa (`notificacao.usuario_id`). Ela some do sino se a
  pessoa sair da fazenda ou virar vaqueiro.
- **Só o preço dispara o aviso.** Cada lote guarda o preço da arroba do último aviso (`mercado_aviso_lote`). A rodada
  refaz a conta do lote com esse preço e compara com a de hoje. Mudar a compra ou o peso do lote não gera aviso.
  - O primeiro preço guardado não avisa.
  - Quando ninguém mais recebia e alguém volta a pedir, os preços guardados se apagam, para não comparar com o preço
    de meses atrás.
- **Gatilhos dos lotes:** a conta mudou de lado (lucro, empate, prejuízo) ou mudou pelo menos 5% do custo do lote.
  Vários lotes na mesma rodada viram um aviso só, com os nomes e o link para a tela do mercado. Um lote sozinho leva
  para a conta dele.
- **Limites como parâmetros** (área técnica, grupo Alertas): `aviso_mercado_dias` (7) e `aviso_mercado_mudanca_pct`
  (5% do custo do lote).
- **Boi magro:** avisa quando um boi magro custa pelo menos 5% menos arrobas de boi gordo que a média dos meses com
  preço dos dois. A média pede pelo menos 3 meses, deixa o mês de hoje de fora e só usa cotações do estado com o mesmo
  peso. No máximo um aviso por mês. Hoje quase não há histórico do boi magro, então esse aviso deve demorar a
  aparecer.
- **Milho:** fica para a 0b, como no plano.

**Fase 0b pronta, sem pagar nem assinar** (o responsável decidiu usar o boletim público da B3; o que ficou diferente
do plano abaixo):
- **Fonte:** o Boletim Diário da B3 (`arquivos.b3.com.br/bdi`), a página pública e gratuita do site da bolsa, sem
  chave e sem cadastro. A rotina pede o ajuste de cada contrato do boi gordo (código `BGI` + mês + ano, como `BGIF27`)
  na tabela "Negócios consolidados" dos derivativos: os 12 próximos meses do último pregão e, para comparar com a
  praça, o contrato do mês de cada pregão que o boletim ainda tem (cerca de 21). O Rebrota guarda o que lê
  (`preco_futuro`), porque o boletim não guarda mais que isso. Roda junto com a busca da SEAGRI, uma vez por dia (pela
  manhã, com o fechamento da véspera), e tem o "Buscar agora" próprio em Admin → Cotações. Falha vira "fora do ar" com
  o motivo, na mesma lista de rodadas (`cotacao_busca`, fonte `b3_boi_futuro`).
- **Sem DATAGRO:** a diferença "sua região × bolsa" compara a praça com o contrato que vence no próprio mês do pregão,
  que no vencimento se acerta pelo preço de São Paulo. Vale o preço da praça do mesmo dia ou de até 3 dias antes, nos
  últimos 120 dias. Com menos de 10 dias comparados, a tela diz "ainda juntando dias" e não mostra o "perto disso na
  sua região". Sem praça na região, mostra só a bolsa.
- **Na tela, à vista** (o responsável pediu a cotação da B3 sem precisar abrir nada; por isso o nome "B3" aparece na
  tela do produtor, como nome da bolsa):
  - no cartão do preço da região, a linha "Na bolsa (B3): R$ 398 para dezembro · fechamento de 7 de dezembro" (sem
    cotação lida: "ainda não está disponível");
  - o bloco recolhido "O boi na bolsa (B3) nos próximos meses", no alto da coluna dos recolhidos (a linha do cartão
    do preço abre o bloco), com os 6 próximos meses, o "perto disso na sua região", a diferença da região, a data do
    fechamento e o aviso de idade (mais de 5 dias);
  - no cartão do lote, o preço do mês da venda ("Para março de 2027, a bolsa paga R$ 406 a arroba (perto de R$ 311
    na sua região)").
- **Ficou de fora:** o milho e a faixa do mês (menor e maior ajuste em 30 dias). A conta do lote continua com o preço
  da praça; a bolsa só informa.
- **Licença:** a política de dados da B3 (desde 01/01/2026) prevê licença para redistribuir os preços num produto. O
  Rebrota mostra o fechamento do dia anterior, com a fonte. Se a B3 cobrar, basta desligar a bolsa
  (`Cotacoes__BolsaLigada=false`; a SEAGRI continua): a tela avisa a idade do fechamento depois de 5 dias e tira a
  bolsa depois de 30.

**Média do boi gordo por estado (AgroDoc AI)** (decisão do responsável: os estados entram como praças distantes, com
a atribuição numa linha discreta):
- **Fonte:** a cotação pública da AgroDoc AI (`agrodocai.com.br/api/v1/cotacao?uf=XX`, sem chave, 100 consultas por
  dia, licença CC-BY-4.0 com a atribuição "AgroDoc AI"). Só o campo `boi_gordo_uf` entra; ele vem para MG, GO, TO,
  SP, MS, MT, PA, RO e PR (a Bahia e o Nordeste não têm). Os outros campos (o boi de São Paulo, a vaca, os grãos)
  ficam de fora: a origem deles não é clara. O dia é o da atualização da página (`atualizado`), no fuso do sistema.
- **Rodada:** terceira busca da rotina do dia (`BuscaDaAgroDoc`, fonte `agrodoc` em `cotacao_busca`), um pedido por
  estado de `Cotacoes:UfsAgroDoc`; grava em `cotacao_arroba` (origem `automatica`, fonte `AgroDoc AI`) como a praça
  "Média de Minas Gerais", uma vez por dia. Estado sem preço não é falha; estado que falha não para os outros e a
  rodada fecha "fora do ar" com o motivo de cada um; consultas do dia acabadas param a rodada. "Buscar agora" próprio
  em Admin → Cotações. `Cotacoes__AgroDocLigada=false` desliga só ela.
- **Na tela:** a média não tem ponto no mapa (a área técnica nem a vê em "Onde fica cada praça"), então fica sem
  distância. Para a fazenda da Bahia, ela aparece só em "Ver mais praças", no fim; à vista seguem as praças do raio de
  200 km. Para a fazenda de um desses estados sem praça no raio, a média do estado vem primeiro (a ordem põe as do
  mesmo estado antes das de outros estados, fora do raio) e é a praça da região no Mercado do boi.
- **Atribuição:** só onde a média aparece, numa linha pequena: "Preços dos outros estados: AgroDoc AI" no pé do
  "Ver mais praças"; "Média do estado: AgroDoc AI" quando é a do estado da fazenda (à vista, no cartão do preço ou
  nas outras praças do mercado).
- **Contas:** a média de outro estado não entra nas contas da fazenda (`ParaContasAsync`): sem praça escolhida, a
  conta usa a cotação mais nova, e ela seria quase sempre essa.

## 1. O que já está decidido

- **Para o produtor** (dono e gerente). Nada nesta etapa é feito para o técnico de campo ou o agente de crédito.
- **Só gado de corte.** O leite fica de fora.
- **Informativo.** Nenhum cliente opera na bolsa hoje. A ideia é trazer a noção de mercado para quem lida com dinheiro.
  O Rebrota mostra preços e contas e **não recomenda operação** ("venda tantos contratos").
- **Opcional e organizado.** Uma tela própria que o produtor abre se tiver interesse, com o essencial à vista e o
  resto recolhido, seguindo a "Tela limpa" do `AGENTS.md`.
- **Três fases:** 0 (a tela), 1 (avisos, só para quem pedir), 3 (perguntas com IA). A antiga fase 2 (área técnica)
  saiu.

**Fase 3 pronta, sem IA** (decisão do responsável: nada de caixa de pergunta; quem quiser perguntar usa outro canal):
- **O resumo** (`ServicoResumoDoMercado`): as regras cruzam o preço da região, a conta dos lotes e a bolsa e escrevem
  em poucas linhas o que importa hoje. Sem serviço de IA, sem custo por uso e com os textos em `mercado.resumo`.
- **Linhas, a do preço primeiro e depois as que pedem atenção:**
  - o preço com a praça e a data, e como andou em um mês. Preço velho aparece como velho ("de 12 dias atrás") e
    deixa os lotes de fora, porque sem preço válido não há conta;
  - o lote que pede atenção: um no prejuízo, com o preço que empata; vários no prejuízo, com os nomes; os que estão
    perto do empate; ou todos no lucro numa linha só;
  - a bolsa no mês da venda do lote que mais pede atenção, contra o preço que empata a conta dele (abaixo, perto ou
    acima), com a data do fechamento. Sem lote com o mês na bolsa, a faixa dos próximos meses na região. Sem a
    diferença da região medida, só a faixa da bolsa (B3), sem comparar com o empate. A bolsa só entra com o fechamento
    de até 5 dias.
- **Só informa:** não diz para vender nem segurar. O cartão termina com "O Rebrota junta os números; a decisão da
  venda é sua."
- **Na tela Mercado do boi:** o cartão "Em resumo" logo depois do preço e da ação principal, sem a linha do preço (o
  cartão de cima já mostra). Cada linha abre a parte que explica (a conta do lote, a lista dos lotes ou o bloco da
  bolsa).
- **No Início:** o cartão próprio "Mercado do boi" (redesenho do painel), ao lado de "Quanto o gado vai dar" no
  computador e logo acima dele no celular. O preço da região em destaque é o mesmo cartão da tela do mercado (partial
  `_PrecoDoBoi`: a praça, como andou e a linha da B3 do mês). O "Comparativo com a B3" fica recolhido e traz o cenário
  ("Na bolsa (B3), em 7 de dezembro: R$ 398 para dezembro e R$ 402 para maio de 2027. Sua região está R$ 22 acima da
  bolsa.", `ServicoBoiNaBolsa.Cenario`; só com o fechamento de até 5 dias) e o caminho para os próximos meses. Os lotes
  não se repetem, porque o bloco do gado já mostra cada um.
- **Mesmos números nas duas telas:** `MercadoDaFazenda` carrega a praça, o histórico, a bolsa e a diferença do mesmo
  jeito para as duas.

## 2. O que a verificação das fontes encontrou

| Fonte | O que encontrei | Consequência |
|---|---|---|
| **B3: preço do boi gordo e do milho no mercado futuro** | A página pública "Ajustes do pregão" deixou de publicar os ajustes em **10/12/2025**; os dados passaram a sair só no **Boletim Diário do Mercado** (tabelas de negócios consolidados de derivativos). A página "Dados Públicos" foi desativada em 19/01/2026. A nova política de dados de mercado vale desde **01/01/2026** e prevê licenças por uso (distribuição, desenvolvimento de produtos, uso próprio). | Tecnicamente dá para ler o boletim. **Mostrar esses preços dentro de um produto pago provavelmente exige licença da B3**; não consegui confirmar se há isenção para dados de fim de dia. É preciso perguntar à B3 antes de colocar no ar. |
| **Referência de São Paulo (o preço em que o contrato se acerta)** | Desde os vencimentos de **fevereiro de 2025**, o contrato de boi gordo da B3 se acerta pelo **Indicador do Boi DATAGRO** (média de 5 dias), e não mais pelo do CEPEA. A parceria CEPEA/B3 terminou; o CEPEA continua publicando o próprio indicador. | A diferença "sua região × São Paulo" deve usar o indicador DATAGRO, que é o do contrato. Não encontrei termos públicos de uso: é preciso consultar a DATAGRO. |
| **CEPEA** | As páginas de indicadores trazem a licença **CC BY-NC 4.0**, que não cobre uso comercial. | Só com autorização escrita do CEPEA. |
| **Praças da Bahia (SEAGRI-BA)** | Já usada pelo Rebrota, com histórico desde 01/01/2026. A página da SEAGRI tem filtro de produto; hoje o Rebrota lê só o boi gordo. | Livre para a fase 0. Falta conferir se ela traz o milho e o boi magro na Bahia. |

Não confirmei nesta verificação o tamanho atual do contrato de boi gordo, que era de 330 arrobas. Também não consegui
ler o texto completo dos comunicados da B3, porque o site dela não abre deste ambiente. Os números acima saíram dos
resumos dos próprios comunicados e de quem já adaptou a coleta (o projeto aberto `rb3`).

Fontes:
[Ajustes do pregão](https://www.b3.com.br/pt_br/market-data-e-indices/servicos-de-dados/market-data/historico/derivativos/s_ajuspreg/) ·
[Desativação de páginas: derivativos](https://www.b3.com.br/pt_br/noticias/desativacao-de-paginas-e-retirada-de-dados-derivativos.htm) ·
[Dados do site B3](https://www.b3.com.br/pt_br/noticias/dados-do-site-b3.htm) ·
[rb3: troca dos endereços descontinuados](https://github.com/ropensci/rb3/pull/127) ·
[Ofício 104/2025: nova política de dados de mercado](https://www.b3.com.br/data/files/CE/74/D1/A8/954599100A29E189AC094EA8/OC%20104-2025%20PRE%20Nova%20Pol%C3%ADtica%20de%20Market%20Data%20(PT)%20V1.8.pdf) ·
[Ofício 135/2024: novo índice de liquidação](https://b3.com.br/data/files/F2/30/96/A0/72E629106EEC8429AC094EA8/OC%20135-2024%20PRE%20Alteracao%20do%20Indice%20de%20Liquidacao%20do%20contrato%20futuro%20de%20Boi%20Gordo%20(PT).pdf) ·
[Ofício 056/2025: mudança no contrato de boi gordo](https://www.b3.com.br/data/files/87/E4/A4/21/10966910B57CA369AC094EA8/OC%20056-2025%20PRE%20Alteracao%20Futuro%20de%20Boi%20Gordo%20(PT).pdf) ·
[Metodologia do Indicador do Boi DATAGRO](https://www.datagro.com/docs/public/Metodologia_do_Indicador_de_Precos_do_Boi_DATAGRO.pdf) ·
[Indicador do boi gordo no CEPEA](https://cepea.org.br/br/indicador/boi-gordo.aspx)

### O que isso muda no plano

A fase 0 se divide em duas, para não ficar parada esperando licença:

- **0a, só com dados livres (SEAGRI e os da própria fazenda):** o preço na região, como ele andou nos últimos meses,
  a relação entre boi magro e boi gordo e, para cada lote, o preço em que a conta empata. Já entrega a tela e boa parte
  do valor.
- **0b, depois da licença:** o preço do mercado para os próximos meses (B3) e a diferença entre a região e São Paulo
  (DATAGRO). Encaixa na mesma tela, sem mudar a estrutura.

**Para você decidir ou providenciar:** falar com a B3 (licença dos dados de fim de dia do boi gordo e do milho para
mostrar num aplicativo pago) e com a DATAGRO (indicador do boi). As duas respostas definem o custo e a data da 0b.

## 3. Fase 0: a tela "Mercado do boi"

### Onde fica e quem vê

- Endereço `/fazenda/{id}/mercado` (`Pages/Mercado/Index`), nas convenções de filtro do `Program.cs`.
- **Tela de dinheiro:** `"/Mercado/"` entra em `TelasDeDinheiro` (`FiltroEquipe`). O vaqueiro não vê (404) e o menu
  esconde o item.
- **Menu:** grupo "Gestão da fazenda" (`NavegacaoFazenda`), perto de "Crédito rural", só com `comDinheiro` **e** com
  pelo menos um lote de corte. Fazenda só de leite não vê o item.
- **Atalhos onde o assunto já aparece:** um link "Como está o mercado" na venda do lote (`Gado/Venda`) e na projeção
  da engorda (`Confinamento`).
- **Início:** depois que a tela existir, uma linha dentro do bloco "Mais informações" (já recolhido e com
  `data-lembrar`), repetindo o preço da região e abrindo a tela. Respeita a regra do painel: só repete número de outra
  tela.

### Como a tela fica (celular primeiro, 360×740)

**Primeira tela**
1. Título "Mercado do boi" e o caminho de volta do `_Layout`.
2. Resposta principal: **"Arroba do boi gordo na sua região: R$ 318"**, com a praça e a data por extenso abaixo
   ("Feira de Santana, 5 de dezembro"). A praça é a mais próxima com cotação recente (`ServicoCotacao.RaioPracasKm`).
3. Uma linha de tendência: "R$ 12 acima de um mês atrás" ou "Parecido com um mês atrás".
4. Na 0b, mais uma linha: "Para março, o mercado paga perto de R$ 312 na sua região".
5. Um único `botao-primario`: **"Comparar vender ou segurar"**, que abre o comparador que já existe.

**Seus lotes** (`cartao` fechado, os que pedem atenção primeiro, até 3 e "Ver todos (n)")
- Lote em confinamento (tem data de saída): título com o nome do lote, selo e até 3 linhas:
  "Sai em 14 de março" · "Sua conta empata em R$ 290 a arroba" · "No preço de hoje, sobram R$ 210 por cabeça".
  O selo tem texto: **"Paga a conta"**, **"Perto do empate"** ou **"Não paga a conta"**.
  - O preço do selo é o de hoje na 0a e o do mês de saída na 0b.
  - "Perto do empate" é uma faixa definida como parâmetro (por exemplo, 5% acima ou abaixo).
- Lote de pasto (sem custo projetado): "Vale hoje perto de R$ 2.900 por cabeça", com link para o comparador.
- Atrás de "Ver mais": a conta completa (receita, custos, descontos) com link para a projeção.

**Blocos recolhidos** (`details.bloco-recolhido` com `<ver-mais />`, `data-tema="terra"`)
- "Como o preço andou": linha dos últimos 12 meses na praça (Chart.js). Na 0b, a linha continua com os meses à frente
  e uma faixa.
- "Boi magro e boi gordo": quantas arrobas de boi gordo pagam um boi magro hoje, comparado a 3 e 12 meses atrás.
- "Sua região e São Paulo" (0b): quanto a praça costuma ficar abaixo de São Paulo e há quanto tempo isso é medido.
- "A comida do cocho" (0b, ou 0a se a SEAGRI trouxer o milho): o preço do milho e o que ele faz com a diária.
- "Como funciona":
  - de onde vem cada número e de quando;
  - por que o preço do mercado futuro não é previsão, e sim o preço negociado hoje;
  - por que a praça fica abaixo de São Paulo;
  - "O Rebrota mostra o preço; a decisão da venda é sua".

**Rodapé:** a fonte e a data de cada número. Fonte fora do ar aparece como "fora do ar" com o motivo. Preço com mais
de alguns dias aparece com a idade ("preço de 4 dias atrás"), nunca como se fosse de hoje.

**Computador (lg):** duas colunas, com o preço e os lotes à esquerda e os blocos à direita.

### Regras no Core (puras, com teste)

`ServicoMercado` (em `Servicos/`), sem banco, recebe as cotações, os lotes e o "hoje" (`Relogio.Hoje`):

| Regra | Entrada | Saída |
|---|---|---|
| `PrecoNaRegiao` | cotações das praças, posição da fazenda, hoje | praça, preço, data e idade; nulo sem cotação no raio |
| `Tendencia` | histórico da praça | diferença para 30 dias atrás; "parecido" abaixo de um limiar |
| `RelacaoDeTroca` | boi magro e boi gordo da praça | arrobas por boi magro, hoje, 3 e 12 meses atrás |
| `CartaoDoLote` | projeção do ciclo (`ServicoProjecao`: o preço que empata), preço usado, data de saída | selo, sobra por cabeça, frases |
| `CurvaDoBoi` (0b) | preços de ajuste dos vencimentos | preço por mês, com a faixa do mês: o menor e o maior ajuste daquele vencimento nos últimos 30 dias |
| `DiferencaDaRegiao` (0b) | praça e indicador de São Paulo nos mesmos dias | diferença média e semanas de histórico; abaixo de um mínimo de semanas: "ainda juntando histórico" |
| `PrecoFuturoNaRegiao` (0b) | curva e diferença | preço por mês na região |

Os limiares (faixa do "perto do empate", "parecido", idade máxima do preço, mínimo de semanas) entram como parâmetros,
como os de confinamento.

**Testes** (`tests/Rebrota.Core.Tests`):
- praça fora do raio;
- cotação velha;
- lote já no peso;
- lote sem preço de comida;
- relação de troca sem boi magro;
- curva com vencimento sem negócio;
- diferença com poucas semanas;
- selo nas três situações e nas bordas da faixa.

### Banco (migration nova, número livre na hora)

- **0a: nada novo.** As cotações já estão em `cotacao_arroba`. Se a SEAGRI trouxer o milho, ele entra com a categoria
  nova no enum, no CHECK e no `.Banco()`.
- **0b:**
  - `preco_futuro`: produto (`boi_gordo`, `milho`), mês de vencimento, dia do pregão, preço de ajuste, unidade, fonte e
    quando foi buscado. Índice único (produto, vencimento, pregão) e CHECK de preço positivo.
  - `referencia_sp`: dia, preço e fonte do indicador de São Paulo.
  - `mercado_busca`: as rodadas da busca, como a `cotacao_busca`.

### Busca (0b)

- Um `RotinaDoMercado` no molde da `RotinaDeCotacoes`: uma vez por dia, depois que o boletim sai, com tempo curto, e
  falha virando "fora do ar" com o motivo.
- O cliente HTTP fica num `ClientesMercado.cs`, no padrão `ClienteFonte` / `ResultadoFonte`.
- Na área técnica (`/admin`, uso interno), uma tela "Mercado" com as rodadas e um "Buscar agora", como a de cotações.
- Nenhum pacote novo: lê o CSV do boletim com o que o .NET já tem.

### Frases

Seção nova `mercado` em `frases.pt-BR.json`, sem siglas e com datas por extenso. Exemplos:

- "Arroba do boi gordo na sua região: R$ {preco}"
- "{praca}, {data}" · "Preço de {dias} dias atrás"
- "R$ {valor} acima de um mês atrás" · "Parecido com um mês atrás"
- "Sua conta empata em R$ {preco} a arroba"
- "No preço de hoje, sobram R$ {valor} por cabeça" · "No preço de hoje, faltam R$ {valor} por cabeça"
- "Hoje, {arrobas} arrobas de boi gordo pagam um boi magro"
- "Para {mes}, o mercado paga perto de R$ {preco} na sua região" (0b)
- "Na sua região, a arroba costuma ficar R$ {valor} abaixo de São Paulo" (0b)
- "O Rebrota mostra o preço; a decisão da venda é sua."

### Interface

- Componentes existentes: `cartao`, `selo` com texto, `bloco-recolhido`, `ver-mais`, `botao-primario`.
- Variante `dark:` com os tokens `--fi-*`.
- Dados do gráfico em `<script type="application/json">`, com uma tabela simples atrás de "Ver os números" para quem
  não enxerga o gráfico.
- Página leve, sem mapa.

## 4. Fase 1: avisos, só para quem pedir

- **Pedido do produtor:** uma caixa "Avisos do mercado" na própria tela, para o dono e o gerente.
  - A escolha fica gravada por pessoa e por fazenda, com a data, numa tabela nova.
  - Sem a escolha, nada é enviado.
- **Onde aparecem:** nas Notificações que já existem. O `GeradorDeNotificacoes` chama uma regra pura
  (`ServicoAvisosDoMercado`), e a chave de cada aviso impede repetir.
- **Gatilhos** (cada um com o lote e o link para a tela):
  - o preço usado no lote passou para o outro lado do ponto de empate;
  - a sobra prevista do lote mudou mais que um limite desde o último aviso;
  - a relação entre boi magro e boi gordo ficou melhor que a média dos últimos 12 meses;
  - na 0b, o milho subiu a ponto de a diária do cocho passar do que a arroba paga.
- **Limite:** no máximo um aviso por lote por semana, com o limite como parâmetro.
- Frases prontas em `mercado.avisos`, como o resto.

## 5. Fase 3: perguntas com IA (esboço)

- **Onde fica:** um bloco recolhido no fim da tela, "Pergunte sobre o mercado". Por exemplo: "vale segurar o lote da
  Represa até abril?".
- **A IA não calcula.** Ela só chama as regras do Core como ferramentas (preço na região, cartão do lote, comparador,
  projeção) e explica o resultado, citando a fonte e a data de cada número.
- **Precisa de internet**, e diz isso. O resto da tela continua funcionando sem sinal.
- **Registro:** cada pergunta e resposta fica gravada (quem, quando, números usados) para conferir a qualidade.
- **Limite:** um número de perguntas por dia por fazenda.
- **Rótulo:** a resposta aparece como escrita pelo assistente, separada das frases do Rebrota.
- **Decisões antes de começar:**
  - o serviço de IA e o pacote ou cliente HTTP, que precisam ser combinados (`AGENTS.md`);
  - o custo por pergunta;
  - uma exceção escrita no `AGENTS.md` à regra "texto do produtor só em `frases.pt-BR.json`", valendo só para esse
    bloco.

## 6. Cuidados que valem para todas as fases

- **Não é recomendação de investimento.** Mostrar cenários e contas; nunca dizer para comprar ou vender contrato. Vale
  consultar um advogado sobre as regras da CVM antes da fase 3.
- **Não é previsão.** O preço do mercado futuro é o que se negocia hoje para aquele mês. A tela sempre mostra uma
  faixa e explica isso no "Como funciona".
- **Número sem fonte não aparece.** Fonte fora do ar vira "fora do ar" com o motivo, nunca "sem mudança" nem zero.
- **Dados licenciados** só entram no ar com a licença assinada.

## 7. Ordem sugerida

1. Pedir as licenças à B3 e à DATAGRO; em paralelo, começar a 0a.
2. 0a:
   - conferir se a SEAGRI traz o milho e o boi magro;
   - `ServicoMercado` com os testes;
   - frases;
   - a tela;
   - menu, filtro e atalhos;
   - conferir no celular e no tema escuro.
3. Linha no "Mais informações" do Início.
4. Fase 1, avisos, sobre os dados da 0a.
5. 0b, quando houver licença: tabelas, rotina de busca, tela na área técnica, curva e diferença da região.
6. Fase 3, com as decisões da seção 5 tomadas.
