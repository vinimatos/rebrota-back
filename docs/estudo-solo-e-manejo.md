# Estudo: o solo de cada pasto e o manejo

Pesquisa de dezembro de 2026. **Nada aqui está no app ainda.** Partiu da conversa do responsável com um técnico
agrícola: no Nordeste "cada solo é um solo", uns lugares são puro cascalho e outros são barro, então o manejo do pasto
não pode ser igual para todos.

## Resposta curta

1. **O técnico está certo, e vai além da fazenda: o solo muda de um pasto para o outro.** O dado tem de ser do pasto,
   não da fazenda nem do município.
2. **Mapa sozinho não resolve.** O oficial (IBGE) é grosso demais para um pasto. O do MapBiomas é fino (30 m), mas é
   estimativa de modelo e erra mais na Caatinga. Mapa serve para sugerir; quem confirma é o produtor, o técnico ou o
   laboratório.
3. **O app já acerta uma parte:** "Quando mudar o lote" e a vedação comparam o pasto com o histórico dele mesmo. O
   problema está nas regras que usam um número único ou comparam um pasto com o outro.
4. **Não achamos na Embrapa uma tabela de lotação ou de dias de descanso por tipo de solo do semiárido.** Não dá para
   inventar esses números: é a pergunta principal para o técnico.

## O que varia

Área de cada solo no semiárido (Jacomine, 1996, em Embrapa 2010 e 2022) e o que a Embrapa diz dele. A última coluna é
**leitura nossa**, para o técnico confirmar.

| Solo | Área | O que a Embrapa descreve | O que pode mudar no manejo (a confirmar) |
|---|---|---|---|
| Latossolo | 21% | Relevo plano ou suave. O argiloso compacta mais fácil; o de textura média é mais pobre e a água infiltra rápido | O mais tolerante; no arenoso, cuidar para não deixar o chão descoberto |
| Neossolo Litólico | 19,2% | Raso, normalmente pedregoso, com cascalho, muito sujeito à erosão | Guarda pouca água: responde à chuva e seca depressa. Menos gado, nunca rapar |
| Argissolo | 14,7% | Areia em cima e barro embaixo; com superfície arenosa, pouca água para a planta; erosão | Depende da espessura da camada de areia |
| Luvissolo | 13,3% | Raso a pouco profundo, pedra na superfície, crosta, muito duro seco, muito sujeito à erosão mesmo em terreno suave. Fértil | Bom de comida na chuva, mas frágil: manter o chão coberto |
| Planossolo | 10,5% | Drena mal: encharca na chuva e fica duríssimo na seca. Pode ter sódio | Evitar gado com a terra encharcada; escolher capim que aguente |
| Neossolo Quartzarênico | 9,3% | Areia quase pura, pobre, muito sujeito à erosão | Pouca comida por área; descanso maior |
| Vertissolo | 1,3% | 30% ou mais de argila, racha na seca, pegajoso quando molhado, água entra devagar. Fértil | Evitar gado com a terra molhada |

"Cascalho" aparece em mais de um solo (Litólico, Luvissolo, Argissolo), e "barro" também (Vertissolo, Planossolo,
Luvissolo). O nome científico não ajuda o produtor. O que muda o manejo são quatro coisas que ele sabe responder:
**areia ou barro, quanta pedra, se é raso e se empoça água.**

## A prova: 30 km em volta de seis cidades

Consulta ao mapa de solos do IBGE (1:250.000), num quadrado de cerca de 30 km de lado em volta da sede:

| Cidade | Manchas de solo | Com mais de um solo na mesma mancha | Maior mancha |
|---|---|---|---|
| Ipirá (BA) | 11 | 9 | 1.434 km² |
| Euclides da Cunha (BA) | 34 | 30 | 529 km² |
| Petrolina (PE) | 26 | 24 | 1.027 km² |
| Venturosa (PE) | 18 | 18 | 697 km² |
| Quixadá (CE) | 22 | 20 | 1.460 km² |
| Patos (PB) | 22 | 16 | 2.672 km² |

Das 133 manchas, 117 (88%) juntam dois ou mais solos, e o mapa não diz onde fica cada um. Exemplo: a mancha de Venturosa é
Planossolo (encharca) com Neossolo Litólico pedregoso (seca rápido) e afloramento de rocha. São manejos opostos dentro
da mesma cor do mapa.

