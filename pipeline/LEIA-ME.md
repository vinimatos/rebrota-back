# Teste: histórico de vegetação da Fazenda Campo Formoso

Script que lê o KML da fazenda, busca todas as imagens Sentinel-2 desde 2018 no
catálogo público Earth Search (AWS, sem cadastro) e compara o ano atual com os
anos anteriores, separando **caatinga** e **área aberta**.

## Rodar

```bash
python -m venv .venv && source .venv/bin/activate      # Windows: .venv\Scripts\activate
pip install -r requirements.txt

# confere as zonas (não baixa nada)
python analisar_fazenda.py campo_formoso_areas_2026-11-18.kml --so-zonas

# série completa
python analisar_fazenda.py campo_formoso_areas_2026-11-18.kml --inicio 2018-01-01 --saida resultado
```

**Qual KML usar.** O do dia a dia é o **KML das áreas**, baixado na área técnica, na página da fazenda
("Baixar KML das áreas", em *Resultado do script*). Ele leva o contorno e as áreas como estão no sistema,
inclusive as que o produtor dividiu no mapa, cada uma com a zona que o sistema espera (`area_aberta_1`,
`teste_cino_123`, `caatinga`...). Baixe de novo depois de cada divisão aprovada e rode desde 2018: a parte
nova recebe o histórico inteiro. O KML original da fazenda (`FazCampoFormoso.kml`) continua funcionando, com
as zonas antigas (`fazenda`, `caatinga`, `area_aberta`), mas não conhece as divisões.

O script lê só o recorte da fazenda em cada imagem (não baixa a cena inteira).
Com cerca de 600 cenas, leva de 15 a 40 minutos, dependendo da internet.
Para um teste rápido: `--inicio 2025-01-01`.

**Se a internet cair no meio.** Cena que falha é tentada de novo no fim, até três rodadas, com pausa e menos
conexões. Se ainda sobrar cena com erro, o script avisa no final (`ATENÇÃO: ... cenas não foram lidas`), grava a
lista em `resultado/erros_cenas.csv` e sai com código 2. **Não envie esse resultado:** rode o mesmo comando de
novo. Com a mesma `--saida`, as cenas já lidas são reaproveitadas (o `resultado/zonas_calculo.json` guarda o
desenho das zonas) e só as que faltam são baixadas. Se alguma zona mudou de desenho, ele calcula tudo de novo
sozinho; `--refazer` força isso. A linha `Datas úteis por ano` mostra se algum ano ficou vazio.

Algumas cenas reprocessadas pela ESA (`..._1_L2A`) só existem no armazenamento pago da AWS. O script as pula
logo no início (`cenas puladas: só existem no armazenamento pago`) e diz se outra versão do mesmo dia entra no
lugar; isso não conta como erro. Na Campo Formoso é só a de 5 de novembro de 2018, que tem a versão `_0`.

## Landsat 8 e 9 (`--landsat`)

Com `--landsat`, o script junta ao Sentinel-2 o Landsat 8 e 9 (USGS/NASA, pixel de 30 m, desde abril de 2013),
lido de graça e sem cadastro no catálogo do Planetary Computer (Microsoft). O Landsat traz mais datas por mês e
os anos de 2013 a 2017, que o Sentinel-2 não tem (e que incluem a seca longa do semiárido).

```bash
python analisar_fazenda.py campo_formoso_areas_2026-11-18.kml --inicio 2013-01-01 --landsat --saida resultado
```

- **O Landsat é posto na escala do Sentinel-2 antes de ir para o sistema.** Para o mesmo pasto, nos mesmos dias,
  o Landsat sai com NDVI e NDTI mais altos. O ajuste é medido na própria fazenda: nos dias em que os dois
  satélites passaram com até 3 dias de diferença, os dois com 80% ou mais da área limpa, uma reta por índice
  (`harmonizar.py`). Precisa de pelo menos 15 pares; com menos, o Landsat fica fora da série, com aviso. Rode
  com `--inicio` cobrindo 2018 em diante, quando os dois satélites existem. O Sentinel-2 nunca muda.
- No mesmo dia, o Sentinel-2 vem antes do Landsat (pixel menor), a mesma regra do sistema.
- O pixel de 30 m só conta se cabe inteiro na área (meio pixel de recuo da borda). Área com menos de 10 pixels
  inteiros (0,9 ha, cerca de 2 tarefas) fica sem leitura Landsat; continua com a do Sentinel-2.
