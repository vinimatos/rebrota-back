# Estudo: a época das chuvas de cada fazenda

Dezembro de 2026. **No app** (`EpocaDasChuvas`). Até aqui o app supunha a mesma época para todos, de outubro a abril. No
Nordeste isso não vale: no agreste e no litoral, a chuva vem no meio do ano. Só entrou o que lemos no documento de origem; o
que é escolha nossa está dito.

## Resposta curta

1. **O app descobre a época pela chuva da própria fazenda** (satélite desde 2018 e o pluviômetro, que vale mais).
2. **Onde a chuva se espalha pelo ano, ele diz isso e não crava uma data.** É o caso de Ipirá, Feira de Santana e Serrinha.
3. **A pausa no meio das chuvas ficou de fora.** Os estudos falam dela, mas a chuva mês a mês não a mostrou com firmeza em
   nenhum dos 18 lugares testados.
4. O começo de cada ano continua medido dia a dia pela regra de sempre (20 mm em 3 dias, sem 10 dias secos no mês seguinte).

## A regra

1. A média de chuva de cada mês, dos anos completos de setembro a agosto (pelo menos 6), alisada com os meses vizinhos.
2. A época é a sequência de meses que mais acumula chuva acima da média do ano. É a ideia do método de Liebmann, que o estudo
   do Piauí (fonte 3) usa dia a dia; aqui ela vai mês a mês. Entra mais um mês de cada lado se chegar a 90% da média.
3. Só vale se tiver de 3 a 7 meses, com 65% da chuva do ano ou mais, e se sair igual (um mês a mais ou a menos) tirando
   qualquer um dos anos. Fora disso, a chuva é **espalhada**.
4. A época que começa de setembro a dezembro e acaba de março a maio fica como outubro a abril: um mês de diferença, com 8
   anos de dado, não é certeza.
5. O ano novo só entra em outubro: a época não muda no meio dela.

Os limites (6 anos, 90%, 65%, 7 meses) são **escolha nossa**, acertada nos testes abaixo, e não número de estudo.

## O que muda no app

| Onde | Época clara | Chuva espalhada |
|---|---|---|
| Se a chuva pegou, os anos, a comida até a chuva, os anos bom, normal e seco | Dentro da época da fazenda | De outubro a abril, como antes |
| Vedar o pasto | Os 3 últimos meses da época | Os 3 meses antes dos mais secos |
| Conta da seca | O mês em que a chuva acaba | 3 meses antes dos mais secos |
| Atravessar a seca | Os meses fora da época | Os 3 meses mais secos |
| Ureia (só quem informou) | O aviso da chuva que pegou segue a época; o da chuva forte vale o ano todo | De outubro a abril; o da chuva forte, o ano todo |
| Pasto que perde força | A época e mais 2 meses | De outubro a junho, como antes |

Com menos de 6 anos de chuva, vale outubro a abril, e a tela Chuva diz isso.

## O teste

Chuva mensal do CHIRPS v3 (a fonte do app) em 18 lugares. "30 anos" é 1996 a 2025; "8 anos" é 2018 a 2025, o que o app tem.
A última coluna conta em quantas das 23 janelas de 8 anos seguidos a resposta foi a mesma dos 30 anos.