## De onde pode vir o dado

| Fonte | O que dá | Limite | Uso |
|---|---|---|---|
| **Produtor** | Areia ou barro, pedra, raso, empoça | Opinião; precisa de pergunta simples e desenho | **Principal** |
| **Laboratório** (análise de solo) | Areia, argila, pH, fósforo | Custa e demora; a análise comum não diz a profundidade | Vale mais que tudo, quando existe |
| **MapBiomas Solo, Coleção 3** | Argila, silte e areia a cada 10 cm até 1 m; profundidade até a camada com mais de 50% e de 90% de pedra; 30 m | Beta. Na Caatinga, o erro típico (RMSE) é de 14,5 pontos percentuais na areia e 11,5 na argila, e o modelo explica só 53% da variação da argila. O erro da pedra não é publicado por bioma | Sugerir a resposta, nunca decidir |
| **PronaSolos / Embrapa** (90 m) | Areia, argila, carbono, pH, salinidade; água disponível; sódio | Também é modelo; serviço de terceiros | Conferir e avisar de sal e sódio |
| **IBGE 1:250.000** | Classe do solo e os que vêm junto | Grosso demais para um pasto | Contexto para o técnico |

O MapBiomas é CC-BY, aberto também para uso comercial. O `servico_recortes.py` já recorta cobertura e pastagem do
MapBiomas pelo contorno; o solo entraria do mesmo jeito. Falta exportar o arquivo e testar em fazenda conhecida.

## Onde o app trata todo solo igual hoje

| Regra | Hoje | Risco |
|---|---|---|
| Aviso "não respondeu à chuva" (`ServicoMudancaDoPasto.Notificacoes`) | Com 20 mm ou mais, aponta o pasto que não ficou mais verde **enquanto os outros ficaram** | Aviso falso: pasto de cascalho ao lado de baixada responde diferente por natureza |
| Comparação de pastos com gado e em descanso (`ServicoMudancaDoPasto`) | Compara a média dos dois grupos | A diferença pode ser o solo, e não o descanso (a frase já avisa em um dos casos) |
| Quanto do capim o gado pode comer (`fator_uso_*`) | 45% pasto, 50% piquete, 60% caatinga, para todos | Pode ser demais em solo raso ou com erosão |
| Capim pela altura (`capim_altura_*`) | 111 kg/ha por cm, de braquiária no Cerrado | Já é provisório. O solo ralo entra em parte pela pergunta da cobertura |
| Vedação | Referência única de 40 a 80 dias | Solo que seca rápido para de crescer antes |
| Gado no pasto depois de chuva forte | Não há aviso | Falta justamente no barro que encharca |

**Já respeitam o solo**, porque usam o histórico do próprio pasto: "Quando mudar o lote", a comida na vedação e "pasto
mais fraco a cada ano". A calibração pelos cortes usa uma reta por fazenda: com solos muito diferentes, convém conferir.

## Capim por solo (o que tem fonte)

Aprofundado, com chuva, adubo e gado de corte, em [estudo-capim-por-solo.md](estudo-capim-por-solo.md).

- **Buffel:** melhor em solo leve e profundo; vai bem no argiloso só se drenar; não aguenta encharcamento (Embrapa).
- **Andropógon:** rústico, para solo ácido e pobre (Embrapa; SENAR).
- **Humidícola:** a mais usada em baixada úmida; o **marandu** aguenta mal o encharcamento (Embrapa Amazônia Oriental). São
  dados de região chuvosa: confirmar se a humidícola serve na seca do sertão.
- **Sem fonte por solo:** gramão. Corrente, massai e palma estão no outro estudo. O capim de cada
  pasto passou a ser perguntado junto com a terra, porque os dois andam juntos.

## O exame de solo, pedido ao proprietário

Ideia do responsável: pedir que o dono faça o exame de solo e informe o resultado no app. Vale a pena, com três cuidados.

**1. Convidar, não obrigar.** O exame custa, demora e pede coleta bem feita. Quem não tem usa o app igual, com as
perguntas do pasto. O app diz o que melhora com o exame.