- Nuvem e sombra saem pela banda QA_PIXEL (pixel limpo, sem nuvem, sombra, cirro, neve nem água). Só cenas
  Tier 1.
- O acesso precisa de `planetarycomputer.microsoft.com` e `landsateuwest.blob.core.windows.net`. O link de cada
  arquivo vale alguns minutos: o script pede outro sozinho.
- **O Landsat 5 e 7 (1984 a 2013) ficaram de fora.** Desde 2003 o Landsat 7 tem listras sem dado, e a área não
  chega a 80% limpa nem em dia sem nuvem. Além disso, o sensor deles não fica na escala do Landsat 8, e não houve
  dias suficientes com o Sentinel-2 junto para medir o ajuste (detalhes em `landsat.py`).

Medido na Campo Formoso (dezembro de 2026, Landsat 8 e 9 de 2013 a 2026):

| | Só Sentinel-2 | Sentinel-2 + Landsat |
| --- | --- | --- |
| Datas úteis na Área aberta | 123 | 166 |
| Meses com leitura na Área aberta | 74 (desde 2017) | 98 (desde 2013) |
| Anos por mês na faixa normal (o mês com menos) | 3 | 5 |
| Meses de chuva (nov. a abr.) com leitura, 2018 em diante | 32 | 39 |

O ajuste: NDVI do Sentinel-2 = −0,116 + 1,087 × NDVI do Landsat (23 pares) e NDTI = −0,048 + 1,016 × NDTI
(26 pares). Sem ajuste, o Landsat saía 0,077 de NDVI e 0,039 de NDTI acima do Sentinel-2, mais que os limiares do
ritmo do pasto (0,02 e 0,03 em 45 dias). Conferindo cada data com a reta feita sem ela, a diferença típica cai
para 0,015 no NDVI e 0,017 no NDTI. A reta e o gráfico dos pares saem em `ajuste_sensores.csv` e
`comparacao_sensores.png`: confira antes de enviar.

A pasta de uma rodada sem `--landsat` pode ser reaproveitada: as cenas do Sentinel-2 já lidas não são baixadas de
novo. Os valores de cada satélite antes do ajuste ficam em `cenas_brutas.csv`, que é de onde a próxima rodada
reaproveita; o `serie_cenas.csv` é o que vai para o sistema.

## Job diário no servidor (`job_satelite.py`)

No servidor não há KML nem arquivo: o `job_satelite.py` lê as áreas no banco, busca as cenas Sentinel-2 e Landsat 8
e 9 que faltam e grava `imagem` e `leitura` direto (o mesmo cálculo deste script). Área sem nada lido (nova, ou de desenho trocado)
recebe o histórico desde 2018 na primeira rodada; depois, só as cenas desde `area.satelite_lido_ate`. A aplicação
recalcula a faixa normal das áreas que ganharam leitura.

O job também grava cada passagem do satélite sobre a fazenda (`passagem_satelite`), com nuvem ou sem: a busca traz as
cenas com qualquer nuvem, lê só as com até 60% de nuvem na cena inteira e anota as outras sem ler. Cena com erro não
conta como passagem (ela volta na próxima rodada). Com isso a tela "Meus pastos" explica a foto antiga na época de
chuva: ao lado de "Foto do satélite: 8 dez · há 8 dias" aparece "Nublado em 10 e 13 dez". Hoje há três Sentinel-2 (2A, 2B e 2C), cada um a cada 10 dias, sempre na mesma órbita sobre a Campo Formoso
(tile 24LUP): as passagens vêm a cada 2, 3 e 5 dias (em dezembro de 2026: 3, 8, 10, 13, 18, 20, 23). É dessa repetição
que a tela tira "Próxima passagem: 18 dez" (cada passagem dos últimos 30 dias volta 10 dias depois; vale a mais próxima). No Render é o cron `rebrota-job-satelite` (de hora em hora:
atende o "Processar agora" da fila e roda o agendado uma vez por dia, a partir das 4h da Bahia).

```bash
pip install -r requirements-job.txt
export ConnectionStrings__Rebrota='postgresql://...'   # a mesma conexão da aplicação
python job_satelite.py --agora                               # roda já (a primeira vez lê desde 2018)
python job_satelite.py --agora --fazenda <id>                # só uma fazenda
python -m pytest test_job_satelite.py
```

