# Compra e venda do gado e custo da arroba: plano

Duas funções para o produtor que lida com dinheiro (dono e gerente; o vaqueiro não vê):

- **Parte A, "Negociar o gado":** a conta de uma compra ou venda animal por animal, como a planilha de compra e venda
  que o produtor usa hoje (a da JetBov), mas dentro do Rebrota: os animais, os pesos e o preço da região já vêm do app,
  e o fechamento grava a venda ou a compra de verdade.
- **Parte B, "Quanto custa produzir a arroba":** o custo de produção da fazenda no ano, pelo método do CUSTObov da
  Embrapa Gado de Corte, montado com o que o Rebrota já guarda.

As duas se encontram num número: **o custo da arroba vira o piso da negociação** ("Abaixo de R$ 245 a arroba você vende
no prejuízo"), e aparece também no Mercado do boi e na conta do lote.

## Situação

**Fase A1 feita**, sem o brinco como requisito: a venda parte do lote (quantos saem e o peso médio) e o brinco é uma
escolha a mais quando o lote tem brincos. A forma do preço ganhou o valor do lote ("vendi os 22 por R$ 80 mil"), e o dia
depois de hoje vira a simulação (o peso vai para o dia pelo ganho do lote; nada é gravado). Migrations 0109 e 0110,
`ServicoVendaPorAnimal`, rotas `lotes/{loteId}/venda/animais` (+ `conta`) e `lotes/{loteId}/vendas/animais`; no front, a
tela Vender em 3 passos. A venda pela quantidade não leva os animais com brinco, a não ser o lote todo (eles saem junto).
As outras fases são plano.
As decisões que dependem do responsável estão na seção 6.

Este plano é de função nova. No `rebrota-front`, a migração segue a regra "paridade antes de melhoria": as telas daqui
entram como etapa própria, depois de combinada, e não no meio da migração de uma tela.

## 1. O que já existe e será reaproveitado

| Parte do Rebrota | O que faz hoje | Uso aqui |
|---|---|---|
| Vender (`/lote/:id/venda`, `VendaCommandHandler`, tabela `venda`) | Um lote por vez: quantos animais, peso médio, preço pela arroba ou o total, comprador e dia. Vender todos encerra o lote; carência em aberto pede confirmação. Grava com `envio` (sem sinal). | Continua sendo o único registro da venda. A negociação fechada grava uma `venda` por lote. |
| Vendas e margem (`/fazenda/:id/vendas`) | A margem de cada lote vendido e o histórico dos preços recebidos. | Ganha o botão "Nova negociação" e a lista das propostas guardadas. |
| "É uma boa compra?" (`/fazenda/:id/gado/compra`) | A conta do lote antes de comprar, sem gravar. | A compra animal por animal parte dela e ganha "Fechar a compra". |
| Conta do lote (`lote_conta`, `ServicoResultadoDoLote`) | O que pagou, metas, custo até a venda, arroba que empata. | Recebe a compra fechada; mais tarde, o custo da fazenda da Parte B. |
| "Vender, segurar ou confinar?" (`ServicoComparador`) | Já desconta funrural e comissão (`FunruralPct`, `ComissaoPct`). | Os mesmos descontos e parâmetros na negociação. |
| Animais pelo brinco (`animal`, `pesagem_animal`) | Cadastro opcional, peso de cada animal e como foi medido. | O peso de cada animal na negociação. **Hoje a venda não dá saída nos animais** (`saiu_em` fica vazio): a negociação passa a dar. |
| Mercado do boi (`cotacao_arroba`, praça da região) | O preço da arroba na região, o boi magro, a bolsa. | O preço que vem preenchido, com a praça e a data. |
| Gastos (`custo_fixo`, `despesa`, `racao_compra`, deslocamentos, `ocorrencia_estrutura`) e o relatório de gastos do ano | O que saiu do bolso, mês a mês, por tipo e por lote. | A primeira camada do custo de produção. |
| Melhorias e obras (`melhoria`, `melhoria_orcamento`) e Manutenção (`estrutura`) | As obras com orçamento e as estruturas da fazenda. | Base do desgaste (depreciação), com o valor e a vida útil que faltam. |
| Pastos (`area`, área calculada no banco) | Os hectares de cada pasto. | Os números por hectare. |
| Parâmetros com fonte (0092, 0094) | Números de referência com a fonte oficial, na área técnica. | Rendimento de carcaça padrão, vida útil e taxa de juros, com a Embrapa como fonte. |

## 2. Parte A: "Negociar o gado"

### O que a planilha faz e o que não vamos copiar

A planilha tem uma aba por categoria (boi gordo, boi magro, vaca de descarte, novilha, bezerro). Cada linha é um
animal: brinco, peso vivo e rendimento de carcaça. O preço sai de `peso × rendimento ÷ 15 × preço da arroba`. Um
relatório soma as categorias, aplica um desconto (%) e divide em parcelas.

Fica de fora, por estar errado ou ser pouco para o caso:

- **O total deixa os bezerros de fora** (`=SUM(B6:B9)` e `=SUM(C6:C9)` no relatório, sem a linha 10). O desconto e as
  parcelas saem errados quando há bezerro.
- **Rendimento de carcaça em tudo.** Boi magro, garrote e bezerro costumam ser negociados pela arroba viva (peso ÷ 30)
  ou por cabeça, e não pela carcaça.
- **Um desconto só.** Funrural, comissão e frete são coisas diferentes, e o Rebrota já separa os dois primeiros.
- **Parcelas sem datas.** Só divide o valor; não diz quando cada parcela entra.
- **Linhas vazias contadas** (brinco 0, linhas com rendimento já preenchido e sem peso).

### Onde fica e quem vê

- **Tela de dinheiro** (`Dinheiro = true`): o vaqueiro não vê (404) e o botão some para ele.
- **Sem item novo no menu.** Três portas, onde o assunto já aparece:
  1. **No lote:** "Vender" (`/lote/:id/venda`) passa a ter a escolha "Vender animal por animal" quando o lote tem
     animais com brinco. Sem brinco, continua como hoje (quantidade e peso médio).
  2. **Em "Vendas e margem":** o botão "Nova negociação", para vender de vários lotes de uma vez (boi gordo e vaca de
     descarte para o mesmo frigorífico, por exemplo), e a lista "Propostas guardadas".
  3. **Na compra:** "É uma boa compra?" ganha "Fechar a compra", com a lista dos animais que chegaram (opcional).
- **Atalho no Mercado do boi:** no cartão de cada lote, "Simular a venda deste lote" abre a negociação com o lote e o
  preço da região.

### Como a tela fica (celular primeiro, 360×740)

Três passos, com o total sempre à vista num rodapé fixo ("12 animais · R$ 48.300").

**Passo 1. Quais animais vão**
- Uma caixa por lote: "Todos", "Só alguns" ou "Uma quantidade" (lote sem brinco).
- Em "Só alguns": cartões com o brinco, o último peso, o dia e como foi medido ("pesado na balança há 12 dias";
  "estimado a olho" aparece como estimativa). Caixa de marcar em cada cartão; busca pelo brinco.
- Peso velho (mais de 30 dias) ganha a linha "Esse peso é de 2 meses atrás. Pese antes de fechar ou corrija aqui." O
  peso corrigido na negociação **não vira pesagem** do animal (a pesagem é lançada à parte, como hoje).
- No computador: tabela que dá para editar (brinco, peso, rendimento, preço), como a planilha.

**Passo 2. Como vai ser pago**
- Para cada grupo (cada lote, ou cada categoria numa negociação de vários lotes), a forma do preço:
  - pela arroba de carcaça: peso × rendimento ÷ 15 × preço (o normal do boi gordo e da vaca para o frigorífico);
  - pela arroba viva: peso ÷ 30 × preço (o normal do boi magro e da reposição);
  - por cabeça;
  - por quilo vivo.
- O preço vem preenchido com o da região ("Feira de Santana, 5 de dezembro. Troque se o comprador ofereceu outro").
- Rendimento de carcaça: o do grupo (padrão de 50%, parâmetro com fonte) e, se quiser, o de cada animal. Na tela, nada
  de "RC": "Rendimento de carcaça (quanto do peso vivo vira carcaça)".
- "Trava" de rendimento: o produtor marca o rendimento acertado com o comprador. Se o rendimento do frigorífico vier
  diferente depois, a correção da venda é feita no fechamento (seção "Depois do abate").
- Descontos, separados e cada um opcional: funrural (%, com o padrão do comparador), comissão do corretor (%), frete
  (R$) e "outro desconto" (% ou R$, com o motivo).
- Pagamento: à vista ou em parcelas, com o número de parcelas e o dia de cada uma (a primeira e o intervalo). A tela
  mostra o valor e o dia de cada parcela. Juros e "quanto isso vale hoje" ficam de fora da primeira entrega.

**Passo 3. Conferir e fechar**
- A resposta primeiro: "Você recebe R$ 45.885 por 12 animais (R$ 3.824 por cabeça)."
- Depois, recolhidos: a conta por grupo, os descontos e as parcelas.
- Linha da conta do lote, para cada lote com conta: "Neste preço, o lote Novilhas 2025 fecha com R$ 210 de lucro por
  cabeça." Com a Parte B pronta, também o piso: "Abaixo de R$ 245 a arroba, a venda não paga o custo da fazenda."
- Dois botões:
  - **"Guardar como proposta"** (secundário): grava a negociação sem tocar no rebanho. Ela pode ser aberta, mudada e
    mandada.
  - **"Fechar a venda"** (principal): grava a venda de cada lote, dá saída nos animais com brinco (`vendido`) e encerra
    os lotes que ficarem sem animais. Mesma confirmação de carência da venda de hoje.
- **"Mandar para o comprador"**: o resumo em PDF (animais, pesos, preço, descontos, parcelas, sem custos nem margem),
  entregue por `arquivos().entregar` (compartilhar no WhatsApp ou baixar).

**Depois do abate (fase A3):** o frigorífico manda o romaneio com o peso da carcaça. A venda fechada aceita a correção
com o peso real de cada animal ou do grupo, como as outras correções de lançamento (no lugar, com rastro). O histórico
de preços passa a mostrar o rendimento real de cada venda.

### Regras (Core)

- `ServicoNegociacao` (puro, com teste):
  - valor de cada item pela forma do grupo;
  - descontos na ordem: funrural e comissão sobre o bruto, depois frete e outros em reais (o mesmo que o comparador já
    faz com funrural e comissão);
  - parcelas: o líquido dividido em partes iguais, com o centavo que sobra na última;
  - conferências: animal que já saiu do cadastro, animal que mudou de lote, peso fora de 20 a 1.500 kg, rendimento fora
    de 40% a 65% (os limites dos parâmetros do confinamento), mais animais do que o lote tem.
- Números digitados vão como texto ("2,5"), lidos no handler com `Numeros.Ler`, como no resto da API.
- A frase da resposta e as linhas da conta vêm de `Textos/frases.pt-BR.json` (`negociacao`).

### Banco (migration nova)

- `negociacao`: fazenda, tipo (`venda`, `compra`), situação (`proposta`, `fechada`, `cancelada`), comprador ou
  vendedor, data, descontos (funrural %, comissão %, frete, outro e o motivo), parcelas (quantidade, primeira data,
  intervalo em dias), quem fez, `envio`, `versao`. Proposta corrige-se no lugar com rastro (`alteracao`); fechada não
  muda (só a correção do pós-abate, com rastro); nunca `DELETE`.
- `negociacao_grupo`: o lote (ou a categoria, na compra), a forma do preço, o preço, o rendimento padrão.
- `negociacao_item`: o animal (quando tem brinco) ou a quantidade (sem brinco), o peso, o rendimento do item (nulo: o
  do grupo), o valor calculado no fechamento.
- `venda` ganha `negociacao_id` (nulo para a venda de hoje). Fechar grava, numa transação, uma `venda` por lote e a
  saída dos animais (`saiu_em`, `saida_motivo = 'vendido'`).
- Compra fechada: cria o lote, a `lote_conta` (valor, animais, peso médio e dia) e, se houver brincos, os animais com a
  pesagem de entrada.
- Conferências no banco: o lote e o animal são da fazenda da negociação; um animal só numa negociação fechada; o
  índice único do `envio`.

### Rotas da API

Todas com `[AcessoFazenda(Gravar, DadosDoProdutor = true, Dinheiro = true, Trilha = "...")]` na gravação:

- `GET .../negociacoes` (propostas e fechadas) e `GET .../negociacoes/{id}`;
- `GET .../negociacoes/conta` (a conta sem gravar, com os animais e o preço da região, para o passo 1 abrir preenchido);
- `POST .../negociacoes` (guardar a proposta), `PUT .../negociacoes/{id}` (corrigir, com a `versao`; 409 se outro
  corrigiu antes);
- `POST .../negociacoes/{id}/fechar` (com `envio`), `POST .../negociacoes/{id}/cancelar`;
- `GET .../negociacoes/{id}/pdf` (o resumo para o comprador).

### Sem sinal

- Montar a negociação usa os animais e o preço guardados no aparelho (as consultas do TanStack Query ficam guardadas).
- "Fechar a venda" segue a venda de hoje: vai com `envio` e, sem sinal, entra na fila ("Guardado no celular.").
- "Guardar como proposta" e o PDF precisam de sinal (`modo: "precisaSinal"`).

## 3. Parte B: "Quanto custa produzir a arroba"

### O método (CUSTObov) e os nomes na tela

O CUSTObov (Documentos 241, Embrapa Gado de Corte, 2017) separa:

| No CUSTObov | O que é | Na tela do produtor |
|---|---|---|
| Despesas | O que saiu do bolso: insumos, empregados, serviços, impostos | "O que saiu do bolso" |
| Depreciações | A perda de valor do que dura mais de um ano: instalações, máquinas, equipamentos, pastagens perenes | "O desgaste de cercas, máquinas e pasto" |
| Pró-labore | A retirada do produtor e da família, pela parte do tempo dedicada ao gado | "A sua retirada" |
| Custo operacional | Despesas + depreciações + pró-labore | "O custo para tocar a fazenda" |
| Custo de oportunidade (juros) | O que o capital (terra, benfeitorias, rebanho) renderia fora da fazenda | "O que o dinheiro parado renderia" |
| Custo total | Custo operacional + juros | "O custo completo" |
| Margem bruta, margem operacional, lucro | Receita menos cada degrau | "Sobrou depois do bolso", "Sobrou depois do desgaste", "Lucro de verdade" |

As siglas e os nomes técnicos (custo operacional efetivo, custo operacional total, custo total, margem bruta) aparecem
**só na área técnica**, como manda o `AGENTS.md`.

### A produção do ano, sem digitar

O CUSTObov divide o custo pela **produção** do ano, e não pelo que foi vendido:

```
kg produzidos = (rebanho no fim do ano − rebanho no começo, em kg vivos) + kg vendidos − kg comprados
arrobas produzidas = kg produzidos × rendimento de carcaça padrão (50%) ÷ 15
custo da arroba = custo ÷ arrobas produzidas
```

No CUSTObov, o produtor digita tudo isso. O Rebrota calcula sozinho:

- **rebanho no começo e no fim:** a quantidade de cada lote no dia × o peso do lote no dia (a pesagem mais perto,
  levada ao dia pelo ganho por dia, o mesmo cálculo da conta do lote);
- **vendidos:** as vendas do ano (`venda`: animais × peso médio);
- **comprados:** as contas dos lotes que entraram no ano (`lote_conta`: animais × peso de entrada).

A tela diz de onde veio o peso: lote sem pesagem há mais de 90 dias entra como estimativa e baixa a confiança da conta
("A conta está boa para 3 dos 5 lotes. Pese o lote Vacas para ela ficar completa.").

A compra de animais entra à parte, como no CUSTObov: o custo da arroba **produzida** não inclui a compra; a margem do
ano inclui.

### De onde vem cada número

| Degrau | Já existe | Falta |
|---|---|---|
| O que saiu do bolso | Custos fixos, despesas, ração comprada, idas à fazenda, custos da manutenção (os mesmos totais do relatório de gastos) | Nada. Sai na primeira entrega. |
| A sua retirada | — | Categoria nova nos custos fixos: "Retirada do dono", com a parte do tempo dedicada ao gado (%). |
| O desgaste | As estruturas da manutenção e as obras prontas, com orçamento | O valor de cada estrutura e a vida útil (padrão por tipo, com fonte). O pasto formado: valor da formação e anos. |
| O que o dinheiro parado renderia | O rebanho (com o preço da região), as estruturas | O valor da terra (por hectare, na fazenda) e a taxa (parâmetro, por exemplo a da poupança, com fonte). |
| A receita | As vendas do ano (`venda`) e a valorização do rebanho que ficou | Outras receitas (aluguel de pasto), opcional. |
| Por hectare | A área dos pastos | Nada. |

### Onde fica e como a tela fica

- **Onde:** uma aba nova em "Gastos e manutenção", ao lado do relatório de gastos: **"Quanto custa produzir a
  arroba"** (`/fazenda/:id/custos/arroba?ano=`). Tela de dinheiro.
- **Resposta primeiro:** "Em 2026, cada arroba produzida custou R$ 245. Na sua região, a arroba está R$ 318." com o
  selo em texto ("Paga o custo", "Perto do custo", "Não paga o custo"). O ano corrente aparece como "até hoje".
- **Os degraus**, em lista (celular) ou tabela (computador), cada um em reais e por arroba:
  "O que saiu do bolso: R$ 180 por arroba" → "+ o desgaste e a sua retirada: R$ 221" → "+ o que o dinheiro parado
  renderia: R$ 245". Cada degrau com o "O que é isso?".
- **Recolhidos:** de onde veio a produção (rebanho no começo e no fim, vendidos e comprados, com os lotes), por
  hectare, por cabeça por mês, o que mais pesou no custo, e o ano anterior.
- **"O que falta para a conta ficar completa":** uma lista com links, no estilo dos Primeiros passos (pesar o lote X,
  informar o valor da terra, a vida útil das estruturas, a sua retirada). A conta aparece com o que já dá; nunca
  bloqueia a tela.
- **Para levar:** o PDF e a planilha, como o relatório de gastos, e a opção de anexar em "Crédito rural" (a autorização
  de dados para o agente de crédito já existe).

### Parâmetros (área técnica, com fonte)

Rendimento de carcaça padrão para a produção (50%), vida útil e valor final de cada tipo de estrutura, anos do pasto
formado e taxa de juros do capital. Ficam na área técnica, com a fonte (CUSTObov e as publicações da Embrapa) como os
parâmetros do pasto (0092). Os valores exatos de vida útil e de taxa do CUSTObov precisam ser conferidos na planilha
dele antes de entrar.

### Onde o número aparece depois

- **Negociação (Parte A):** o piso da venda.
- **Conta do lote:** o "custo da fazenda por cabeça por mês" passa a poder vir da Parte B (hoje vem só dos custos fixos
  divididos pelo peso dos lotes).
- **Mercado do boi:** uma linha no resumo ("Sua arroba custa R$ 245; a região paga R$ 318").
- **Início:** só repete o número, dentro do bloco "Quanto o gado vai dar", como manda a regra do painel.

## 4. Fases e ordem

| Fase | O que entra | Por que nesta ordem |
|---|---|---|
| **A1** | Venda animal por animal num lote só: os três passos, descontos, parcelas, "Fechar a venda" com saída dos animais. Sem proposta guardada. | A menor mudança com mais valor: aproveita a venda de hoje e os brincos. |
| **B1** | "Quanto custa produzir a arroba" só com "o que saiu do bolso" e a produção calculada. | Os dados já existem; só leitura. |
| **A2** | Negociação com vários lotes, propostas guardadas, PDF para o comprador, "Fechar a compra". | Precisa das tabelas novas. |
| **B2** | O desgaste, a retirada e o dinheiro parado, com os parâmetros e a lista do que falta. | Precisa de cadastros novos. |
| **A3** | A correção depois do abate (o romaneio do frigorífico) e o piso da Parte B na negociação. | Junta as duas partes. |

Cada fase segue o passo a passo de rota nova do `AGENTS.md` (regra no Core com teste, handler, DTO, rota com
`[AcessoFazenda]`, teste de integração do acesso: dono, de outro → 404, administrador comum → 403 ao gravar, vaqueiro →
404, suporte → trilha) e é marcada em `docs/migracao.md`.

## 5. Front (`rebrota-front`)

- Rotas novas em `src/app/telas.ts` (lazy), com `menuFazenda`: a negociação como `formulario` com voltar; o custo da
  arroba na aba `custos`.
- Textos só de `src/textos` (seções `negociacao` e `custoDaArroba`), vindos das frases da API.
- Tipos só gerados (`npm run gen:api`).
- Gravação por `useLancamento` (`envio`, fila sem sinal) no "Fechar a venda".
- Conferir em 360×740 e no computador, claro e escuro, com e sem sinal.

## 6. Para você decidir

1. **Nome na tela:** "Negociar o gado", "Romaneio" ou "Compra e venda"?
2. **Vários lotes já na A1**, ou só um lote por vez no começo?
3. **Juros nas parcelas** ("quanto isso vale hoje"): entra na A2 ou fica de fora?
4. **Valor da terra:** pedir ao produtor, ou usar uma referência por região (qual fonte)?
5. **Confirmação do método:** a notícia da Embrapa que você mandou não abriu daqui (o site respondeu 503 e depois
   recusou a conexão). Este plano segue o manual do CUSTObov; confirme que a notícia fala dele.
6. **Ordem das fases:** A1 antes de B1, como acima, ou o custo primeiro?

## Fontes

[CUSTObov: aplicativo para controle de custos e margens da bovinocultura de corte (Documentos 241, Embrapa Gado de Corte, 2017)](https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/1082372/1/Custobovaplicativoparacontroledecusto.pdf) ·
[Agência FAPESP: ferramenta calcula custos da pecuária de corte por hectare](https://agencia.fapesp.br/ferramenta-calcula-custos-da-pecuaria-de-corte-por-hectare/26391) ·
[Compre Rural: ferramenta para cálculo de custos da pecuária de corte é atualizada](https://comprerural.com/ferramenta-para-calculo-de-custos-da-pecuaria-de-corte-e-atualizada/) ·
[Notícia da Embrapa enviada pelo responsável](https://www.embrapa.br/busca-de-noticias/-/noticia/26367978/ferramenta-para-calculo-de-custos-da-pecuaria-de-corte-e-atualizada) ·
Planilha de compra e venda (JetBov), enviada pelo responsável.