**2. O exame comum não responde tudo.** O laudo de fertilidade fala de acidez, fósforo, potássio e outros. A areia e a
argila vêm na **granulometria (textura)**, que é para pedir junto. E o laboratório mede a terra fina, peneirada a 2 mm:
**a pedra fica de fora**. O solo raso e a água que empoça também não aparecem. O exame completa as perguntas do pasto,
não as substitui.

| Pergunta | Produtor | Exame |
|---|---|---|
| Areia ou barro | Estimativa | **Vale mais** (com a granulometria) |
| Pedra, raso, empoça água | **Só ele diz** | Não mostra |
| Acidez, fósforo, potássio | Não sabe | **Só ele diz** |

**3. Um exame por tipo de terra, não um por fazenda.** A Embrapa manda separar a área em partes parecidas (cor, areia ou
barro, baixada ou alto, uso) e misturar as amostras só dentro de cada parte. Misturar cascalho com baixada dá uma média
que não existe em lugar nenhum. A resposta do solo de cada pasto já diz ao app quantos exames bastam: pastos de terra
parecida podem dividir o mesmo. A Embrapa fala em cerca de 10 ha (perto de 23 tarefas) por amostra, o que fica caro em
fazenda grande de sequeiro: começar por um exame em cada tipo de terra e deixar o técnico dizer onde vale fazer mais.

Como coletar (Embrapa; o app pode mostrar isto como passo a passo):

- de 15 a 20 pontos em zigue-zague em cada parte, misturados num balde limpo; mandar de 300 a 500 g;
- fundura de 0 a 20 cm; para formar pasto novo, também de 20 a 40 cm (SENAR);
- longe de cupim, formigueiro, curral e trilha do gado;
- no pasto, de dois a três meses antes do auge do capim; evitar a seca forte e o período de muita chuva;
- repetir em alguns anos (as guias falam em 1 a 4, conforme o uso). A areia e a argila quase não mudam; a fertilidade sim.

O preço não foi confirmado: não achamos tabela atual de laboratório da Bahia ou de Pernambuco. Perguntar ao técnico.

**No app:** "Exame de solo" com a data, os pastos em que vale, a foto ou o PDF do laudo e poucos números (areia, argila,
pH, fósforo, potássio, alumínio, saturação por bases). Todos opcionais e com a unidade do laudo, que muda de um
laboratório para outro. O laudo serve também para o crédito, que já pede a "Análise de solo" (`credito.documentos`).
O app não receita calcário nem adubo: mostra o resultado e manda conversar com o técnico.

## Um modelo por fazenda?

A **conta** é a mesma para todos; os **números** é que são de cada pasto. O app usa o melhor que tiver, nesta ordem, e
sempre diz de onde veio:

1. o que o próprio pasto já mostrou (histórico do satélite, saídas do gado, cortes de capim);
2. o exame de solo e o que o técnico ajustou;
3. o que o produtor respondeu sobre a terra;
4. a sugestão do mapa;
5. o número geral da Embrapa.

Uma fazenda nova começa no fim da lista e sobe com o uso. Assim ninguém fica sem resposta por falta de exame, e uma
regra corrigida vale para todos.

## Proposta, em etapas

**Situação (dezembro de 2026):** as etapas 1 e 2 estão no app ("A terra dos pastos", migration 0120). As respostas e o
exame ficam guardados e aparecem na tela do pasto, e **nenhuma conta usa isso ainda** (só a orientação de capim, em [estudo-capim-por-solo.md](estudo-capim-por-solo.md)). Pasto dividido ou juntado depois da
resposta começa sem resposta: a terra das partes pode ser diferente. As etapas 3 a 6 não começaram.

1. **Perguntar o solo de cada pasto** (opcional, com "não sei"): areia, misturado ou barro; pouca, média ou muita pedra;
   empoça água depois da chuva?; é raso (a enxada bate na pedra)? E qual é o capim. Guardar quem respondeu e quando.
   Um pasto pode ter mais de um solo: aceitar "tem partes diferentes".