| Lugar | 30 anos | 8 anos | Janelas iguais |
|---|---|---|---|
| Ipirá (BA) | espalhada | espalhada | 20 de 23 |
| Baixa Grande (BA) | out a abr | out a abr | 11 de 23 |
| Feira de Santana (BA) | espalhada | espalhada | 19 de 23 |
| Itaberaba (BA) | out a abr | out a abr | 20 de 23 |
| Juazeiro (BA) | out a abr | out a abr | 23 de 23 |
| Irecê (BA) | out a abr | out a abr | 23 de 23 |
| Bom Jesus da Lapa (BA) | out a abr | out a abr | 23 de 23 |
| Barreiras (BA) | out a abr | out a abr | 23 de 23 |
| Vitória da Conquista (BA) | out a abr | out a abr | 23 de 23 |
| Itapetinga (BA) | out a abr | out a abr | 22 de 23 |
| Jeremoabo (BA) | espalhada | espalhada | 14 de 23 |
| Serrinha (BA) | espalhada | espalhada | 22 de 23 |
| Garanhuns (PE) | mar a ago | mar a ago | 16 de 23 |
| Quixadá (CE) | jan a mai | jan a mai | 11 de 23 |
| Serra Talhada (PE) | out a abr | out a abr | 16 de 23 |
| Campo Formoso (BA) | jan a jul | espalhada | 4 de 23 |
| Floriano (PI) | out a abr | out a abr | 23 de 23 |
| Nossa Senhora da Glória (SE) | abr a ago | abr a ago | 15 de 23 |

Onde a época é bem marcada (oeste, centro e norte da Bahia, Piauí), a resposta não muda. Nos lugares de divisa, ela pode
mudar de um ano para o outro, sempre em outubro:

- Quixadá, Garanhuns e Nossa Senhora da Glória: quase sempre um mês a mais ou a menos.
- Baixa Grande e Campo Formoso: trocam entre uma época e "espalhada".
- Jeremoabo: "espalhada" em 14 janelas e, nas outras, uma época de janeiro ou fevereiro a julho (uma vez, março a agosto).
- Serra Talhada: janeiro a maio em 7 janelas.

**Contra os estudos:** o oeste da Bahia (14 de outubro a 15 de abril) e o norte (18 de novembro a 5 de maio) batem com outubro
a abril (fonte 1), e o sul do Piauí também (11 de novembro a 11 de abril, 20 a 25 dias a mais ou a menos; fonte 3). No agreste
de Alagoas, o mais chuvoso é de maio a julho (fonte 4), dentro do que saiu em Garanhuns e Nossa Senhora da Glória. Na faixa
entre o sertão e o litoral da Bahia, a fonte 1 acha dois períodos, 23 de outubro a 10 de janeiro e 10 de fevereiro a 15 de
maio: é onde o app diz "espalhada".

## A pausa no meio das chuvas

Procuramos um mês, dentro da época, com chuva por dia abaixo de 70% do pico de cada lado. Com 30 anos, nenhum dos 18 lugares
passou (o mais perto foi Serrinha, com 77% em fevereiro). Com 8 anos, o mês apontado mudava conforme a janela. O app teria de
adivinhar, então não fala dela. O veranico de cada ano continua no aviso, pela previsão do tempo.

## O que falta

- Conferir com produtores e técnicos, principalmente na faixa espalhada.
- Deixar o produtor corrigir a época ou lançar a chuva antiga do caderno (não aprovado ainda).
- O satélite erra mais onde há serra e poucos pluviômetros.

## Fontes

1. Alves, A. D. C. Dissertação, UFCG, 2022 (490 postos da Bahia).
   <https://dspace.sti.ufcg.edu.br/bitstream/riufcg/46539/1/ANA%20DEBORAH%20COSTA%20ALVES%20-%20DISSERTA%C3%87%C3%83O%20-%20(PPGMet)%202022.pdf>
2. Dourado, Oliveira e Avila. Bragantia, 2013 (92 estações da Bahia, 1981 a 2010).
   <https://www.scielo.br/j/brag/a/w96N8DkvbnBwbMThDKqd5ZM/?lang=pt>
3. Sparacino, Argibay e Espindola. Revista Brasileira de Meteorologia, 2021 (sul do Piauí, 1983 a 2018).
   <http://www.scielo.br/j/rbmet/a/wnJMXG9LspR78p3wtddZWNm/?lang=en>
4. Embrapa. Climatologia de Alagoas, 2012.
   <https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/950797/1/BPD211ClimatologiaAlagoas.pdf>
5. CHIRPS v3, Climate Hazards Center, UC Santa Barbara. <https://data.chc.ucsb.edu/products/CHIRPS/v3.0/>
