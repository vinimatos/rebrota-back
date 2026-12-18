# Proposta: "O que mudou no pasto" (comparar uma foto do satélite com outra)

> **Situação (21/11/2026):** fase 1 feita (tela "O que mudou", com o bloco descansado × com gado e o atalho "Ano passado
> nesta época") e a central de notificações (seção 10). Os limiares foram conferidos com a série real e mudaram de
> 0,05/0,10 para **0,08/0,15** (seção 7). Falta: "Foto a foto" no detalhe da área, "Mandar no WhatsApp", aviso no celular
> com o app fechado e a fase 3.
>
> **Redesenho (08/12/2026), "Evolução dos pastos":** quantos pastos ficaram mais verdes, parecidos e mais secos no
> resumo (cada número leva ao grupo); os pastos em grupos, os mais secos primeiro (`ServicoMudancaDoPasto.Agrupar`);
> cada cartão com o verde medido nas duas fotos e a diferença, explicados num "O que é este número?" (decisão do
> responsável: o número aparece só nesta tela); o mapa abre comparando as duas fotos com uma barra de arrastar
> (a situação para a época em cada foto, mapa.js `iniciarComparar`), e "Mudança" continua como a outra aba. No
> computador, a lista à esquerda e o mapa parado à direita. Ainda não há a foto de satélite de cada data: o que se
> compara é a cor de cada pasto; mostrar as fotos de verdade depende de o job guardar os recortes.

Situação real que deu origem a esta proposta: a fazenda tinha a foto de **8 de novembro** e entrou a de
**20 de novembro**. Dissemos ao produtor que o pasto melhorou e ele perguntou: *"Melhorou como? Onde?"*. Hoje o
sistema não responde isso. Ele mostra **como cada pasto está agora** comparado com os outros anos (faixa normal),
mas não mostra **o que mudou de uma foto para a outra**, nem relaciona a mudança com a chuva e com o gado.

## 1. O problema, do ponto de vista do produtor

| O que ele quer saber | Hoje |
|---|---|
| "O pasto melhorou desde a última vez?" | Precisa lembrar como estava. A tela só mostra a situação atual. |
| "Quais pastos responderam mais à chuva?" | Não existe. A linha do tempo diz "Fulano verdejou 18 dias depois da chuva", espalhado entre outros acontecimentos. |
| "O pasto descansado cresceu mais que o que tem gado?" | Não existe, embora o sistema já saiba onde cada lote esteve (`lote_local`). |
| "Em que parte do pasto melhorou?" | Não dá: o satélite chega ao sistema como **um número por pasto**, não como imagem. |
| "Posso mostrar isso para alguém?" | Só falando. Não há nada para mandar no WhatsApp. |

**O que importa para a decisão:** saber para onde mudar o gado (qual pasto descansado já respondeu), quais
pastos não responderam mesmo com chuva (pisoteio, solo, capim fraco) e ganhar confiança no que o satélite diz.
Essa última importa muito: um produtor que **vê** a melhora com as datas e a chuva do lado confia mais no resto.

## 2. O que já temos (e por que dá para fazer sem tabela nova)

- `leitura` + `imagem`: um valor de verde por pasto em cada data de foto, com `valida` (80% limpa). Todas as áreas
  da fazenda saem da mesma cena, então as datas batem entre os pastos.
- `faixa_normal`: o que é normal para cada pasto naquele mês, que permite dizer "saiu de abaixo do normal para
  normal".
- `chuva_diaria` (CHIRPS e pluviômetro, `ServicoChuva`): quanto choveu entre as duas fotos, já separando a chuva que
  molha (5 mm ou mais) da garoa.
- `lote_local` ([desde, ate)): quem estava em cada pasto em cada dia, com a quantidade de animais do lote.
- `ServicoChuva.SubidaQueVerdeja = 0,05`: o limiar que o sistema já usa para dizer que um pasto "verdejou".
- Gatilho da divisão: desenho trocado apaga as leituras, então a comparação nunca mistura dois desenhos.

**Conclusão:** a fase 1 e a fase 2 são só regra no Core e tela. Nada muda no job Python, nada de pacote novo.

## 3. A proposta

### 3.1 Princípios de UX

1. **Começar pela resposta, não pelo mapa.** Uma frase no topo responde à pergunta do produtor:
   *"Em 12 dias, com 46 mm de chuva, 7 dos 10 pastos ficaram mais verdes."*
2. **Duas datas sempre visíveis**, por extenso e com a distância entre elas ("8 de novembro → 20 de novembro, 12 dias").
3. **Sempre mostrar a causa provável do lado do efeito:** a chuva entre as fotos e se o pasto tinha gado.
4. **Palavras de campo e nenhum número técnico:** "ficou bem mais verde", "ficou mais verde", "ficou parecido",
   "ficou mais seco". O valor do índice fica na área técnica.
5. **A cor nunca é o único sinal:** cada pasto tem selo com texto e seta (▲ ▼ =), e no mapa o nome vai junto.
6. **Ser honesto quando não dá para dizer:** pasto com nuvem numa das fotos aparece como "sem foto boa nesta data",
   nunca com um valor inventado. Doze dias é pouco tempo: mudança pequena é "ficou parecido", não "melhorou".
7. **Sugerir, não mandar:** "vale conferir no campo", como no resto do sistema.

### 3.2 Onde aparece (pontos de entrada)

1. **Visão geral:** quando chega foto nova, uma faixa de novidade (não é ponto de atenção, não é problema):
   *"Foto nova de 20 de novembro. Desde 8 de novembro, 7 pastos ficaram mais verdes. Ver o que mudou →"*.
   Some quando o usuário abre a comparação ou depois de 7 dias.
2. **Meus pastos:** controle segmentado acima do mapa: **[ Como está agora | O que mudou ]**. A segunda opção
   pinta o mapa pela mudança e troca os cartões pela lista de pastos ordenada pela mudança.
3. **Detalhe da área:** nova seção **"Foto a foto"**, uma linha do tempo vertical das fotos daquele pasto.

### 3.3 Tela "O que mudou" (Meus pastos, segunda opção)

Endereço: `/fazenda/{id}/pastos/mudou?de=2026-11-08&ate=2026-11-20`. Sem parâmetro, compara **a última foto boa com
a anterior**.

Esboço no celular:

```
┌──────────────────────────────────────┐
│ [ Como está agora | O QUE MUDOU ]    │
│                                      │
│ De  [ 8 de novembro ▾ ]              │
│ Até [ 20 de novembro ▾ ]  12 dias    │
│ Atalhos: Foto anterior · 1 mês atrás │
│          · Ano passado nesta época   │
├──────────────────────────────────────┤
│ Em 12 dias, com 46 mm de chuva,      │
│ 7 dos 10 pastos ficaram mais verdes. │
│ ☔ Choveu em 4 dias (o maior: 22 mm, │
│    13 de novembro)                   │
├──────────────────────────────────────┤
│        [ mapa pintado pela mudança ] │
│ Legenda: ▲▲ bem mais verde  ▲ mais   │
│ verde  = parecido  ▼ mais seco       │
│ ▨ sem foto boa                       │
│ ( 8 nov | 20 nov | Mudança )         │
├──────────────────────────────────────┤
│ Quem respondeu mais à chuva          │
│ 1. Pasto da Baixa  ▲▲ Bem mais verde │
│    Descansando há 35 dias            │
│    Estava abaixo do normal → normal  │
│    ░░░░░▓▓▓▓▓▓▓▓  (antes → depois)   │
│ 2. Piquete 3       ▲  Mais verde     │
│    Com gado: Garrotes (40 cabeças)   │
│ …                                    │
│ 9. Pasto do Curral = Ficou parecido  │
│    Com gado o tempo todo             │
├──────────────────────────────────────┤
│ Pasto descansado × pasto com gado    │
│ Os 4 pastos sem gado ficaram, em     │
│ média, mais verdes que os 5 com      │
│ gado. É o esperado: o gado come a    │
│ folha nova. Vale conferir a altura   │
│ do capim antes de mudar o lote.      │
├──────────────────────────────────────┤
│ [ Mandar no WhatsApp ]               │
└──────────────────────────────────────┘
```

Detalhes:

- **Escolha das datas:** só datas com foto boa na fazenda (ninguém escolhe um dia sem foto). Cada opção mostra
  quantos pastos têm foto boa nela ("20 de novembro, 10 de 10 pastos"). Os atalhos cobrem 90% do uso; o seletor
  livre fica para quem quiser. "Ano passado nesta época" compara a foto de hoje com a mais próxima de um ano
  atrás, que responde "estou melhor que no ano passado?".
- **Mapa:** três botões trocam o que se vê: a situação na foto de 8, na de 20 e a mudança. Assim o "antes e depois"
  funciona com o Leaflet que já existe, sem biblioteca nova de deslizar. Escala de cores divergente (marrom ← cinza
  → verde) com tokens claros e escuros; tocar no pasto abre o balão com a mudança e "Ver foto a foto".
- **Lista:** ordenada da maior melhora para a maior piora, os sem foto boa por último. Cada item tem três linhas
  fixas: **mudança** (selo), **gado no período** (descansando há N dias / com gado o tempo todo / gado saiu em
  15 de novembro / entrou em …) e **situação para a época** (antes → depois). A barra antes → depois é só visual,
  sem número.
- **Caatinga separada** num bloco próprio ("A caatinga também respondeu: brotou folha"), porque ela responde
  diferente e misturar com pasto cultivado confunde o ranking. Represas ficam de fora (já estão em Água).
- **Bloco "descansado × com gado"** só aparece se houver pelo menos 2 pastos em cada grupo com foto boa nas duas
  datas. Fala de tendência, nunca de causa garantida.
- **Mandar no WhatsApp:** gera uma imagem (mapa pintado + frase + datas + chuva) no próprio celular, aproveitando
  o `wwwroot/js/mapa-imagem.js` da tela "Mapa para enviar". Serve para o produtor e também para o consultor
  mostrar ao produtor, que foi exatamente o caso que gerou esta proposta.

### 3.4 Seção "Foto a foto" no detalhe da área

Linha do tempo vertical, da foto mais nova para a mais velha (últimos 90 dias, com "Ver mais"):

```
20 de novembro   ▲▲ Bem mais verde que na foto anterior · Normal para a época
   │  ☔ 46 mm desde 8 de novembro · Descansando
8 de novembro    ▲  Mais verde · Abaixo do normal
   │  ☔ 12 mm desde 27 de outubro · Garrotes saíram em 30 de outubro
27 de outubro    =  Parecido · Muito abaixo do normal
   │  Sem chuva · Com Garrotes (40 cabeças)
22 de outubro    ▨ Sem foto boa (nuvem)
```

Entre duas fotos fica o que aconteceu no meio (chuva, entrada e saída de gado, cerca mudada). Tocar em duas fotos
abre a comparação da fazenda com essas datas. Quando o desenho mudou, a linha do tempo começa no desenho novo e diz:
*"O desenho deste pasto mudou em 2 de novembro; as fotos começam aí."*

## 4. Regras (no Core, com teste)

Novo serviço puro `ServicoMudancaDoPasto` (mesmo padrão do `LeituraDoPastoService`): recebe as áreas, as leituras,
as faixas, a chuva, os períodos de `lote_local`, as duas datas e o "hoje" (`Relogio.Hoje`), e devolve
`ComparacaoDeFotos` (frase do resumo, uma `MudancaDaArea` por área, bloco descansado × com gado). O PageModel só
busca os dados e chama o serviço.

**Mudança de um pasto** (Δ = verde na foto final − verde na foto inicial, só com as duas leituras válidas):

| Δ | Rótulo | Selo |
|---|---|---|
| ≥ 0,15 | Ficou bem mais verde | ▲▲ |
| ≥ 0,08 | Ficou mais verde | ▲ |
| entre −0,08 e 0,08 | Ficou parecido | = |
| ≤ −0,08 | Ficou mais seco | ▼ |
| ≤ −0,15 | Ficou bem mais seco | ▼▼ |
| sem leitura válida numa das datas | Sem foto boa nesta data | ▨ |

Os limiares ficam numa classe de constantes, perto dos de `ServicoChuva`, e devem ser conferidos com a série real
da Campo Formoso antes de liberar (ver 7).

**Gado no período** (sobreposição de `lote_local` com [de, ate]): *descansando* (nenhum lote no período, com os dias
desde a última saída), *com gado o tempo todo*, *gado entrou em …*, *gado saiu em …*, ou *não sabemos* (lote com
área nula). A quantidade de animais vem do lote.

**Situação para a época** em cada data: `LeituraDoPastoService.Classificar` contra a faixa do mês de cada foto.

**Resumo:** contagens por rótulo + chuva que molhou entre as datas (`ServicoChuva.Separar`) + o maior dia de chuva.

**Descansado × com gado:** média da Δ de cada grupo, só com 2 ou mais pastos em cada um e diferença de pelo menos
0,05; se não, o bloco não aparece.

Testes (xUnit): cada faixa de Δ; leitura inválida numa das datas; pasto dividido no meio do período; lote que
entrou e saiu no período; lote com área nula; bloco descansado × com gado com e sem pastos suficientes; caatinga
fora do ranking; datas trocadas (de > ate); um exemplo real da Campo Formoso de 8 a 20 de novembro.

## 5. Engenharia

- **Página:** `Pages/Fazenda/Mudou.cshtml` (a pasta `Fazenda` já está nas convenções de filtro do `Program.cs`). O
  vaqueiro vê (não é tela de dinheiro). É só leitura, então não precisa de `envio` nem de `FiltroSoLeitura`.
- **Dados:** `RepositorioLeituras.DatasDeFotoAsync(fazendaId)` (datas com quantos pastos têm leitura válida) e a
  leitura das áreas nas duas datas (`ValidasAsync` já serve, com uma janela). Chuva e `lote_local` pelos
  repositórios que já existem. GeoJSON pelo `ST_AsGeoJSON`, como em Meus pastos.
- **Página leve:** dados embutidos em `<script type="application/json">`; um só mapa; sem chamada extra ao trocar
  entre 8 nov / 20 nov / Mudança (os três estados vêm na página).
- **Sem sinal:** o service worker guarda a última comparação aberta, para mostrar no campo.
- **Textos:** tudo em `Textos/frases.pt-BR.json` (seção nova `mudou`). Datas por extenso, área em tarefas.
- **Tema escuro:** escala divergente com tokens `--fi-*`; selo sempre com texto.
- **Área técnica:** na tela de leituras da área, a mesma comparação com Δ do NDVI/NDTI e `pct_limpa`, para conferir
  as frases.

## 6. Fases

| Fase | Entrega | Mexe em |
|---|---|---|
| **1** | Serviço `ServicoMudancaDoPasto` + testes; tela "O que mudou" com resumo, lista, mapa por mudança e atalhos; faixa de novidade na Visão geral | Core, Web |
| **2** | "Foto a foto" no detalhe da área; bloco descansado × com gado; "Mandar no WhatsApp"; "Ano passado nesta época" | Core, Web |
| **3** | **Onde, dentro do pasto, melhorou:** o job Python gera uma imagem da diferença de verde recortada na fazenda (PNG + limites) para cada foto nova; a web só sobrepõe no mapa (`imageOverlay` do Leaflet). | pipeline, armazenamento, Web |

A fase 3 responde ao "onde foi que melhorou" dentro de um pasto grande (a baixada que brotou e o alto que não).
Ela fica separada porque depende de decisões que não são só de tela: onde guardar as imagens (banco ou
armazenamento de arquivos), o tamanho delas e o formato do contrato novo com o job. A regra "a web nunca processa
imagem de satélite" continua valendo: quem calcula é o script, a web só mostra.

## 7. Riscos e cuidados

- **Doze dias é pouco.** Nuvem fina e o ângulo do sol mexem no verde. Conferido na série real da Campo Formoso
  (`serie_cenas.csv`, 2018 a 8/11/2026, fotos 80% limpas): entre duas fotos seguidas na seca, o verde da área aberta
  varia 0,05 ou mais em 36% das vezes sem chuva (de 11 para 14/10/2026 caiu de 0,215 para 0,167 em três dias); na
  caatinga, em metade das vezes. A resposta de verdade à chuva sobe de 0,17 a 0,45. Por isso os limiares ficaram em
  0,08 e 0,15, e a caatinga fica fora do ranking (teste `SerieReal_...` em `MudancaDoPastoTestes`).
- **Pasto com gado verdejar menos não é problema.** A frase precisa dizer isso, senão o produtor lê o ranking como
  nota do pasto.
- **O satélite vê o verde de cima, não a altura do capim.** O rodapé da tela lembra isso e leva ao "Isso bate?"
  e à medida do capim, que já existem.
- **A faixa de novidade não pode virar ruído:** uma por foto nova e só quando há pelo menos um pasto com foto boa
  nas duas datas.

## 8. Como saber se deu certo

- Quantas vezes "O que mudou" é aberto nos 7 dias depois de cada foto nova.
- Quantos "Mandar no WhatsApp".
- "Isso bate?" feito a partir da comparação (o produtor confere no campo o que viu na tela).
- Pergunta direta ao Cássio depois da primeira foto: *"Deu para ver onde o pasto melhorou?"*

## 9. Para decidir com o responsável

1. Os nomes: "O que mudou" no controle de Meus pastos e "Foto a foto" no detalhe da área.
2. Os limiares (0,05 e 0,10) depois da conferência com a série real.
3. Se a faixa de novidade na Visão geral também vai para quem é da equipe (gerente e vaqueiro).
4. A fase 3: onde guardar as imagens de diferença e se vale o custo para a primeira fazenda.

## 10. Notificações (feito junto com a fase 1)

Sino no topo com o número de não lidas e a página `/notificacoes` (novas primeiro, "Marcar todas como vistas"). Tocar
abre a tela que explica e marca como lida. Quem recebe: o dono e a equipe da fazenda (gerente e vaqueiro), cada um com o
seu "lida". O administrador e o suporte só recebem as das fazendas de que são donos.

| Notificação | Quando | Leva a |
|---|---|---|
| Foto nova do satélite | Última foto boa até 15 dias atrás, comparada com a anterior | O que mudou |
| Pasto descansado ficou mais verde | Pasto sem gado no período que ficou mais verde | O que mudou |
| Pasto que não respondeu à chuva | 20 mm ou mais entre as fotos e o pasto parecido ou mais seco, enquanto outros responderam | O que mudou |
| Chuva forte | Dia de 20 mm ou mais nos últimos 10 dias | Chuva |

Geradas de hora em hora (`GeradorDeNotificacoes`), na rodada de 15 minutos que refaz a faixa normal das fazendas que
ganharam foto do job do satélite (`RecalculoDaFaixaNormal`) e logo depois da importação do resultado do script; a chave única
por fazenda (`foto:2026-11-20`) impede repetir. Na Visão geral, a foto nova ainda não aberta aparece como faixa de
novidade por 7 dias.

**Próximo passo: aviso no celular com o app fechado (Web Push).** A preferência "Notificações" de Minha conta já existe.
Falta guardar a inscrição de cada aparelho e enviar sem pacote novo: um push sem conteúdo, assinado com uma chave VAPID
(ECDSA, que o .NET já tem), e o `sw.js` busca a última notificação para mostrar. Precisa que o responsável crie a chave
e a guarde numa variável de ambiente no Render (nunca no `appsettings`).

## 11. Mapa sem etiquetas sobrepostas e número fixo de cada pasto

Com os pastos pequenos e vizinhos da fazenda real, as etiquetas (nome e situação) se cobriam no celular. Agora:

- **Número fixo por pasto** (`area.numero`, migration 0044): é o que vai no mapa, em "Meus pastos" e em "O que mudou",
  e ao lado do nome em cada cartão. Não muda com a ordem da lista nem com a foto nova. Pasto novo recebe o menor número
  livre; ao dividir, a primeira parte fica com o número da área dividida; ao juntar, o pasto novo fica com o menor dos
  dois; desfazer a divisão devolve o número. Represa não tem número.
- No mapa, só o marcador curto ("3 ▲▲" em "O que mudou", "3" em "Meus pastos"); o nome e a situação vão no balão do
  toque e no cartão.
- Etiqueta nunca em cima de etiqueta: fica a do pasto que vem primeiro na lista, a outra some até aproximar, com o aviso
  "Aproxime para ver todos".
- Em "O que mudou", a legenda saiu de dentro do mapa. Os mapas enquadram os pastos (não o contorno inteiro da fazenda)
  e deixam livre a coluna dos botões.