2. **Receber o exame de solo** de quem tem ou quiser fazer, preso aos pastos em que ele vale.
3. **Corrigir o que hoje pode enganar, sem número novo:** o aviso "não respondeu à chuva" só compara pastos de solo
   parecido, e a comparação de grupos diz quando os solos são diferentes.
4. **Conselhos por solo**, só texto e com fonte: não deixar o gado na baixada encharcada; não rapar o raso com pedra.
5. **Sugestão pelo mapa**, depois de testar o MapBiomas em pastos que o técnico conheça.
6. **Números por solo** (quanto o gado pode comer, descanso, vedação) só com o técnico ou com os dados do próprio app.
   Entram como parâmetro com fonte e marcados como provisórios, como os outros.

## Perguntas para o técnico

1. As quatro perguntas (areia ou barro, pedra, raso, empoça) bastam para separar os manejos? O que falta?
2. Como o produtor chama cada terra na região (cascalho, barro, massapê, tabuleiro, arisco, baixada)?
3. No cascalho e no barro, quanto muda: o gado por tarefa, os dias de descanso e a altura em que o gado deve sair?
4. Depois de uma chuva forte, quantos dias tirar o gado do barro? Isso é prático na seca?
5. Que capim indica para cada terra, e qual nunca planta?
6. Quanto tempo depois da chuva o cascalho fica verde, e quanto tempo o verde dura, comparado com o barro?
7. Pode mostrar 5 a 10 pastos de solo bem diferente, para testarmos o mapa e o satélite neles?
8. Que laboratório a região usa, quanto custa a análise com granulometria e quanto demora?
9. Com o laudo na mão, que números mudam o manejo do pasto, e a partir de que valor?

## Fontes

- Cunha et al., *Principais solos do semiárido tropical brasileiro*, Embrapa Semiárido, 2010:
  <https://www.alice.cnptia.embrapa.br/alice/bitstream/doc/861913/1/CAPITULO02TONYfinal.pdf>
- *Solos do Semiárido*, Embrapa, 2022:
  <https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/1150137/1/Solos-do-Semiarido-2022.pdf>
- *Capim-búfel*, Embrapa Semiárido:
  <https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/155510/1/Capim-bufel..pdf>
- *Capim-buffel: aspectos fitotécnicos*, Documentos 313, Embrapa Semiárido, 2023:
  <https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/1158244/1/Capim-buffel-Aspectos-fitotecnicos-Forrageira.pdf>
- *Cartilha Forrageiras para o Semiárido*, SENAR/CNA:
  <https://cnabrasil.org.br/storage/arquivos/imagens/Senar-NA_Cartilha-Forrageiras-para-Semiarido.pdf>
- *A escolha da forrageira para a formação de pastagens*, 2011 (acervo da Embrapa):
  <https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/897400/1/AescolhadaforrageiraparaaformacaodepastagensPortalDiadeCampo.pdf>
- *Opções forrageiras para áreas sujeitas a encharcamento*, Documentos 239, Embrapa Amazônia Oriental:
  <https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/664313/1/Doc239.pdf>
- Coleta do solo para o exame, Embrapa: *Amostragem do solo*, 2020
  <https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/1127235/1/LV-RecomendacaoSolo-2020-49-56.pdf>;
  *Análise de solos*, Comunicado Técnico 79, 2009 <https://www.infoteca.cnptia.embrapa.br/bitstream/doc/807342/1/COT79.pdf>;
  guia de coleta <https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/1031051/1/ColetaSolo.pdf>;
  *Análise granulométrica* <https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/1087262/1/Pt1Cap10Analisegranulometrica.pdf>
- MapBiomas Solo, Coleção 3 (beta), método, erros por bioma (Tabela 9) e licença:
  <https://brasil.mapbiomas.org/wp-content/uploads/sites/4/2026/05/ATBD-MapBiomas-Soil-Collection-30.pdf>
- Serviços do PronaSolos (IBGE 1:250.000, atributos em 90 m, água disponível, sódio):
  <https://geoportal.sgb.gov.br/server/rest/services/pronasolos>

Não aberto: *Manejo pastoril sustentável da caatinga* (Araújo Filho, 2013); o site da biblioteca falhou no certificado.
É o livro com mais chance de ter a lotação por ambiente da caatinga: vale pedir ao técnico ou conseguir o PDF.