**Landsat no job.** O job lê também o Landsat 8 e 9 (Planetary Computer, de graça e sem cadastro), com as mesmas
regras do `--landsat` (pixel de 30 m inteiro dentro da área, QA_PIXEL, só Tier 1). Antes de gravar, põe o Landsat na
escala do Sentinel-2 com a reta da fazenda (`ajuste_satelite`):

- Fazenda sem reta: na primeira rodada o job lê o Landsat desde 2018, mede a reta contra as leituras do Sentinel-2
  do banco (a mesma conta do `harmonizar.py`, 15 pares ou mais), grava a reta e as leituras. Leva mais tempo só essa
  vez (centenas de cenas). Leitura que já veio pelo arquivo do script não é trocada.
- Com menos de 15 pares (áreas pequenas demais para o pixel de 30 m), o Landsat fica de fora, com o motivo no resumo
  do processamento, e o job tenta medir de novo depois de um mês.
- Com a reta, as rodadas seguintes leem só as cenas novas e aplicam a reta guardada. Para medir de novo (desenho
  muito mudado, reta suspeita): `DELETE FROM ajuste_satelite WHERE fazenda_id = '...'`.
- Se o catálogo do Landsat não responde, o Sentinel-2 é gravado e o "lido até" não anda: o Landsat daqueles dias vem
  na próxima rodada.

O Landsat passa a cada 8 dias somando o 8 e o 9, em outra hora e outro dia que o Sentinel-2: na época de chuva, a
nuvem que cobriu um pode não estar lá na passagem do outro. O `--landsat` daqui continua valendo para os anos de
2013 a 2017 (o job começa em 2018) e para estudar uma fazenda antes de cadastrar.

## Enviar o resultado para o sistema

Enquanto o script roda nesta máquina, o resultado vai para o sistema por arquivo: na área técnica, abra
a fazenda e use **Resultado do script (CSV)** com o `resultado/serie_cenas.csv` e o
`resultado/serie_mensal.csv` (os dois de uma vez). As leituras vêm do `serie_cenas.csv`; o mensal serve para
o sistema conferir se chega nas mesmas medianas. O sistema grava as leituras das áreas com o mesmo nome
das zonas (`area_aberta` → Área aberta, `caatinga` → Caatinga, `area_aberta_1` → Área aberta 1), recalcula a faixa normal e registra o
envio em Processamentos. Pode mandar os arquivos inteiros de novo a cada rodada: nada é duplicado.

No mesmo dia pode haver duas versões da mesma cena (`..._0_L2A` e `..._1_L2A`) com a mesma área limpa.
O script fica com a de menor id, a mesma regra do sistema (antes a escolha era ao acaso).

## Chuva (CHIRPS)

O `chuva_chirps.py` busca a chuva diária da fazenda no CHIRPS 3.0 (UCSB), lendo só o pixel da fazenda
em cada arquivo do dia. É com ela que o sistema aprende quanta chuva faz cada área verdejar e cruza com
a previsão do tempo ("O que pode vir").

```bash
python chuva_chirps.py FazCampoFormoso.kml --inicio 2018-01-01 --saida resultado
```

- A primeira rodada desde 2018 é longa: o servidor da UCSB limita os pedidos (o script espera e tenta de
  novo sozinho). As próximas leem o `resultado/serie_chuva.csv` e buscam só os dias que faltam.
- O CHIRPS final sai com algumas semanas de atraso: os dias recentes chegam nas próximas rodadas.
- `--versao sat` (padrão) usa o satélite para distribuir a chuva no dia, melhor para trovoada isolada;
  `--versao rnl` usa a reanálise ERA5.
- Envie o `serie_chuva.csv` em **Resultado do script**, junto com os outros CSV ou sozinho.

- O pixel do CHIRPS tem cerca de 5 km e soma muita garoa (dias com menos de 5 mm). No sistema, a tela
  mostra primeiro a chuva que molhou o chão (dias de 5 mm ou mais) e a garoa à parte; no mês em que o
  produtor lança o pluviômetro, vale só o pluviômetro. A área técnica mostra, mês a mês, de onde veio o número.
- O servidor do CHIRPS segura pedidos em paralelo: para baixar anos de uma vez, `--workers 1` foi mais rápido que o
  padrão (dez anos da Campo Formoso em cerca de duas horas). Os dias recusados são tentados de novo no fim; o que ainda
  faltar vem rodando o mesmo comando outra vez.

