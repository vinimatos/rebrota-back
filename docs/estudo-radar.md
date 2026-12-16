# Estudo do radar (Sentinel-1) na Campo Formoso

**Pergunta:** quando a nuvem esconde a foto do satélite, o radar do Sentinel-1 ajuda a saber se o pasto está secando
ou verdejando? E a umidade que o radar vê no chão anuncia o verde antes da foto?

**Situação:** estudo concluído na Campo Formoso (dezembro de 2026). Nada disso está no sistema.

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
- Chuva: CHIRPS 3.0 diário no ponto da fazenda, de 1/1/2017 a 31/10/2026 (o último dia publicado), menos 3 dias de
  abril de 2019 que o servidor recusou. Os casos sem a chuva completa ficam fora das comparações.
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

## 2. O chão molhado engana o radar?

Sim, um pouco. Nos dias com foto e radar, o VH ficou acima do que o verde do dia explicaria quando choveu nos 3 dias
antes:

| Chuva nos 3 dias antes do radar | Área aberta (pares) | VH acima do esperado |
|---|---|---|
| Sem chuva (menos de 1 mm) | 43 | −0,3 dB |
| 1 a 10 mm | 26 | +0,5 dB |
| 10 mm ou mais | 2 | +0,5 dB |

Por isso o modelo do radar leva junto a chuva dos 3 dias antes de cada passagem: ela desconta o chão molhado.

## 3. Sem foto, o radar diz como está o pasto hoje?

Imita o uso de verdade: a última foto boa foi há 10 a 60 dias, a nuvem fechou e o radar passou. Quanto vale o verde
hoje? Conferido com a foto boa que veio até 3 dias do radar. Erro médio do verde (NDVI) e acerto do sentido (secou ou
verdejou) quando o verde mudou 0,03 ou mais.

| Zona e período | Casos | Nada mudou | Época | Época + chuva | Época + radar | Época + radar + chuva |
|---|---|---|---|---|---|---|
| Área aberta, ano todo | 145 | 0,133 | 0,136 | 0,132 | 0,103 | **0,100** |
| Área aberta, chuva (nov a abr) | 68 | 0,138 | 0,155 | 0,155 | 0,082 | **0,074** |
| Área aberta, seca (mai a out) | 77 | 0,128 | 0,119 | **0,111** | 0,122 | 0,123 |
| Caatinga, ano todo | 209 | 0,098 | 0,090 | 0,083 | 0,084 | **0,081** |
| Caatinga, chuva (nov a abr) | 102 | 0,093 | 0,119 | 0,101 | 0,098 | **0,093** |
| Caatinga, seca (mai a out) | 107 | 0,103 | **0,062** | 0,067 | 0,070 | 0,069 |

Acerto do sentido na área aberta, época das chuvas: época 53%, época + chuva 62%, época + radar 92%, tudo junto 89%.

Na área aberta, na época das chuvas (quando a nuvem mais atrapalha), **o radar corta o erro pela metade e a chuva
sozinha não ajuda nada** (0,155 com e sem ela). O radar vê o que a chuva não diz: quanto o capim respondeu. Na seca, a
chuva ajuda um pouco e o radar não. Na caatinga, chuva e radar dão ganhos pequenos e parecidos.

## 4. A umidade de hoje anuncia o verde de daqui a 10 a 30 dias?

Num dia com radar e foto boa (até 3 dias), adivinhar a foto boa de 10 a 30 dias depois. Só entra o que se sabe no dia
do radar: a foto, a chuva dos 10 e dos 30 dias antes, e a umidade (o VV do dia e quanto o VV e o VH mudaram desde a
passagem anterior, 6 a 24 dias antes).

| Zona e período | Casos | Nada mudou | Época | Época + chuva | Época + umidade | Época + umidade + chuva |
|---|---|---|---|---|---|---|
| Área aberta, ano todo | 72 | **0,093** | 0,103 | 0,112 | 0,112 | 0,101 |
| Área aberta, chuva (nov a abr) | 35 | **0,080** | 0,098 | 0,107 | 0,112 | 0,091 |
| Área aberta, chão molhou (VV +1 dB) | 9 | 0,099 | 0,101 | 0,111 | 0,088 | **0,075** |
| Caatinga, ano todo | 106 | 0,084 | 0,076 | 0,077 | 0,076 | **0,074** |
| Caatinga, chuva (nov a abr) | 55 | 0,085 | **0,078** | 0,081 | 0,084 | 0,082 |

**Não.** Nem a umidade nem a chuva anunciam o verde de 2 a 4 semanas melhor que "nada mudou" (o verde da última foto)
ou que o normal da época. A única pista a favor é a área aberta nos dias em que o chão molhou: tudo junto acertou o
sentido nos 6 casos que mudaram, contra 3 de 6 da época. São 9 casos, pouco para levar ao produtor.

## Conclusão

- **Serve:** o radar como "foto debaixo da nuvem" na área aberta, na época das chuvas. Erro de 0,155 (época) para
  0,074 (radar + chuva) e o sentido certo 9 em cada 10 vezes. É o caso do aviso
  "Nublado em 10 e 13 dez": o sistema poderia dizer se o pasto continua verdejando mesmo sem foto.
- **Não serve:** a umidade do radar (ou a chuva) como previsão do verde de daqui a 2 a 4 semanas. "Vem verde por aí"
  não se sustenta com estes dados.
- **Caatinga:** ganho pequeno; não vale levar para o produtor.

Antes de qualquer tela: repetir em outra fazenda (outro solo e outro capim) e decidir com o responsável como dizer
isso sem número técnico. Ler o radar no job diário é outro passo (Planetary Computer, sem cadastro, uma passagem a
cada 12 dias nesta órbita).
