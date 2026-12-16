# Estudo do radar (Sentinel-1) na Campo Formoso

**Pergunta:** quando a nuvem esconde a foto do satélite, o radar do Sentinel-1 ajuda a saber se o pasto está secando
ou verdejando? E a umidade que o radar vê no chão anuncia o verde antes da foto?

**Situação:** estudo, nada disso está no sistema. A parte da chuva (CHIRPS) ainda está sendo baixada; os números
abaixo são sem chuva e serão completados.

Script: `pipeline/estudo_radar.py` (`ler` e `analisar`), com o `serie_cenas.csv` do `analisar_fazenda.py --landsat`
e o `serie_chuva.csv` do `chuva_chirps.py`.

## O que o radar mede

O Sentinel-1 é um radar: enxerga através da nuvem, de dia e de noite, mas não mede o verde (NDVI). Ele mede quanto
sinal volta da superfície em duas polarizações:

| Sinal | Sobe com | Usado aqui como |
|---|---|---|
| VH | folha e capim em pé (volume de planta) | quanto capim tem |
| VV | chão molhado e capim | umidade (a mudança desde a passagem anterior) |
| razão VH/VV | estrutura da vegetação | arbusto e árvore da caatinga |

A ordem no semiárido é **chuva → chão molhado → capim verdeja 1 a 3 semanas depois**. O radar vê o meio da cadeia
(10 m, a umidade que ficou neste pasto), e a chuva do CHIRPS (pixel de 5 km) pode não ver a trovoada que caiu só aqui.

## Dados

- Radar: Sentinel-1 RTC (gamma0, corrigido do relevo, Planetary Computer), órbita 82 descendente (sempre o mesmo
  ângulo), de 4/1/2017 a 14/12/2026: **289 passagens** (S1A até 2025, S1D em 2026, sem salto entre os dois).
  Média de cada zona com recuo de 10 m da borda e no mínimo 50 pixels.
- Verde: fotos boas (80% ou mais limpas) do Sentinel-2 e do Landsat 8/9 ajustado ao Sentinel-2:
  192 na área aberta e 226 na caatinga.
- Treino ano a ano: para testar um ano, o modelo aprende só com os outros anos (inclusive o normal da época).

## 1. O radar acompanha o verde?

Pares foto boa e radar até 3 dias:

| Zona | Pares | VH × verde | VV × verde | razão VH/VV × verde |
|---|---|---|---|---|
| Área aberta | 74 | 0,81 | 0,83 | 0,21 |
| Caatinga | 91 | −0,41 | 0,08 | −0,61 |

Na área aberta o radar acompanha bem o capim (correlação de postos 0,87). Na caatinga o sinal é outro: o arbusto e a
galhada pesam mais que a folha, e o que melhor acompanha o verde é a razão VH/VV, ao contrário.

![Verde das fotos boas e radar VH](estudo-radar/radar_x_verde.png)

## 2. Sem foto, o radar diz como está o pasto hoje?

Imita o uso de verdade: a última foto boa foi há 10 a 60 dias, a nuvem fechou e o radar passou. Quanto vale o verde
hoje? Conferido com a foto boa que veio até 3 dias do radar. Erro médio do verde (NDVI) e acerto do sentido (secou ou
verdejou) quando o verde mudou 0,03 ou mais.

| Zona e período | Casos | Nada mudou | Época | Época + radar | Acerto do sentido (época → + radar) |
|---|---|---|---|---|---|
| Área aberta, ano todo | 172 | 0,125 | 0,133 | **0,094** | 68% → **88%** |
| Área aberta, chuva (nov a abr) | 92 | 0,123 | 0,139 | **0,068** | 58% → **94%** |
| Área aberta, seca (mai a out) | 80 | 0,128 | 0,125 | 0,123 | 77% → 81% |
| Caatinga, ano todo | 229 | 0,099 | 0,090 | 0,084 | 69% → 75% |
| Caatinga, chuva (nov a abr) | 119 | 0,098 | 0,115 | 0,097 | 58% → 67% |
| Caatinga, seca (mai a out) | 110 | 0,101 | **0,062** | 0,070 | 80% → 84% |

Na área aberta, na época das chuvas (quando a nuvem mais atrapalha), o radar **corta o erro pela metade** e acerta
o sentido em 94% das vezes. Na seca ajuda pouco (o capim muda devagar e a época já sabe). Na caatinga o ganho é
pequeno.

## 3. A umidade de hoje anuncia o verde de daqui a 10 a 30 dias?

Num dia com radar e foto boa (até 3 dias), adivinhar a foto boa de 10 a 30 dias depois. Só entra o que se sabe no dia
do radar. A umidade é o VV do dia e quanto o VV e o VH mudaram desde a passagem anterior (6 a 24 dias antes).

| Zona e período | Casos | Nada mudou | Época | Época + umidade | Acerto do sentido (época → + umidade) |
|---|---|---|---|---|---|
| Área aberta, ano todo | 78 | 0,093 | 0,100 | 0,108 | 68% → 70% |
| Área aberta, chuva | 41 | 0,082 | 0,093 | 0,104 | 73% → 73% |
| Área aberta, chão molhou (VV +1 dB) | 11 | 0,085 | 0,100 | 0,084 | 43% → 71% |
| Caatinga, ano todo | 110 | 0,086 | 0,074 | 0,075 | 77% → 72% |
| Caatinga, chuva | 59 | 0,089 | 0,075 | 0,081 | 80% → 65% |

**Até aqui, não.** A umidade do radar não anuncia o verde melhor que a época. A única pista a favor é a área aberta
nos dias em que o chão molhou (5 de 7 contra 3 de 7), poucos casos para concluir. Com a chuva entram os modelos
"Época + chuva" e "Época + umidade + chuva": se a umidade não errar menos que a chuva, ela não diz nada além da chuva.

## Conclusão (provisória, sem a chuva)

- **Serve:** o radar como "foto de baixo da nuvem" na área aberta, na época das chuvas. É o caso do aviso "Nublado em
  10 e 13 dez": o sistema poderia dizer se o pasto continua verdejando mesmo sem foto.
- **Não serve (ainda):** a umidade do radar como previsão do verde de daqui a 2 a 4 semanas.
- **Caatinga:** ganho pequeno; não vale levar para o produtor.

Antes de qualquer tela: completar com a chuva, repetir em outra fazenda (outro solo e outro capim) e decidir com o
responsável como dizer isso sem número técnico. Ler o radar no job diário é outro passo (Planetary Computer, sem
cadastro, ~1 passagem a cada 12 dias nesta órbita).