## Estudo do radar (`estudo_radar.py`, só estudo)

Cruza o radar do Sentinel-1 (enxerga através da nuvem) com o verde das fotos boas e com a chuva, numa fazenda. Não
entra no sistema nem no job. Resultado e conclusão em `docs/estudo-radar.md`.

```bash
python estudo_radar.py ler FazCampoFormoso.kml --inicio 2017-01-01 --saida estudo   # radar_cenas.csv
python estudo_radar.py analisar --saida estudo   # com serie_cenas.csv (analisar_fazenda --landsat) e serie_chuva.csv
```

## Água das represas

O `agua_represas.py` mede o espelho d'água das represas em cada cena sem nuvem (água = MNDWI > 0, que
separa água, inclusive barrenta, de solo e vegetação).

```bash
python agua_represas.py FazCampoFormoso.kml --inicio 2018-01-01 --saida resultado
python agua_represas.py FazCampoFormoso.kml --margem 1500   # só se o gado bebe fora da fazenda: procura até 1,5 km fora do desenho
```

- Na primeira rodada ele **acha as represas**: onde houve água em pelo menos 25% das fotos limpas (água
  que fica, não chão molhado), com o tamanho de quando ela enche. Manchas menores que 500 m² ficam de fora.
  O resultado vai para `represas.csv`; as próximas rodadas reaproveitam o arquivo (os nomes não mudam).
  Use `--detectar` para achar de novo.
- Polígonos do KML com "represa", "açude", "aguada", "barreiro", "barragem", "lagoa" ou "tanque" no nome
  entram também: é o caminho para a represa pequena ou coberta de mato, que o satélite não acha sozinho.
  O sistema faz o mesmo ao importar o KML (esses polígonos viram áreas do tipo represa).
- `--margem`: só para quando o gado bebe numa aguada vizinha, fora do desenho da fazenda. O que for achado fora
  da cerca sai como `represa_fora_1`, `represa_fora_2`... (o script avisa a distância) e o sistema importa
  **desativado**: ative na lista de áreas da fazenda só se o gado bebe lá. Sem o gado beber fora, rode sem `--margem`.
- Como no `analisar_fazenda.py`, as cenas que só existem no armazenamento pago da AWS são puladas no início e não
  contam como erro.
- O pixel tem 10 m: represa com menos de 0,2 ha cheia varia de uma foto para outra (o sistema usa a
  mediana das últimas fotos e avisa na tela).
- Envie `represas.csv` e `serie_agua.csv` em **Resultado do script**, juntos ou com os outros CSV. O
  sistema estima até quando a água dura se não chover, com a profundidade que o produtor informa e os
  lotes marcados como bebendo em cada represa.

Teste na Campo Formoso (2018 a 2026): dentro do desenho não há espelho d'água visível a 10 m (a mancha escura
no meio da Área aberta, no mapa, é sombra de nuvem na foto de fundo). Com `--margem 1500`, ele acha um açude
vizinho de cerca de 0,3 ha a uns 1,2 km ao norte da cerca, que enche entre abril e julho e seca entre outubro
e janeiro: é o `represa_fora_1`. Se a fazenda tem aguada que o satélite não vê, desenhe no KML com "represa" ou
"açude" no nome.

## Modelos de previsão (base de ML)

O `ml_base.py` é a base comum dos modelos que preveem o pasto: lê o `serie_cenas.csv`, faz o teste no passado
(o modelo só vê as fotos até cada data base e a previsão é conferida com a foto que veio depois) e grava os dois
arquivos que a área técnica importa em **Resultado do script**, junto com os outros ou sozinhos:

| Arquivo | Conteúdo |
| --- | --- |
| `previsoes.csv` | `modelo,alvo,zona,data_base,horizonte_dias,p10,p50,p90`: a faixa do índice (ndvi ou ndti) daqui a N dias |
| `avaliacao_modelo.csv` | `modelo,alvo,zona,horizonte_dias,testes,erro_modelo,erro_referencia,cobertura,inicio,fim`: o teste no passado |

