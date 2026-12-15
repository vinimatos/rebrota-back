# Capim pela altura

O produtor não sabe dizer quantos quilos de capim seco tem por tarefa. Ele sabe dizer até onde o capim chega
("na canela", "no joelho") e quanto do chão está coberto. A tela "Quanto capim tem em cada pasto" (lotação) pergunta
isso e o app transforma em quilos. Os quilos do técnico continuam valendo, num campo recolhido.

**Tudo aqui é provisório** até o responsável ou um técnico validar. Os dois números da Embrapa ficam nos parâmetros
do pasto (área técnica, grupo "estimativa"), com a fonte, e podem ser trocados lá. As faixas de centímetros e de
cobertura são do app e estão no Core (`ServicoCapimPelaAltura`).

## As três perguntas

| Pergunta | Respostas | Entra na conta? |
|---|---|---|
| Até onde o capim chega? | rente ao chão, tornozelo, canela, joelho, cintura | Sim (centímetros) |
| Quanto do chão o capim cobre? | pouco, metade, quase todo | Sim (fração do chão) |
| Como está o capim? | verde, metade seco, seco | Não: capim seco em pé ainda pesa. Fica gravado e aparece na frase |

## A conta

```
kg de capim seco por hectare onde há capim = base + kg por cm × altura em cm
kg por tarefa = kg/ha × parte do chão coberta × 0,4356 (uma tarefa = 4.356 m²), de 10 em 10
```

| Parâmetro | Padrão | Faixa aceita | Fonte |
|---|---|---|---|
| `capim_altura_kg_ha_cm` | 111 kg/ha por cm | 30 a 300 | Embrapa Cerrados, Boletim de Pesquisa 191 (Barioni et al., 2007), Tabela 2: altura = 0,009 × massa − 1,59 (R² 0,71), *Brachiaria brizantha* cv. Marandu |
| `capim_altura_kg_ha_base` | 177 kg/ha | 0 a 1.500 | Mesma regressão (1,59 ÷ 0,009) |

Conferência no Semiárido: o capim-buffel com 10 a 15 cm de resíduo tem de 1.000 a 1.500 kg/ha de matéria seca (Embrapa
Semiárido, Documentos 313, 2023, citando Oliveira et al., 1999), perto de 100 kg/ha por cm. O estrato herbáceo da
caatinga fica em 1.369 kg/ha de matéria seca em março e 452 em junho (Moreira et al., Pesquisa Agropecuária
Brasileira, 2006).

Faixas do app (de, até):

| Altura | cm | | Cobertura | parte do chão |
|---|---|---|---|---|
| Rente ao chão | 0 a 5 | | Pouco | 10% a 40% |
| Tornozelo | 5 a 15 | | Metade | 40% a 70% |
| Canela | 15 a 35 | | Quase todo | 70% a 100% |
| Joelho | 35 a 60 | | | |
| Cintura | 60 a 100 | | | |

## O resultado (kg de capim seco por tarefa, com os padrões)

A ponta de baixo é a que a conta usa, como na estimativa pela foto do satélite. A de cima aparece na frase
("De 320 kg a 1.240 kg por tarefa (a conta usa 320 kg)...").

| Altura | Pouco | Metade | Quase todo |
|---|---|---|---|
| Rente ao chão | 10 a 130 | 30 a 220 | 50 a 320 |
| Tornozelo | 30 a 320 | 130 a 560 | 220 a 800 |
| Canela | 80 a 710 | 320 a 1.240 | 560 a 1.770 |
| Joelho | 180 a 1.190 | 710 a 2.080 | 1.240 a 2.980 |
| Cintura | 300 a 1.960 | 1.190 a 3.440 | 2.080 a 4.910 |

## Para validar

- Os 111 e 177 vêm de braquiária no Cerrado. Capim nativo da caatinga e buffel podem pesar diferente por centímetro.
- As faixas são largas de propósito (na canela com metade do chão, de 320 a 1.240 kg). Com a ponta de baixo, a conta
  erra para o lado seguro: prefere dizer que a comida acaba antes.
- O estado não muda os quilos. Se o técnico quiser descontar o capim seco (menos valor de comida), entra como fator novo.
- A "Altura do capim" da tela do pasto (e o corte de 1 m²) continua separada: por enquanto só coleta, para calibrar
  mais tarde. Pode vir a usar as mesmas perguntas.

## Onde está

- Banco: `db/migrations/0104_capim_pela_altura.sql` (origem `altura` em `area_forragem`, com `altura`, `cobertura`,
  `estado` e `kg_ate`; o banco recusa a medida pela altura sem as quatro).
- Core: `ServicoCapimPelaAltura`, `RepositorioLotacao.RegistrarMedidaPelaAlturaAsync`, frases em `lotacao`.
- API: `POST api/v1/fazendas/{fazendaId}/lotacao/medidas` aceita `altura`, `cobertura` e `estado` (os valores do banco);
  com `kg` preenchido, vale a medida do técnico como antes.