O produtor só vê a previsão que passa no **portão 1**: pelo menos 20 testes, erro do modelo até 95% do erro da
referência (a mediana das medianas do mesmo mês nos anos anteriores) e faixa p10–p90 que acerta entre 70% e 90% das
vezes. A área técnica mostra o resultado de cada modelo, área, alvo e prazo. O terminal mostra o mesmo antes de enviar.

```bash
python ml_base.py resultado/serie_cenas.csv --saida resultado     # teste de fumaça: modelo de referência
```

Rodado direto, ele usa o modelo de referência (`referencia_v1`), que erra igual à referência e por isso nunca passa:
serve para conferir o caminho do CSV até a área técnica. Na Campo Formoso (2018 a 2026), a Área aberta tem poucas
fotos limpas: de 13 a 19 testes por prazo desde 2021, abaixo dos 20 do portão.

### Previsão do pasto (`prever_pasto.py`)

O modelo `pasto_lgbm_v1` prevê a faixa do verde (NDVI) e do capim seco (NDTI) de cada área daqui a 30, 60 e 90 dias.
Ele aprende o desvio contra o normal do mês (o normal já traz a estação), com o índice e o desvio de hoje, os desvios
das últimas semanas, o outro índice e a chuva dos últimos 30, 60 e 90 dias. A faixa p10–p90 vem dos erros numa parte
separada do treino. O teste no passado é ano a ano, treinando só com o que já se sabia no começo de cada ano.

```bash
python prever_pasto.py resultado/serie_cenas.csv --chuva resultado/serie_chuva.csv --saida resultado
```

Envie o `previsoes.csv` e o `avaliacao_modelo.csv` em **Resultado do script**. Na tela da área, o cartão **Como pode
ficar** e a linha no resumo da Visão geral só aparecem para o prazo que passou no portão.

Resultado na Campo Formoso, sem a chuva (novembro de 2026): **nenhum prazo passa no portão**. O modelo erra igual ou
mais que a faixa normal. Uma persistência simples (o desvio de hoje diminuindo com o prazo) também não ganha: o peso
do desvio de hoje sai perto de zero. No semiárido, o pasto de daqui a um mês depende da chuva que ainda vai cair. O
próximo passo é rodar com o `serie_chuva.csv` e, quando houver, com a previsão sazonal guardada mês a mês.

Com o Landsat 8 e 9 (`--landsat`, desde 2013), ainda sem a chuva (dezembro de 2026): a Área aberta passa de 21 para
36 testes no prazo de 30 dias, e o verde e o capim seco a **30 dias passam no portão** (erro 0,099 contra 0,130 da
referência no verde). Os prazos de 60 e 90 dias e a Caatinga continuam sem passar.

## Saídas (pasta `resultado/`)

| Arquivo | Conteúdo |
| --- | --- |
| `serie_cenas.csv` | Uma linha por imagem e zona: satélite, NDVI, NDTI, % da zona sem nuvem (o Landsat já ajustado). É o que vai para o sistema |
| `cenas_brutas.csv` | O mesmo, com os valores de cada satélite antes do ajuste: a próxima rodada reaproveita daqui |
| `ajuste_sensores.csv` | Com `--landsat`: a reta de cada índice, pares usados e a diferença antes e depois |
| `comparacao_sensores.png` | Com `--landsat`: Landsat × Sentinel-2 nos pares, com a reta |
| `serie_mensal.csv` | Mediana mensal por zona |
| `serie_chuva.csv` | Chuva diária da fazenda em mm (do `chuva_chirps.py`) |
| `represas.csv` | Represas achadas: nome, área de cheia (m²) e desenho em WKT (do `agua_represas.py`) |
| `serie_agua.csv` | Uma linha por imagem e represa: pixels com água, % sem nuvem, área de água (m²) |
| `grafico_<zona>.png` | Ano atual × faixa normal dos anos anteriores |

No terminal sai um resumo: o último mês do ano atual contra a mediana do mesmo mês nos anos anteriores.

## Como ler

- **NDVI** (verde): quanto mais alto, mais vegetação viva. No semiárido cai muito na seca.
- **NDTI** (material seco): sobe com capim seco e palha em pé; ajuda a separar "pasto seco" de "solo nu", que o NDVI confunde.
- Nuvem e sombra são removidas pixel a pixel (banda SCL no Sentinel-2, QA_PIXEL no Landsat). Cenas com menos de 80% da zona limpa são descartadas (`--min-validos`).
- **São índices, não kg de pasto.** Para virar matéria seca por hectare é preciso calibrar com cortes de campo.

## Opções

| Opção | Padrão | O que faz |
| --- | --- | --- |
| `--inicio`, `--fim` | 2018-01-01, hoje | Período |
| `--nuvem` | 60 | Nuvem máxima da cena inteira (%) |
| `--min-validos` | 80 | % mínimo da zona sem nuvem |
| `--workers` | 8 | Leituras em paralelo |

## Relatório do CAR: serviço de recortes e bases de referência

A consulta por CAR usa três peças fora da aplicação web. Nenhuma processa imagem na web nem fala com a tela.

### 1. Serviço de recortes (`servico_recortes.py`)

Recebe o contorno do imóvel e devolve, por classe, os pixels que tocam o imóvel (o recorte exato e a área saem do
PostGIS). Relevo: Copernicus DEM GLO-30, público na AWS, sem cadastro. Uso do solo e pastagem: COGs do MapBiomas
(passo 2).

```bash
pip install -r requirements-recortes.txt
RECORTES_CHAVE=uma-chave python servico_recortes.py                 # porta 8080
python servico_recortes.py --testar imovel.geojson relevo          # testa sem subir o servidor
```

Na aplicação: `ConsultaCar__UrlRecortes=http://localhost:8080` e `ConsultaCar__ChaveRecortes=uma-chave`. No Render, o
`rebrota-recortes` é um Web Service gratuito (dorme quando fica parado), criado pelo `render.yaml` deste repositório.
As variáveis do serviço estão no começo do script.

### 2. Mapas do MapBiomas (`exportar_mapbiomas.py`, uma vez por coleção nova)

1. Conta no Google Earth Engine ligada a um projeto do Google Cloud, e um bucket do Cloud Storage com leitura pública
   (`allUsers` com `Storage Object Viewer`).
2. O script já usa os ativos da Coleção 11 do MapBiomas (1985 a 2025) e o ano de 2025. Quando sair uma coleção
   nova, pegue os IDs na página "Assets no Google Earth Engine" do MapBiomas Brasil e passe `--ativo` e `--ano`.
3. Exporte por UF, ou todas com `--todas`. As tarefas rodam no Earth Engine; a Bahia leva perto de uma hora.
   ```bash
   pip install earthengine-api && earthengine authenticate
   python exportar_mapbiomas.py cobertura --projeto P --bucket B --todas
   python exportar_mapbiomas.py pastagem_idade --projeto P --bucket B --todas
   python exportar_mapbiomas.py pastagem_vigor --projeto P --bucket B --todas
   ```
   O vigor sai como no MapBiomas: 1 (baixo), 2 (médio) e 3 (alto). A idade, que o MapBiomas codifica (100 = já era
   pastagem em 1985; 200 + N = N anos), o script grava em anos. Em todos, 0 é "sem dado".
4. No `rebrota-recortes`, preencha as variáveis que o script mostra no fim:
   - `RECORTES_COBERTURA_URL` (`https://storage.googleapis.com/B/mapbiomas/cobertura_{uf}.tif`),
     `RECORTES_PASTAGEM_IDADE_URL` e `RECORTES_PASTAGEM_VIGOR_URL`;
   - os anos: `RECORTES_COBERTURA_ANO` e `RECORTES_PASTAGEM_ANO`;
   - as referências como vão no relatório (`RECORTES_COBERTURA_REFERENCIA="MapBiomas Coleção 11"`, ...).
5. Confira com um imóvel conhecido: `python servico_recortes.py --testar imovel.geojson cobertura`.

UF sem arquivo responde "o mapa não respondeu" e o relatório diz "Não foi possível consultar ... agora".

O vigor é opcional: sem `RECORTES_PASTAGEM_VIGOR_URL`, o `/pastagem` devolve a idade e `"vigor": []`, e o relatório avisa
que o vigor não está disponível nesta consulta (nunca que não há pasto ruim). Configurado e sem resposta, continua sendo
falha da pastagem inteira. Teste: `python -m unittest test_servico_recortes -v` (mapas sintéticos sobre o contorno do
imóvel de Camamu, BA; sem rede).

**Sem Earth Engine.** O MapBiomas publica o mapa anual nacional de uso do solo da Coleção 11 em
`https://storage.googleapis.com/mapbiomas-public/initiatives/brasil/collection11/lulc/coverage/brazil_coverage/brazil_coverage-col11_{ano}.tif`
(1985 a 2025), mas o download está suspenso ("A função de baixar mapas está temporariamente suspensa", no menu Downloads
do site, sem motivo nem previsão): em 4 de dezembro de 2026 todos os anos testados (1985, 2010, 2020, 2024 e 2025)
responderam 403 ("Anonymous caller does not have storage.objects.get access"). Funcionava em setembro de 2026.

Enquanto isso, o uso do solo vem de uma **cópia pública em COG** no Source Cooperative
(`https://source.coop/tristangruppwri/mapbiomas`, mantida por terceiros, não pelo MapBiomas): os mapas anuais do Brasil
da **Coleção 10, de 2019 a 2024**, convertidos dos originais sem mudar os pixels (uint8, nodata 0, EPSG:4326, DEFLATE,
blocos de 512, com overviews). Mesma licença do MapBiomas (CC BY 4.0, com atribuição). No `rebrota-recortes`:

```
RECORTES_COBERTURA_URL=https://data.source.coop/tristangruppwri/mapbiomas/mapbiomas-brazil/mapbiomas_brazil_2024/mapbiomas_brazil_2024.tif
RECORTES_COBERTURA_ANO=2024
RECORTES_COBERTURA_REFERENCIA=MapBiomas Coleção 10
```

Testado em 4 de dezembro de 2026 com o imóvel de Camamu (BA): 1,3 a 1,7 s, e as classes somam a área do imóvel (cerca de
90 ha de formação florestal, 19 de pastagem, 19 de mosaico de usos e 0,6 de água). As classes da Coleção 10 que aparecem
nos pixels já têm nome em `consultaCar.coberturaClasses`. Cuidados:

- É de terceiros: pode mudar ou sair do ar. Aí a seção diz "Não foi possível consultar ... agora" (nunca "nada
  encontrado"). Para não depender dela, copie o arquivo de 2024 para um bucket próprio (ex.: Cloudflare R2) e troque a
  URL.
- Não serve para a idade da pastagem: seis anos de série contariam no máximo 6 anos de pasto, e a idade precisa da série
  desde 1985. O vigor continua só no Earth Engine.

Quando o download oficial voltar a responder 200, dá para apontar `RECORTES_COBERTURA_URL` para o arquivo da Coleção 11
(se for legível por janela) e calcular a idade da pastagem a partir da série anual.

### 3. Processos minerários da ANM (`carregar_sigmine.py`)

```bash
pip install -r requirements-sigmine.txt
export ConnectionStrings__Rebrota='postgresql://...'   # a mesma da aplicação (URL do Neon ou Host=…;Database=…)
python carregar_sigmine.py BA --so-ler       # baixa e resume, sem gravar
python carregar_sigmine.py BA                # carrega a Bahia
python carregar_sigmine.py --das-fazendas    # só as UFs com fazenda cadastrada (o cron diário do Render faz isso)
python carregar_sigmine.py --todas           # as 27 UFs (passa de 350 MB no banco: evite)
```

`--das-fazendas` é a rotina do cron `rebrota-carga-sigmine`, todo dia às 3h37:

- UF de fazenda sem base (fazenda nova de outro estado, ou carga que falhou) é carregada na hora: a fazenda cadastrada
  hoje tem a base do estado amanhã de manhã. Para não esperar, rode `python carregar_sigmine.py XX`.
- UF que já tem base é baixada de novo só quando a última carga tem 7 dias ou mais (`DIAS_PARA_ATUALIZAR`).
- As UFs sem fazenda saem do banco (os processos e o registro da carga, para a consulta por CAR dizer "não foi possível
  consultar" nelas, nunca "nada encontrado") e o espaço volta com `VACUUM FULL` (trava a tabela por alguns segundos).
  Sem fazenda nenhuma, nada sai.

Rodada sem UF nova nem base vencida termina em segundos. Só a Bahia ocupa cerca de 45 MB; o Brasil inteiro, mais de 350.

A conexão é a mesma da aplicação C#: a variável `ConnectionStrings__Rebrota`, nos mesmos formatos (a URL do Neon
ou `Host=…;Database=…;Username=…;Password=…`). Sem a variável, o script usa a de
`src/Rebrota.Api/appsettings.Development.json` (o banco local do `docker compose`), como o `dotnet run`. Ele mostra
o servidor e o banco antes de gravar (nunca a senha). Com `SSL Mode=VerifyFull` (ou `sslmode=verify-full`), o certificado do
banco é conferido pelas raízes do sistema, como no Npgsql.

Cada UF é trocada numa transação (a carga que falha deixa a anterior valendo) e registrada em `base_carga`; o
relatório mostra a data da base. O titular só é gravado se for empresa ou órgão público. O site da ANM não manda o
certificado intermediário (o navegador busca sozinho): o script faz o mesmo, baixa o intermediário no endereço que o
próprio certificado indica e confere a cadeia inteira pelas raízes do sistema. Se ainda assim o download falhar, baixe o
zip no navegador (`https://dadosabertos.anm.gov.br/SIGMINE/PROCESSOS_MINERARIOS/BA.zip`) e rode
`python carregar_sigmine.py BA --arquivo BA.zip`. Uma carga com menos da metade dos processos da atual é recusada
(download cortado); `--forcar` aceita.

### 4. Cópia dos perímetros do CAR (`gerar_copia_car.py`, uma vez por mês)

O plano B da busca do imóvel (cadastro e consulta, pelo número e pelo GPS): se o serviço de mapas do CAR não responder,
a API procura nesta cópia. Nada vai para o banco: um arquivo por município num bucket **privado**, que só a API lê, com a
chave dela.

1. Em `consulta.car.gov.br/geoservices`, Nordeste, cada estado, linha **"Perímetros dos Imóveis"**, botão **GPKG** (o
   site pede o "Não sou um robô": é à mão). Anote a "Última atualização" da linha. Os arquivos chegam como
   `BA_AREA_IMOVEL.gpkg`; ponha todos numa pasta (ex.: `~/Downloads/car-2026-12`).
2. Gere e envie (a chave de quem envia fica no `aws configure` ou nas variáveis de quem roda, nunca no repositório):

```bash
pip install -r requirements-copia-car.txt
python gerar_copia_car.py ~/Downloads/car-2026-12 --base-em 2026-12-13                 # gera em ./copia-car e resume
export AWS_ACCESS_KEY_ID=... AWS_SECRET_ACCESS_KEY=...
python gerar_copia_car.py ~/Downloads/car-2026-12 --base-em 2026-12-13 --enviar s3://NOME-DO-BUCKET
```

3. Na API: o endereço do bucket em `ConsultaCar__UrlCopiaCar` (ex.: `https://NOME-DO-BUCKET.s3.sa-east-1.amazonaws.com`)
   e uma chave do bucket em `ConsultaCar__ChaveCopiaCar` e `ConsultaCar__SegredoCopiaCar` (de preferência outra, não a de
   quem envia: o Lightsail deixa ter duas). No Lightsail, o bucket fica em **"All objects are private"**.

Saída: `{UF}/{ibge}.geojson.gz` (os imóveis do município, com os nomes de campo do serviço de mapas e o retângulo de cada
um), `{UF}/municipios.json` (o retângulo de cada município, para a busca pelo GPS) e `versao.json` (a data da base de cada
UF). A UF e o município saem do código do CAR. Coordenadas com 6 casas (~10 cm). Medido com 100 mil imóveis: 17 s e
23 MB; a Bahia (1,34 milhão) leva uns 4 minutos. O envio usa o AWS CLI (`aws s3 sync --delete`, objetos privados).
Teste: `python -m unittest test_gerar_copia_car -v`.

## Municípios para a ida à fazenda (`gerar_municipios.py`)

A ida à fazenda (Gastos e manutenção) guarda de onde o produtor sai. A tabela `municipio` (migration 0077) nasce vazia;
enquanto estiver vazia, a cidade de saída é escrita à mão. Para carregar as sedes municipais do IBGE, baixe a camada
`lml_cidade_p` da Base Cartográfica Contínua 1:250.000 (BC250) em geoftp.ibge.gov.br e gere uma migration nova:

```
pip install -r requirements-sigmine.txt        # só o pyshp é usado
python gerar_municipios.py lml_cidade_p.shp ../db/migrations/0078_municipios.sql
```

Também aceita um CSV `codigo;nome;longitude;latitude`. A UF sai do código do IBGE; ponto fora do Brasil, código
repetido ou sem nome fica de fora (o script diz quantos). Confira a contagem (cerca de 5.570) antes de subir.
