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
- **Histórico de correções** (`_HistoricoAlteracoes`): `HistoricoDeAlteracoes.Montar` devolve `AlteracaoDto` (título,
  resumo do lançamento, quem, quando e cada campo de quanto para quanto). Estoque e Custos usam o mesmo.
- **Tela-calculadora** (GET que não grava, ex.: "É uma boa compra?"): responde 200; os erros vêm em `data.erros`, só
  para o que foi escrito errado, e o que falta preencher em `faltam`.
- **Comparação** ("Vender, segurar ou confinar?"): `ComparacaoParaTela.Montar` devolve `ComparacaoDto` com a conta do
  técnico em linhas; o Confinamento e o Mercado reusam.
- **Serviços de tela** do protótipo (`Infraestrutura/*DaFazenda*`) que montam a resposta com vários repositórios
  ficam em `Application/Servicos` (registrados sozinhos como scoped).

## Situação por área

Ordem sugerida: primeiro o que o produtor usa no campo (o app), depois a gestão, a consulta profissional e por fim a
área técnica.

| # | Área do protótipo | Telas | Situação | Rotas |
|---|---|---|---|---|
| 0 | Conta (entrar, sair, senha) | 6 | **Feito** (entrar, renovar, sair, eu, senha; as preferências: tema, avisos e o que cria; o termo de uso: com `Sistema:Termo:Versao` configurado, as outras rotas respondem 403 até o aceite da versão em vigor, como o redirecionamento do protótipo; aceitar outra versão: 409; "O que você cria?" depois de entrar, para o produtor de conta antiga que ainda não respondeu: o login e o `auth/eu` trazem `perguntarCria`, e a resposta vai em `conta/criacao`, com erro no campo `cria` se vier vazia). O criar acesso ficou no Cadastro (área 15). Novo, além do protótipo (ADR 0005): verificação em duas etapas por e-mail (código de 6 números, aparelho lembrado por 10 dias), o e-mail da conta em Minha conta e os e-mails de cadastro, aprovação, bloqueio e troca do e-mail. | `api/v1/auth/*` (com `auth/verificar` e `auth/reenviar`), `GET api/v1/conta`, `PUT .../conta/preferencias`, `PUT .../conta/email`, `GET/POST .../conta/criacao`, `GET/POST .../conta/termo` |
| 1 | Fazenda | 16 | **Feito**. O menu fica no front (sai do `AcessoDto`) | `api/v1/fazendas`, `.../{fazendaId}`, `.../inicio`, `.../mapa`, `.../pastos` (+ `mapa`, `{areaId}/retorno`, comentário, `mudou`, `nomes`, `medir`), `.../agua` (represas, ponto, qualidade, mapa para enviar), `.../dividir`, `.../divisoes/{id}/desfazer`, `.../juntar`, `.../mudar-cerca`, `.../equipe`, `.../dados`, `.../primeiros-passos` |
| 2 | Área (detalhe, capim, vedação, saídas) | 4 | **Feito** | `.../{fazendaId}/areas/{areaId}` (+ `retornos/{id}/foto`, `capim/medidas`, `capim/cortes`, `capim/usar-corte`, `capim/fotos/{de}/{id}`, `vedacao`, `vedacao/{id}/liberar|cancelar`, `saidas`, `solo`) |
| 2b | A terra dos pastos e o exame de solo (tela nova, não existe no protótipo; `docs/estudo-solo-e-manejo.md`) | 3 | **Feito**: a resposta de cada pasto (vale a mais recente; "não sei" é resposta), a lista da fazenda e o exame com a foto ou o PDF do laudo (até 8 MB), os números opcionais com a unidade do laudo e os pastos em que vale. A tela do pasto diz **que capim combina com a terra** (`ServicoCapimPorTerra`; campo `solo.queCapim` do detalhe da área; `docs/estudo-capim-por-solo.md`) e faz a **conta da semente** no aparelho com os números de `solo.semente` (`ServicoSemente`). Nenhuma conta usa a resposta ainda | `.../{fazendaId}/areas/{areaId}/solo` (`PUT`), `.../solo` (+ `exames`, `exames/{id}`, `exames/{id}/arquivo`) |
| 3 | Gado (lotes, pesagem, mudar, ração, escore, leite, reprodução…) | 25 | **Feito**: rebanho, cadastrar, ficha do lote (com "Quanto o lote vai dar" já em frases), editar, encerrar (sem o "apagar de vez" do protótipo: lote não se apaga, nem pelo suporte), mudar, pesagem e o que se apaga na ficha; o que ele come (começar, trocar, corrigir), nota do corpo, água do lote, cor do olho (Famacha; o lote que não é de cabras ou ovelhas abre com `temFamacha` falso em vez de 404), raça e fase das fêmeas, animais pelo brinco (cadastrar, média do dia como pesagem), a folha da guia de trânsito e a reprodução (estação de monta, diagnóstico, anular exame; o reenvio de "marcar estação" agora é conferido antes da validação, que no protótipo o recusava por cruzar com ela mesma). a compra e as metas do lote (grava com `envio`, corrige com a `versao`, 409 se outro corrigiu antes) e "É uma boa compra?" (GET que não grava; os erros vêm dentro do `data`, só para o que foi escrito errado). "Vender, segurar ou confinar?" (a comparação e a conta inteira do técnico saem prontas em `ComparacaoDto`, para o confinamento e o Mercado usarem também), "O suplemento se paga?", vender (parte, todos, carência, engorda que encerra com o link), a venda combinada (fase A1 de `docs/compra-venda-e-custo-da-arroba.md`: pela quantidade ou, quando há, pelo brinco; a forma do preço, com o valor do lote, descontos e parcelas; a conta é GET e não grava, e com o dia depois de hoje é a simulação com o peso projetado) e vendas com a margem; o leite do dia do lote (o vaqueiro lança; lança, corrige com a `versao` e exclui de forma lógica, com o rastro em `AlteracaoDto`) e o leite da fazenda com as vendas do leite (tela de dinheiro) | `.../gado`, `.../gado/novo`, `.../lotes`, `.../lotes/{loteId}` (+ `editar`, `encerrar`, `mudar`, `pesagem`, `pesagens`, `escores/{id}`, `comida/{id}`, `racao`, `escore`, `agua`, `famacha`, `detalhe`, `animais`, `animais/media`, `guia`), `.../gado/reproducao` (+ `estacao`, `estacoes`, `diagnostico`, `exames`), `.../lotes/{loteId}/conta`, `.../gado/compra`, `.../lotes/{loteId}/comparar`, `.../gado/suplemento`, `.../lotes/{loteId}/venda`, `.../lotes/{loteId}/vendas`, `.../lotes/{loteId}/venda/animais` (+ `conta`), `.../lotes/{loteId}/vendas/animais`, `.../gado/vendas`, `.../lotes/{loteLeiteId}/leite` (+ `{lancamentoId}`), `.../leite`, `.../leite/vendas` (+ `nova`, `{vendaLeiteId}`) |
| 4 | Animal | 1 | **Feito**: a ficha (cadastro, idade, pesagens com o método, a última que vale), pesar (com `envio`; corrigir guarda a antiga, que sai das contas), corrigir o cadastro (também o lote) e tirar do cadastro (quem saiu abre só para consulta) | `.../{fazendaId}/animais/{animalId}` (+ `pesagens`, `saida`; `PUT` corrige o cadastro) |
| 5 | Chuva | 2 | **Feito**: a tela (quanto choveu, acumulados com a origem, previsão com as fontes, trimestre, começo do inverno com a linha do tempo, lançamentos), lançar o pluviômetro (o mesmo dia corrige, então o reenvio não duplica) e apagar o dia; o relatório de seca (tela de dinheiro) | `.../{fazendaId}/chuva` (+ `pluviometro`, `pluviometro/{data}`, `relatorio-seca`) |
| 6 | Saúde | 3 | **Feito**: próximas doses (selo), remédios (selo da validade), últimos 40 registros (carência aberta em frase; o vaqueiro não vê o custo), lançar (com `envio`; a morte baixa o lote e, quando morrem todos, encerra), excluir o lançado por engano (a morte não), guardar remédio e "acabou". Trilhas novas: o protótipo gravava "gravou em /Saude/..." | `.../{fazendaId}/saude` (+ `registro`, `registros`, `registros/{eventoId}`, `remedio`, `remedios`, `remedios/{remedioId}/acabou`) |
| 7 | Estoque | 5 | **Feito**: a situação de cada produto e os lançamentos com filtro (produto "tipo\|nome", tipo, excluídos, ordem, 20 por página) e as 30 últimas correções; compra, saída e contagem (com `envio`; corrige com a `versao`, 409 se outro corrigiu; exclusão lógica), o estoque mínimo, palma e capineira no campo (reserva, corte que entra no estoque, estimativa, tirar) e as calculadoras (tela de dinheiro; GET que não grava). `ProdutoRacao.Chave` (tupla) ganhou `[JsonIgnore]` | `.../{fazendaId}/estoque` (+ `movimentos/{tipo}`, `movimentos/{tipo}/{movimentoId}`, `minimo`, `minimo/tirar`, `campo`, `campo/{reservaId}/corte\|estimativa\|tirar`, `calculadoras`) |
| 8 | Manejo (protocolos) | 2 | **Feito**: os protocolos (faixa de cada semana em texto, lotes de hoje), o catálogo recortado pelo que o dono cria (ou pelo rebanho) e as orientações, usar um modelo (o toque duplo devolve `jaRegistrado`), cadastrar (com `envio`, conferido antes da validação), corrigir com a `versao` (409) e excluir (409 se algum lote usou) | `.../{fazendaId}/protocolos` (+ `modelos/{modeloId}`, `novo`, `{protocoloId}`) |
| 9 | Calendário, Histórico, Notificações | 6 | **Feito**: o calendário da seca (etapas com as datas da chuva da fazenda, fontes e a tela de cada etapa; água salobra), o histórico do clima (anos, ano e mês, números do período, notas do clima da região, gráfico em lista em vez do JSON do protótipo, ano a ano, média anual, chuvas fortes e o resumo), as atividades (período, categoria e tipo pelo código do banco, 40 por página, ganhos entre pesagens) e o sino (novas e vistas dos últimos 30 dias, relatórios do CAR e pedidos de dados esperando, a fazenda do menu de quem tem uma só; abrir devolve a tela, só caminho do próprio sistema; marcar todas; o número do sino, sem a lista, com o id da mais nova para o app saber se chegou alguma). Responder ao relatório do CAR (`/notificacoes/car/{envio}`) e ao pedido de dados (`/notificacoes/dados/{pedido}`) fica com o Crédito (14) e a Consulta (16), que montam essas telas | `.../{fazendaId}/calendario`, `.../historico` (`?ano&mes`), `.../historico/atividades` (`?periodo&categoria&tipo&pagina`); `api/v1/notificacoes`, `.../nao-lidas`, `.../{notificacaoId}/abrir`, `.../vistas` (sem `[AcessoFazenda]`: cada pessoa vê só as dela) |
| 10 | Custos | 8 | **Feito**: a aba Gastos (o mês e os vizinhos, custo fixo por tipo, a parte de cada lote pelo peso com as idas, despesas, ração e idas com os km, gasto total, os gastos do mês com a tela de cada um), os custos fixos (filtro por tipo e situação, 20 por página, 30 últimas correções; lançar com `envio`, corrigir com a `versao` e 409, parar, excluir), as despesas (filtro por tipo, lote ou "fazenda", mês e excluídas, com a soma; nova com o que vem de outra tela; diárias; antes de lançar confere o gasto já nas contas, campo `outroGasto`, e a compra parecida da estrutura, campos `escolhaCompra` e `parecida`), a ida à fazenda (caminho mais usado e como foi a última, sugestões de consumo e preço do litro por jeito, municípios; salvar o caminho digitado), os caminhos (salvar, corrigir, tirar e voltar à lista) e o relatório do ano (com os destaques em frases e a comparação com o mesmo período do ano anterior), o relatório em PDF com a marca do Rebrota (feito na API, sem biblioteca: `DocumentoPdf` e `PdfDoRelatorioFinanceiro` no Core) e a planilha CSV. Depois de gravar, o `link` do aviso é a tela para onde o protótipo voltava | `.../{fazendaId}/custos` (`?mes&lote`), `.../fixos` (+ `novo`, `{custoId}`, `{custoId}/parar`), `.../despesas` (+ `nova`, `{despesaId}`), `.../deslocamento` (+ `nova`, `{idaId}`), `.../caminhos` (+ `{caminhoId}`, `{caminhoId}/lista`), `.../relatorio` (+ `pdf`, `planilha`) |
| 11 | Manutenção, Melhorias | 7 | **Feito**. Manutenção: as estruturas no mapa (contorno, desenhos, ponto com a situação) e na lista, totais por tipo, cocho que não dá para todos; cadastrar (compra opcional para quem vê dinheiro, com a despesa parecida: `escolhaCompra`/`parecida`; ponto fora da fazenda: campo `ponto`); a ficha (situação, histórico com foto, medidas, compras, cocho do pasto, água da fonte, levar para outro pasto, carros-pipa); problema/reparo/revisão com foto (`multipart`; custo já nas despesas: `outroGasto`; o vaqueiro não lança nem vê valor), água, carro-pipa na cisterna ou caixa d'água (litros, valor que entra nos gastos como "Outros", nível de depois que vira medição; valor já nas despesas: `outroGasto`; o vaqueiro lança os litros sem valor; excluir), medidas, levar, excluir registro, tirar da lista; equipamentos. Melhorias: a lista (linha e dinheiro em palavras; o vaqueiro sem valores), planejar (a limpeza com a represa e o nome dela), a ficha (o mapa para o editor com as peças em GeoJSON, os modelos, a versão do desenho; medidas, material, orçamento, gastos, fotos), o desenho com a `versao` (409 se outra pessoa gravou), a situação, o orçamento (tela de dinheiro), as fotos (`multipart`), levar a pronta para a manutenção e arquivar (a arquivada só volta: o resto responde 409) | `.../{fazendaId}/manutencao` (+ `nova`, `equipamentos`, `equipamentos/{equipamentoId}`, `.../lista`, `{estruturaId}`, `{estruturaId}/ocorrencias`, `.../ocorrencias/{ocorrenciaId}`, `.../foto`, `{estruturaId}/agua`, `/carros-pipa`, `/carros-pipa/{carroPipaId}`, `/medidas`, `/mudancas`, `/tirar`); `.../melhorias` (+ `nova`, `{melhoriaId}`, `/desenho`, `/situacao`, `/itens`, `/itens/{itemId}`, `/fotos`, `/fotos/{fotoDaObraId}`, `/manutencao`, `/arquivo`) |
| 12 | Autonomia, Simulador, Mercado | 4 | **Feito**. Autonomia: as frases do cartão, a resposta curta da tela (`resposta`: um quadro para a comida e outro para a água, com os dias em destaque, as datas curtas e "acaba primeiro"), os complementos que acabam antes, o que falta lançar, as secas longas (com o link do simulador para quem grava e vê dinheiro), "e se a chuva demorar", o balanço por fonte com a faixa, "se uma fonte secar" e as últimas contas. Lotação: a conta até a data (`?ate`), as frases (resposta e selo, falta, só pasto, dias, quem sai primeiro, avisos, reservas, como funciona), o capim de cada pasto (sem medida primeiro, com o `medidaId`), gravar a medida com `envio` e tirar. A medida também vai pela altura (`altura`, `cobertura`, `estado`: até onde o capim chega no corpo e quanto do chão cobre), que o app transforma em quilos com os parâmetros provisórios da Embrapa (`docs/capim-pela-altura.md`, migration 0104); os quilos do técnico continuam valendo. Escala única (migration 0111): o "Medir o capim" do pasto (`capim/medidas`) faz as mesmas três perguntas, e a medida de qualquer das duas telas grava nos dois lugares (`medida_capim` e `area_forragem`). Simulador (dinheiro): as premissas com os mesmos nomes do endereço do protótipo (`h`, `vLote`, `cTipo`, `tItem`, `sLote`, `chuva`, `pFonte`, `foco`...), o preço da praça nos campos vazios, antes/depois, o dinheiro para atravessar, o "Fiz isso" de cada mudança, a `consulta` e os cenários guardados. Mercado (dinheiro): o cartão do preço, o resumo com o link, os lotes de corte (venda, bolsa do mês, comparador), a bolsa, o histórico com o gráfico, o boi magro, as outras praças e os avisos da pessoa (só o dono e a equipe; o suporte recebe 404). Os clientes do mercado (SEAGRI, B3, AgroDoc) entram com `AddHttpClient` em `AddMercado`, e a `RotinaDeCotacoes` foi para `Jobs/` (desligada até a virada) | `.../{fazendaId}/autonomia`; `.../lotacao` (`?ate`; + `medidas`, `medidas/{medidaId}`); `.../simulador` (+ `cenarios`, `cenarios/{cenarioId}`); `.../mercado` (+ `avisos`: POST pede, DELETE para) |
| 13 | Confinamento | 11 | **Feito**: a tela (currais com capacidade, gado e água; as engordas no curral com o dia, a etapa e o trato de hoje, todos veem; as planejadas com o resumo, só quem vê dinheiro), o curral (novo, corrigir com a `versao` e 409, excluir; com gado: 409), os números da fazenda (`editar` com o histórico; mudar com motivo, voltar ao do sistema), os alimentos (do catálogo, cadastrar, corrigir com a `versao`, excluir; o excluído só para consulta, 409 ao gravar; preço do quilo e excluir preço), a dieta (`p{id}` no endereço, como no protótipo) e a engorda: planejar (a dieta final vai em `partes`, id do alimento → parte; o que impede vem no campo `dieta`; as fases da adaptação saem dela), corrigir a planejada com a `versao`, excluir; o plano (resumo, cocho, conta do técnico, peso do lote, carência, como foi, alertas, entrada do lote) com o preço da arroba oferecido e a entrada do lote; começar; o trato do dia (o vaqueiro também lança; as frases de cada leitura vêm prontas em `sugestoes`, para funcionar sem sinal) e "Vender, segurar ou confinar?" (`ComparacaoDto`) | `.../{fazendaId}/confinamento`; `.../currais` (+ `novo`, `{curralId}`); `.../numeros` (`?editar`; + `{chave}`); `.../alimentos` (+ `catalogo`, `novo`, `{alimentoId}`, `{alimentoId}/precos`, `.../precos/{precoId}`); `.../dieta`; `.../engordas` (+ `nova`, `{cicloId}`, `{cicloId}/editar`, `preco`, `entrada`, `comecar`, `hoje?data`, `tratos`, `comparar?lote`) |
| 14 | Crédito (no banco, CAR, dados) | 3 | **Feito**: as três partes da tela numa resposta só (o guia filtrado por `perfil` e `objetivo`, a lista "Já tenho" / "Não preciso", os relatórios do CAR aceitos, o conteúdo do arquivo de frases em `textos`, os links das três partes do front), marcar e desmarcar documento, deixar um agente de crédito ver os dados e tirar (só o dono ou o suporte: `SoDono`), o relatório do CAR aceito (mapa em `JsonNode`; tirar da fazenda) e as aberturas do agente; no sino (`api/v1/notificacoes`), responder ao relatório do CAR e ao pedido de dados (de outra pessoa: 404; já respondido: 409) | `.../{fazendaId}/credito` (`?perfil&objetivo`; + `documentos/{documento}`, `autorizacoes`, `autorizacoes/{autorizacaoId}`, `dados/{autorizacaoId}`, `car/{envioId}`); `api/v1/notificacoes/car/{envioId}` (+ `aceitar`, `recusar`), `api/v1/notificacoes/dados/{pedidoId}` (+ `aceitar`, `recusar`) |
| 15 | Cadastro pelo CAR | 3 | **Feito**: criar o acesso sem login (`POST api/v1/cadastro`, só com código de convite, ADR 0006: a conta nasce aprovada e o convite é gasto na mesma transação; código que não serve no campo `convite`, convite de outro e-mail no campo `login`; conferir o código antes do resto em `POST api/v1/cadastro/convite`, sem gastar; 20 códigos tentados e 5 contas por IP por hora com o `LimiteCadastro`: 409 com as frases "conviteMuitos" e "muitos"; login já usado: campo `login`, sem gastar o convite), a tela da fazenda (quantas esperam a conferência, o limite de 3, se já tem fazenda, a conversa com o suporte), buscar pelo número e pelo GPS (prévia, mapa em `JsonObject` com o "Você está aqui", os CARs para escolher, a recusa com 200 em `recusa` e o `guardar` para a busca guardada no celular sem sinal; 30 buscas por hora) e cadastrar (busca de novo no SICAR; já cadastrado, cancelado, entra numa vizinha ou no limite: 409). Só o produtor; outro perfil: 404. Os clientes do CAR entraram com o `AddHttpClient` (`AddConsultaCar`). | `POST api/v1/cadastro` e `POST api/v1/cadastro/convite` (sem login); `GET api/v1/cadastro/fazenda`, `POST .../fazenda/busca`, `POST .../fazenda/gps`, `POST .../fazenda` |
| 16 | Consulta por CAR e pela localização (técnico e agente de crédito) | 5 | **Feito** (política `consulta`: técnico, agente de crédito, administrador e suporte): a tela (os textos, o que o relatório traz, os pontos à espera, as respostas dos produtores dos últimos 7 dias, "Minhas consultas" com a busca, os filtros, "mostrando 50 de 80", a marca e os selos), consultar pelo número (reaproveitada: `jaRegistrado`; erro no campo `numero`), a consulta pela localização (marcar o ponto com o `envio`, ver, buscar de novo, escolher o CAR; de outra pessoa: 404; o administrador só vê), o relatório (o `RelatorioCar` sem os desenhos das ocorrências e com o titular de pessoa física oculto, os mapas em `JsonNode`, onde fica cada auto e foco em `lugares`, os pontos do local, as anotações), enviar ao produtor pelo celular ou pela fazenda da equipe (já está com ele: `jaRegistrado`; limite por hora no campo), retirar (409 se já não dá), anotar a visita com foto (`multipart`, `envio`), a foto da anotação, pedir os dados (só o agente que consultou), "Fazendas que autorizaram" (desistir: 409 se não deu; pedir de novo com o `envio`; limite ou recusa do banco: 409) e o retrato (só as partes autorizadas; a abertura do agente grava a leitura; o administrador abre sem gravar). | `GET/POST api/v1/consulta`, `POST .../local`, `GET .../local/{localId}`, `POST .../local/{localId}/buscar`, `POST .../local/{localId}/escolher`, `GET .../{consultaId}`, `POST .../{consultaId}/envios`, `DELETE .../{consultaId}/envios/{envioId}`, `POST .../{consultaId}/pedidos-de-dados`, `POST .../{consultaId}/notas`, `GET .../{consultaId}/notas/{notaId}/foto`, `GET .../fazendas`, `GET .../fazendas/{autorizacaoId}`, `POST .../fazendas/{autorizacaoId}/desistir`, `POST .../fazendas/{autorizacaoId}/pedir-de-novo` |
| 17 | Área técnica (`Admin`) | 13 | **Feito** (política `admin`; os outros perfis: 403; o gado só com a política `suporte`). Parte 1: as fazendas (a lista com "Falta o KML" e "A conferir", os donos, as divisões esperando, as tentativas de cerca dos últimos 30 dias), nova fazenda pelo formulário e pelo CAR (já conferida; CAR já cadastrado, cancelado, fora do ar ou que entra numa vizinha: 409), os acessos (pedidos do "Criar meu acesso" e acessos com as fazendas; criar com senha temporária, redefinir a senha, trocar o perfil, aprovar ou recusar, desativar; o suporte não muda daqui: 404; o próprio perfil ou acesso: 409; mesmo perfil ou já decidido: `jaRegistrado`) e o job do satélite (lista paginada; "Processar agora" só com `Processamento:JobLeFila`, senão 409). Parte 2: a fazenda (`Admin/Fazenda`: mapa da conferência, áreas inclusive as desativadas, vizinhas invadidas, reserva legal, divisões, zonas do script, chuva e sua conferência, previsão por fonte, testes dos modelos e equipe; os dados; o KML com erro no campo `arquivo`; cada área, com a trava do banco em 409; conferir o cadastro pelo CAR; aprovar a divisão; pôr e tirar da equipe; o KML das áreas para o script; o resultado do script: `serie_cenas.csv` e, juntos ou sozinhos, o mensal, a chuva, a água e os modelos, com erro no campo `arquivos`; 10 MB por envio, como no protótipo). Parte 4: o gado de todas as fazendas (só o suporte, com o CSV), o catálogo de alimentos (corrigir vale para as cópias novas) e os números de uma área (leituras, faixa normal, resposta à chuva e o gráfico técnico). Parte 5: os parâmetros do confinamento e do pasto (cada um com o histórico; mudar pede o motivo), o catálogo de protocolos e orientações (cadastrar e corrigir; nome repetido no campo `nome`) e as notas do clima (criar, alterar, encerrar hoje e apagar). Parte 6: as cotações (praças sem atualização com o "Lançar cotação" preenchido, a mais nova de cada praça, as buscas automáticas e o "Buscar agora" por trás, a curva da bolsa, o ponto da praça, lançar de outra fonte com `envio`, excluir a lançada à mão, e o "Lançar o dia" com um envio por praça). | `GET/POST api/v1/admin/fazendas`, `POST .../fazendas/pelo-car`, `GET/POST .../usuarios`, `PUT .../usuarios/{usuarioId}/senha`, `PUT .../usuarios/{usuarioId}/perfil`, `POST .../usuarios/{usuarioId}/decisao`, `PUT .../usuarios/{usuarioId}/ativo`, `GET/POST .../processamentos`, `GET/PUT .../fazendas/{id}`, `POST .../fazendas/{id}/kml`, `GET .../fazendas/{id}/zonas.kml`, `PUT .../fazendas/{id}/areas/{areaId}`, `POST .../fazendas/{id}/conferir`, `POST .../fazendas/{id}/divisoes/{divisaoId}/aprovar`, `POST .../fazendas/{id}/equipe`, `DELETE .../fazendas/{id}/equipe/{membroId}`, `POST .../fazendas/{id}/resultado`, `GET .../gado`, `GET .../gado/csv`, `GET .../alimentos`, `PUT .../alimentos/{codigo}`, `GET .../areas/{id}`, `GET .../confinamento`, `PUT .../confinamento/{chave}`, `GET .../pasto`, `PUT .../pasto/{chave}`, `GET/POST .../protocolos`, `PUT .../protocolos/{modeloId}`, `GET/POST .../clima`, `PUT/DELETE .../clima/{notaId}`, `POST .../clima/{notaId}/encerrar`, `GET/POST .../cotacoes`, `DELETE .../cotacoes/{cotacaoId}`, `PUT .../cotacoes/pracas/ponto`, `POST .../cotacoes/buscas/{fonte}`, `GET/POST .../cotacoes/dia` |
| 18 | Painel de suporte | 4 | **Feito** (política `suporte`; os outros: 403). O panorama e os acessos (quem precisa de ajuda primeiro), criar acesso de qualquer perfil com a senha temporária só na resposta, as ações de socorro (desbloquear, senha temporária, encerrar sessões, desativar, perfil; no próprio acesso só desbloquear, as outras: 409), a equipe pelo acesso (pôr, mudar o papel, tirar; vínculo de outro acesso ou já fechado: 404), a trilha (cada ação que muda algo, com a frase do protótipo), os primeiros passos de cada fazenda e os convites do "Criar meu acesso" (ADR 0006: gerar com o código só na resposta, listar com a situação e quem usou, revogar; os dois vão para a trilha). | `GET api/v1/suporte`, `POST .../usuarios`, `GET .../usuarios/{id}`, `POST .../usuarios/{id}/desbloquear`, `POST .../usuarios/{id}/senha`, `POST .../usuarios/{id}/encerrar-sessoes`, `PUT .../usuarios/{id}/ativo`, `PUT .../usuarios/{id}/perfil`, `POST .../usuarios/{id}/equipe`, `PUT/DELETE .../usuarios/{id}/equipe/{acessoId}`, `GET .../historico`, `GET .../primeiros-passos`, `GET/POST .../convites`, `POST .../convites/{id}/revogar` |
| — | Sem sinal (`SemSinal`, service worker) | 1 | **Feito**: a tela e a fila ficam no front (a fila chama as mesmas rotas com o `envio`). O que dependia do servidor, a lista de telas que o celular guarda de antemão (o `TelasSemSinal` do protótipo), virou rota: cada tela com o caminho no front e a rota GET da API dos dados dela. Mesma lista do protótipo; as telas de dinheiro só para quem vê dinheiro, e as que não têm rota própria (o menu, a vedação e a medida do capim, que vêm na tela do pasto) ficam de fora | `GET api/v1/fazendas/{fazendaId}/sem-sinal` |
| — | Convidar fazendeiros (depois da paridade) | 1 | **Feito** (migration 0112, ADR 0006): o dono de fazenda, o administrador e o suporte mandam convite por e-mail (preso ao endereço, 30 dias, uma conta), com reenviar (código novo) e cancelar; o limite por perfil e por pessoa fica com o suporte (começa sem limite), mais o freio de 20 por dia. O técnico, o agente de crédito e quem só é da equipe: 409. | `GET/POST api/v1/convites`, `POST .../convites/{id}/reenviar`, `POST .../convites/{id}/cancelar`; `PUT api/v1/suporte/convites/limites`, `PUT api/v1/suporte/usuarios/{id}/convites` |
| — | Ureia na chegada das chuvas (depois da paridade) | 0 | **Feito** (migration 0113): "Tem ureia na mistura?" (`temUreia`: sim, não ou nulo para "não sei") nos itens de sal mineral, proteinado, proteico energético e ração do "O que ele come", e "ureado/ureada" no nome também conta. O lote com ureia informada ganha o aviso direto quando a chuva chega (chuva forte nos últimos 10 dias, a chuva que pegou ou espera confirmar na época, ou previsão de chuva forte com boa chance): ponto de atenção do lote no Início e notificação `ureia` no sino, uma vez por lote e por época (`ServicoUreiaNaChuva`, `UreiaNaChuvaDaFazenda`). Quem não informou vê só a nota discreta (`notaUreia` no cartão do Começo das chuvas) e a etapa `Ureia` do calendário. O cuidado da ureia traz `finalidade`. Fonte: Embrapa Gado de Corte, Comunicado Técnico 7 (1981); frases para o profissional da área aprovar. | `itens[].temUreia` em `.../lotes/{loteId}/racao` (e na correção); `inverno.notaUreia` em `.../chuva`; etapa `Ureia` em `.../calendario` |
| — | Comida e estoque na conta da seca; correção da quantidade do lote (depois da paridade) | 0 | **Feito** (migration 0114): o suplemento proteico-energético e a ração que o lote come entram na conta no lugar de "Falta lançar"; o lote que come produto sem estoque entra no que falta lançar; sal mineral e ureia pura não são comida ("Só pasto", com o rótulo "Comida do gado"); a comida guardada que nenhum lote come ganha aviso e os dias estimados; palma no campo entra na lotação; o estoque que acabou pela conta mostra "Já acabou" com "Conferir o estoque". O consumo por animal sai do estoque com os animais de cada período do histórico do lote (`ServicoEstoque.PeloTamanhoDoLote`: a conta volta dos animais de hoje desfazendo cada mudança, então a morte lançada com um dia de antes fica no lugar certo). Na edição do lote, a quantidade que muda pede o motivo: `mudou` (entrou ou saiu gado, com o dia em `quantidadeMudouEm`, não antes da chegada do lote) ou `corrigiu` (o número estava errado: `lote_alteracao.correcao`, não divide o consumo, aparece como "Quantidade corrigida"). O histórico mostra a quantidade como o lote estava no dia. | `motivoQuantidade` e `quantidadeMudouEm` em `PUT .../lotes/{loteId}`; `quantidadeMudaDesde` em `.../lotes/{loteId}/editar`; `jaAcabou` nas fontes de `.../autonomia` |
| — | Pergunta de um toque sobre a comida do lote (depois da paridade) | 0 | **Feito** (migration 0115): no lugar do "Lance o que o lote come", o lote sem comida lançada ganha "O que o lote X come no cocho hoje?" com o suplemento de cocho que outro lote come ("Proteico-energético, o mesmo do lote Bezerros", até 3), "Outra comida" (abre o "O que ele come") e "Nada no cocho, só pasto" (`lote.so_pasto_desde`: o lote sai do que falta lançar até começar a comer no cocho). O lote numa comida de cocho sem proteinado, com outro lote no proteinado, ganha "Quando acabar, ele passa para outra comida?" (`lote_troca_de_comida`: a troca combinada, com a mesma quantidade por animal do outro lote, ou a recusa). A conta do suplemento passa a dizer "Só com o lote Bezerros. Com o lote Garrotes comendo também: cerca de N dias, até DATA" (o lote entra quando a comida de agora acaba pela conta do estoque); na linha da ração que acaba, "Quando acabar, o lote Garrotes passa para…"; o cartão do Início traz a versão curta. Quando a comida de agora acaba pela conta (ou 7 dias depois, sem o estoque dela), "O lote já passou de ração para proteico?": "Sim, desde hoje" encerra a ração e começa o proteico; "Ainda não" pergunta de novo em 5 dias (`ServicoComidaDoLote`). Quem só lê não recebe perguntas. | `GET .../comida-dos-lotes/perguntas?loteId=`; `POST .../lotes/{loteId}/comida/resposta` (`resposta`: igual, soPasto, trocar, naoTrocar, acabou, aindaNao); `troca` nos lados da `resposta` de `.../autonomia` |
| — | Até quando aguenta sem chuva no Início (depois da paridade) | 0 | **Feito**: o Início traz os mesmos dois quadros da tela da seca (comida e água: os dias, as datas, a nota e a cor de cada situação) num cartão da largura toda, no lugar do número "Comida para o gado"; a linha de baixo traz a troca combinada e a comida guardada, e o cartão abre a tela da seca. Sem animais, fica o número com o convite para cadastrar lote. | `semChuva` (`lados`, `rodape`, `link`) em `.../inicio` |
| — | Dados das telas para o front (lote 1 das pendências do `rebrota-front/docs/PENDENCIAS-API.md`) | 0 | **Feito** (sem migration): o CORS expõe o `Content-Disposition` (o nome do arquivo baixado); `semSinal.naoDeuEnviar`, `semSinal.tentarDeNovo` e `saude.verSaudeDoRebanho` no arquivo de frases; `tipo` (`sucesso`, `aviso`, `info`) no `AvisoDto`, com a cor do protótipo em cada `TempData.Avisar` (o front não lê mais o texto); `hoje` nos DTOs que limitam ou escrevem datas (retrato da consulta, custos fixos, relatório de gastos, alimento e começar do confinamento, protocolo, dia das cotações); os dados que o front tirava de texto ou de outro pedido: `horaDePesar` no plano da engorda, `diaDoCiclo` e `etapa` no trato do dia, `nome` do agente nas aberturas, `enviadoPorNome` e `pedidoEm` nas notificações, `arrobaHoje` em "É uma boa compra?", `categoria` na pesagem, no leite do lote e nos lotes da divisão, `tipo` e `reservaLegal` nas áreas da divisão e do cadastro de lote, `quantidade` nos lotes da saúde, `saldoKg` nos produtos do lançamento do estoque, o link "Ver a saúde do rebanho" quando o lote acaba na saúde; e o acesso de cada tela no DTO dela (`soLeitura`, `emNomeDe` e, nas telas do gado da fazenda, `fazenda`) | campos novos nas respostas de `.../lotes/{loteId}` (`detalhe`, `famacha`, `agua`, `animais`, `comparar`, `guia`, `pesagem`, `leite`), `.../gado/vendas`, `.../gado/compra`, `.../gado/suplemento`, `.../gado/reproducao` (+ `estacao`, `diagnostico`), `.../leite` (+ `vendas`), `.../agua/represas/nova`, `.../agua/represas/{id}/ponto`, `.../dividir`, `.../gado/novo`, `.../saude/registro`, `.../estoque/movimentos/{tipo}` e nos avisos |
| — | Decisões das pendências (20/12/2026) | 0 | **Feito**: o `Textos/frases.pt-BR.json` passa a ser a fonte única das frases também do front (o `rebrota-front` copia com `npm run frases`; as 277 frases que só o front tinha entraram aqui, e a API ignora as chaves que não usa); `Divisao:AprovacaoAutomatica` ligada no `appsettings.json`, como no protótipo (a parte nova já sai aprovada; a área técnica ainda vê e desfaz). Ficam como estão: a área responde 404 ao administrador e ao suporte de fora da fazenda, sólidos negativos são recusados na qualidade da água e o "Consultar de novo" com erro volta como aviso | `appsettings.json` (`Divisao`), `Textos/frases.pt-BR.json` |
| — | Dados das telas para o front (lote 2 das pendências do `rebrota-front/docs/PENDENCIAS-API.md`, 20/12/2026) | 0 | **Feito** (sem migration): o OpenAPI traz as listas `required` (filtro `ObrigatoriosNoOpenApi`: o não anulável é obrigatório; o anulável e o parâmetro com valor padrão, não), e o front gera `nome: string` no lugar de `nome?: string | null`; as datas da área técnica em `Formatos.Instante`, como no protótipo; os números de regra que o front repetia (`regraDoPulso`, `regras` do portão da previsão, `diasSemAtualizar`, `maximoFotos`); `hoje` em despesas, atividades, separar pastos, painel do suporte e pedido de dados; o dono da fazenda (`donoNome` no acesso, na equipe e na escolha do suporte); `tarefas` e `aConferir` em "Minhas fazendas"; `regua` no cartão do pasto; `frasePrincipal`, `acao` e `dataUltimaFoto` no "Antes da divisão"; `acao` no detalhe do pasto; as frases do "O que mudou" (`seta`, `nomeDaMudanca`, `resultado`, `titulo` do grupo, `explicaVerde`); `tamanhoA`/`tamanhoB` nas divisões feitas; `faseNome` dos protocolos na escolha; `limites` na dieta e `parcelaAlimentacaoPct`/`cmsPctPv` na engorda (o front não lê mais `.../confinamento/numeros`), com os problemas da dieta um por linha; `tipoNome` na estrutura da manutenção; `coordenadas` nos pontos e no local da consulta; `ultimaFonte` no dia das cotações; `tarefas`/`areaHa`, `motivo` do portão, `naoBatem`, `tarefasCalculadas` e `tarefasArredondadas` na área técnica; o aviso da senha nova diz "a senha temporária abaixo", como no protótipo | campos novos nas respostas de `GET /fazendas` e `/fazendas/{id}`, `.../equipe`, `.../pastos` (+ `mudou`), `.../areas/{id}`, `.../dividir`, `.../lotes/{id}/racao`, `.../confinamento/dieta`, `.../confinamento/engordas/nova` (+ `editar`), `.../manutencao/*`, `.../melhorias/*`, `.../custos/despesas`, `.../historico/atividades`, `/consulta/*`, `/suporte` (+ ficha do acesso), `/notificacoes/dados/{id}` e `/admin/*`; `Configurations/ObrigatoriosNoOpenApi.cs` |
| — | Pequenos do front (lote 3 das pendências do `rebrota-front/docs/PENDENCIAS-API.md`, 20/12/2026) | 0 | **Feito** (sem migration): a fazenda do pasto, do lote e do animal por pedido curto (`OndeFicaDto`: `fazendaId` e `represa`), com as mesmas regras das telas (quem não abriria a tela recebe 404; a represa também para o admin comum); o endereço do gasto parecido já lançado no erro (`campos["outroGasto.link"]`, o `jaNasContas.Link` do protótipo); o "já tem trato nesse dia" do lançamento novo como recusa de campo (400 com `campos.data`; o 409 ficou para "outra pessoa corrigiu antes"); a lista das criações sem login, na ordem do protótipo; `termoPendente` no `UsuarioDto` (login, renovação e `/auth/eu`), para o front não pedir o termo a cada entrada | `GET /api/v1/areas/{areaId}/fazenda`, `/lotes/{loteId}/fazenda`, `/animais/{animalId}/fazenda` (`OndeFicaController`); `GET /api/v1/cadastro/criacoes` (sem login, limite público); `UsuarioDto.TermoPendente` (`SessoesDaConta.DtoAsync`); `DespesaCommandHandlers` e `TratoCommandHandler` |
| — | Avisos que faltavam no sino e aviso com o app fechado (pendências do `rebrota-front/docs/PENDENCIAS-API.md`, 20/12/2026) | 0 | **Feito** (migrations 0116 e 0117). Sino: dose de saúde atrasada, lote sem vacina lançada há mais de um ano (a regra do calendário), pasto muito mais seco que o normal (caatinga fora) e represa baixa (atenção ou acabando), uma vez por item: `aviso_em_aberto` guarda o item da situação em aberto (pasto e represa), e o aviso novo só vem quando a situação passa e volta; dose e vacina têm a chave pela dose e pela última vacina. Do "O que merece sua atenção?" só entrou o que o sino não avisava. Aviso com o app fechado, na web: Web Push com o par VAPID nosso (`gerar-chaves-push`; a privada só em `WebPush__ChavePrivada`, nos segredos), cifra do RFC 8291 (`aes128gcm`) e VAPID do RFC 8292 feitos com o .NET (sem pacote: o `WebPush` só tinha a cifra antiga); `aparelho_push` (até 10 navegadores por pessoa, só serviços de push conhecidos) e `notificacao.push_em` (cada aviso sai uma vez; os antigos contam como mandados; o que não sai em 6 horas fica só no sino). O app instalado (Firebase) fica para a fase do app | `GET /api/v1/aparelhos/chave`, `POST /api/v1/aparelhos`, `DELETE /api/v1/aparelhos?endpoint=` (`AparelhosController`); `Jobs/EnvioDePush` (com `Rotinas:Ligadas`); `AvisosDoSino` no `GeradorDeNotificacoes` |
| — | Época das chuvas de cada fazenda (depois da paridade, 28/12/2026) | 0 | **Feito** (sem migration): a época sai da chuva da própria fazenda (`EpocaDasChuvas`, pelo menos 6 anos completos) no lugar de outubro a abril para todos; onde a chuva se espalha pelo ano, o app diz isso e usa os meses mais secos. Seguem a época: o começo das chuvas e os anos, a comida até a chuva, a chance de faltar, os cenários, o calendário, a dica de vedar, o aviso da ureia e o pasto que perde força. Regra, teste e fontes em `docs/estudo-epoca-das-chuvas.md` | `epoca` (`resumo`, `explicacao`) em `.../chuva` |

## Onde paramos (para retomar em outra conversa)

Situação em 12 de dezembro de 2026, branch `claude/kind-wright-lxy7aj` (a partir do main com o PR 1):

- **Feito:** todas as áreas da tabela, 0 a 18 (Conta, Fazenda, Área, Gado, Animal, Chuva, Saúde, Estoque, Manejo,
  Calendário/Histórico/Notificações, Custos, Manutenção, Melhorias, Autonomia, Simulador e Mercado, Confinamento, Crédito,
  Cadastro pelo CAR com o criar acesso, Consulta por CAR e pela localização, Área técnica, Painel de suporte), e a lista de telas do sem sinal
  (`GET .../sem-sinal`).
- **Conferência final (12/12/2026):** cada tela do protótipo foi cruzada com as rotas daqui, ação por ação (os 344
  `OnGet`/`OnPost` das 130 telas; as rotas daqui são 364). O Core, as migrations e o pipeline batem com o protótipo. A
  última lacuna era o "O que você cria?" depois de entrar (`conta/criacao`), já feito. Não falta nada do back-end.
- **Rotinas:** todas as rotinas em segundo plano do protótipo já estão em `Jobs/` (`Rotinas:Ligadas`, desligada por
  padrão e ligada em produção pelo `render.yaml`); ver a seção abaixo.
- **Virada:** o `render.yaml` já liga as rotinas e traz o pipeline (`rebrota-recortes`, `rebrota-carga-sigmine`,
  `rebrota-job-satelite`); o que falta é à mão no Render (seção "Virada").
- **Testes:** `dotnet build Rebrota.slnx` sem avisos; `tests/Rebrota.Api.Tests` com 120 testes passando;
  `tests/Rebrota.Core.Tests` com 1534 passando (com o banco de teste ligado, nenhum pulado).
- **Próxima a migrar:** nada do protótipo falta na API (telas, rotinas e pipeline). A virada já está preparada no
  `render.yaml`; faltam só os passos à mão da seção "Virada" (no fim), quando o rebrota-front estiver no ar.

Para retomar:

1. Clonar `vinimatos/rebrota-back` (branch acima) e `vinimatos/pasto-satelite` (só leitura, a referência). Ler o
   `AGENTS.md` daqui, sobretudo "Rota nova (passo a passo)".
2. Testes com banco: PostgreSQL com PostGIS local (`service postgresql start`) e
   `REBROTA_TESTE_BANCO="Host=localhost;Username=rebrota;Password=rebrota_dev;Database=postgres"`.
3. Uma área (ou parte dela) por commit: PageModel do protótipo → consulta/comando + handler + controller + request;
   teste em `tests/Rebrota.Api.Tests/<Area>ApiTestes.cs`.
4. O que os testes genéricos cobram de toda rota nova:
   - `RotasDeLeituraTestes`: todo GET responde 200 ao dono com dado de verdade. Parâmetro de rota novo entra em
     `Cenario.Valor`, e o dado que a rota lê entra em `Cenario.MontarAsync`. Se dois parâmetros de mesmo tipo
     apontam para coisas diferentes, use nomes diferentes (ex.: `loteLeiteId` para o lote de leite).
   - `RotasDeGravacaoTestes`: manda `{}` a toda rota de gravação; lista no request é anulável e o handler aguenta nulo.
   - O SICAR nos testes é o `SicarDeTeste` (`api.Sicar.Guardar(imovel)`, `api.Sicar.ForaDoAr(codigo)`): nenhum teste
     pergunta ao cadastro oficial de verdade.
   - Erros por campo vêm em `campos` (chaves em camelCase).
   - O "Criar meu acesso" (`POST api/v1/cadastro`) tem o freio de 5 contas e 20 códigos de convite por IP por hora.
     Teste que cria conta usa `api.ClienteDeFora()` (um IP só dele pelo `X-Forwarded-For`) e `api.ConviteAsync()`.
   - Testes de arquitetura: rota que grava é `Gravar` ou `SoDono` com a `Trilha` (o texto do `OQueFez` do protótipo);
     GET nunca `Gravar`; resposta sem tupla nem delegate (record do domínio com tupla vira DTO).
5. Ao terminar a área, marcar a linha da tabela acima com as rotas.

## Encontrado na migração (a decidir)

- **Apagar de vez um lote** (decidido): saiu a rota `POST .../lotes/{loteId}/apagar-de-vez` e o `podeApagarDeVez` da
  ficha, a pedido do responsável. Lote não se apaga, nem pelo suporte: o produtor encerra e o histórico fica. A função
  `apagar_lote_de_vez` (0015) continua no banco, sem nada na API que a chame.
- **Trilhas que o protótipo não nomeava** (caíam em "gravou em /Pagina"): aqui ganharam um texto próprio, no mesmo
  estilo ("lançou um registro de saúde"; nos gastos, "lançou ou corrigiu uma ida à fazenda", "salvou ou corrigiu um
  caminho da ida à fazenda"; na área 12, "mediu o capim de um pasto", "guardou um cenário do simulador", "pediu os
  avisos do mercado"...; no crédito, "marcou um documento do crédito" e "desmarcou um documento do crédito").
- **Tela que o protótipo desviava com aviso** (abrir o formulário de uma engorda que já começou, começar a que já
  começou, comparar a que não está planejada) responde 409 com a frase do aviso. O trato do dia de uma engorda que não
  está em andamento responde 200 com `semTrato` (a frase) e `trato` nulo, porque o vaqueiro chega nele pela lista do
  confinamento. A entrada do lote fora de andamento também é 409 (o protótipo só avisava "Não salvou"). No sino, a
  resposta a um relatório do CAR ou pedido de dados já respondido é 409 com a frase "já respondido" (o protótipo voltava
  para os avisos com ela).
- **Cadastro pelo CAR:** a busca recusada (não achou, fora do ar, cancelado, já cadastrado, muitas buscas) responde 200
  com a frase em `recusa`, como a tela mostrava; o cadastrar recusado responde 409. O `marcadoEm` do celular sem sinal não
  vem para a API: o front sabe de qual busca guardada é a resposta e usa o `guardar`. O aviso de "em análise" sai na
  própria resposta do criar acesso (o protótipo levava o login pelo TempData para a tela seguinte).
- **Consulta sem o perfil:** o protótipo respondia 404 (`FiltroConsulta`); aqui a política `consulta` responde 403,
  como as políticas `admin` e `suporte`. O ponto que já virou consulta responde 200 com o link em `consulta` (o protótipo
  ia direto para o relatório).
- **Dieta final da engorda com o que impede:** o protótipo mostrava a lista abaixo dos alimentos; aqui ela vem no campo
  `dieta` dos erros, numa frase só.
- **Área técnica, fazenda:** no protótipo, conferir de novo e tirar da equipe quem já saiu só voltavam para a tela;
  aqui respondem com `jaRegistrado`. Pôr na equipe quem já está nela também (antes da validação). O aviso do KML com
  `Aviso` do banco (o "Aviso" amarelo do protótipo) vem com o mesmo texto no `detalhe`, sem um tipo à parte.
- **Nota do clima apagada:** o `RepositorioClima.ApagarAsync` (Core) apaga de verdade (`DELETE`), como no protótipo; foge
  da regra de exclusão lógica. Ficou igual; a decidir se vira "encerrar" ou ganha um `excluida_em`.
- **"Buscar agora" das cotações:** roda já nesta API (é um pedido do administrador, não a rotina do dia), pelo
  `BuscaDeCotacoesAgora`. Até a virada, se o protótipo também buscar, a busca recusa abrir outra rodada enquanto uma
  da mesma fonte está executando e a gravação não duplica cotação; ainda assim, use o botão de um lado só.
- **Suporte, mudar o papel na equipe:** o `TrocarPapelAsync` (Core) fecha o vínculo e abre outro, com outro id; o front
  precisa reler o acesso antes de mudar ou tirar de novo (o id antigo responde 404).
- **Termo de uso:** o protótipo redirecionava para `/conta/termo`; aqui a rota responde 403 com "Aceite o termo de uso
  para continuar." (o front leva à tela do termo), e o aceite pede a versão lida: se o termo mudou nesse meio-tempo, 409.

## Servidor do CAR instável (12/12/2026)

O `geoserver.car.gov.br` (WFS do SICAR, usado no cadastro pelo CAR e na consulta) passou a derrubar a conexão logo
depois de abrir, sem responder, também a partir de uma conexão comum no Brasil: não é bloqueio do Render nem defeito do
Rebrota. Feito aqui (vale para o rebrota.app só depois da virada, porque hoje ele roda o protótipo):

- O cliente do SICAR e o dos temas do CAR pedem de novo quando a conexão cai sem resposta: 3 tentativas ao todo
  (`ConsultaCar:TentativasCar`), com pausa de 1 s e depois 2 s (`ConsultaCar:SegundosEntreTentativas`). Demora e erro
  com resposta do servidor não se repetem.
- Toda falha de fonte vai para o log (evento `FonteFalhou`), com o serviço, a tentativa e o motivo técnico; antes, o
  motivo era descartado e o log do Render não mostrava nada.
- As frases `foraDoAr` (cadastro) e `sicarForaDoAr` (consulta) dizem que o problema é no serviço do governo.

Ideia avaliada: uma cópia dos imóveis do CAR no banco (perímetros dos estados com fazenda, como a carga do SIGMINE),
para a busca por número e por GPS funcionar com o SICAR fora do ar.

Medição da Bahia (12/12/2026). Com o SICAR fora, foi feita na cópia pública do `AREA_IMOVEL` em GeoParquet no Source
Cooperative (`tristangruppwri/cadastral/brazil-car-area-imovel`, 8,45 milhões de imóveis do Brasil, dados de agosto de
2026, sem licença publicada pelo SICAR):

- 1.297.677 imóveis com código `BA-` (1.296.113 IRU, 903 AST, 661 PCT; 2.789 cancelados).
- Desenhos: 388 MB em WKB (média de 299 bytes por imóvel, mediana 173, maior 412 KB).
- Carregada uma amostra aleatória de 15.498 imóveis no PostGIS (código, tipo, cancelado, município, área e o desenho em
  EPSG:4674, com chave no código e índice GiST): 539 bytes por imóvel com os índices. **Bahia inteira: cerca de 0,7 GB.**
- Simplificar o desenho a ~1 m (`ST_SimplifyPreserveTopology` com 0,00001°) só baixa para 490 bytes (cerca de 0,64 GB).

**Decidido (12/12/2026): não carregar cópia do CAR no banco.** Sem despesa e sem aumentar o banco (o Neon do protótipo
já tem 441 MB). Com o SICAR fora, vale o que já existe: a frase diz que o problema é no serviço do governo, o celular
guarda a busca (o número ou a localização) e busca de novo quando a tela abre, e a API tenta 3 vezes antes de desistir.
Se um dia for preciso, a opção mais barata é carregar só os municípios atendidos (~1,7 MB por município da Bahia).

### Troca para o GeoServer da consulta pública (13/12/2026)

O `geoserver.car.gov.br` não voltou: falha também no navegador (a conexão segura nem abre). O governo pôs no ar a consulta
nova (`consulta.car.gov.br`), cuja busca passa por captcha, mas o GeoServer dela é público e sem captcha (o Rebrota já o
usava para as camadas temáticas). O cliente do SICAR passou a usá-lo:

- Endereço `https://consulta.car.gov.br/geoserver/consulta_publica/wfs`, camadas `mv_iru`, `mv_ast` e `mv_pct` (imóvel
  rural, assentamento, povos e comunidades tradicionais; o Brasil inteiro em cada uma), pedidas juntas com o mesmo filtro.
  As `mv_` trazem a área declarada, os módulos fiscais com as casas, o código do município e a data de inscrição (as `iru`,
  `ast` e `pct` sem `mv_` não têm a área e arredondam os módulos).
- A busca pelo GPS filtra o retângulo (`BBOX(geom, …)`, latitude primeiro, como antes) e a UF (`uf='BA'`).
- O leitor aceita os nomes de campo dos dois serviços (`nu_area_imovel`/`area`, `situacao_analise`/`condicao`,
  `modulos_rurais`/`m_fiscal`, `idt_municipio`/`cod_municipio_ibge`, `dat_atualizacao`/`data_atualizacao`).
- Configurável, para voltar ao antigo sem mexer no código: `ConsultaCar__UrlSicar`, `ConsultaCar__CamadasSicar`
  (`{uf}` vira a sigla) e `ConsultaCar__CampoDesenhoSicar` (o antigo: `…/geoserver/sicar/wfs`, `sicar:sicar_imoveis_{uf}`
  e `geo_area_imovel`).
- Conferido com pedidos de verdade (13/12/2026): pelo número, 1,2 s; pelo GPS, 0,4 s; CAR inexistente, "não achado".

### Plano B: cópia dos perímetros em arquivos (13/12/2026)

Para a busca do imóvel não depender só do serviço de mapas, há uma cópia dos perímetros do CAR **fora do banco**: um
arquivo compactado por município num bucket privado (Lightsail, São Paulo), gerado pelo `pipeline/gerar_copia_car.py` a
partir dos GeoPackage oficiais de "Perímetros dos Imóveis" (`consulta.car.gov.br/geoservices`, baixados à mão uma vez
por mês: o site pede captcha, e não se automatiza isso). Começa pelos 9 estados do Nordeste.

Primeira carga (base de 13/12/2026, 8 UFs; falta o MA): 3.117.910 imóveis, 471,6 MB no bucket (BA 1.336.733 imóveis e
200,6 MB; PE 67,5 MB; CE 61,2 MB; PI 41,0 MB; PB 40,3 MB; AL 22,8 MB; SE 21,5 MB; RN 16,8 MB), a partir de 1,5 GB de
GeoPackage. Conferido com o serviço de mapas simulado fora do ar: pelo número, 1,9 s; pelo GPS, 1,4 s; UF sem cópia,
a frase de sempre.

- `SicarComCopia` (o `IClienteSicar` registrado) pergunta ao serviço de mapas e só vai à cópia (`CopiaCar`) quando ele
  não responde. Pelo número: o arquivo do município que o código diz. Pelo GPS: o `municipios.json` da UF escolhe os
  municípios cujo retângulo toca o da busca, e o retângulo de cada imóvel filtra antes do PostGIS.
- Se a cópia não tem a UF, o município ou o imóvel, vale a falha do serviço de mapas (a frase de sempre): a cópia pode
  ser mais velha que um CAR novo, então não diz "não achado".
- Os arquivos baixados ficam na memória da API por 6 horas (até 40, compactados).
- Configuração: `ConsultaCar__UrlCopiaCar` (o endereço do bucket). Vazio: sem plano B, como antes.
- **Bucket privado (14/12/2026):** só a API lê. Com `ConsultaCar__ChaveCopiaCar` e `ConsultaCar__SegredoCopiaCar` (uma
  chave do bucket, por variável de ambiente), cada pedido vai assinado com a Signature Version 4 da AWS
  (`AssinaturaS3`, sem o SDK; conferida com o exemplo "GET Object" da documentação da AWS); a região fica em
  `ConsultaCar__RegiaoCopiaCar` (padrão `sa-east-1`). O script envia os arquivos como privados, e o bucket fica em
  "All objects are private". Sem a chave, o bucket responde 403 e vale a falha do serviço de mapas. Um 403 com a chave
  configurada não fica guardado, para voltar a valer assim que a chave for corrigida.

## Rotinas em segundo plano (todas em `Jobs/`, ligadas em produção pelo `render.yaml`)

Estas rodavam dentro do protótipo (`BackgroundService`). Estão aqui, em `Jobs/` (como no ClinicCloud), iguais às
de lá, mas **só uma das duas aplicações** pode rodá-las, para não buscar e gravar em dobro. Por isso todas são
registradas só com `Rotinas:Ligadas = true`. O padrão é `false` (no `appsettings.json`); o `render.yaml` liga
(`Rotinas__Ligadas=true`), e por isso os serviços do protótipo saem do ar antes (ver "Virada").

- `RotinaDeCotacoes` (SEAGRI-BA, B3, AgroDoc), registrada em `AddMercado`.
- `BuscaPrevisao` (previsão do tempo de 16 dias pela Open-Meteo, a sazonal uma vez por semana e a do MET Norway a cada
  6 horas, só com `Previsao:Contato`). Continua valendo `Previsao:Ligada` (padrão `true`), como no protótipo, e as
  chaves `Previsao:Url`, `Previsao:UrlSazonal`, `Previsao:UrlMet` e `Previsao:MetLigada`. Os dois clientes nomeados
  (`open-meteo` e `met-norway`) ficam sempre registrados.
- `GeradorDeNotificacoes` (sino, de hora em hora: o que mudou na fazenda, os avisos do estoque de ração — acaba em 30, 15 e 7 dias, acabou, mínimo e validade das compras, também por e-mail para quem pediu em `POST/DELETE ./estoque/avisos/email` — e os avisos do mercado de quem pediu).
- `LimpezaDeAcessos` (uma vez por dia: o histórico de acessos com mais de 6 meses e, aqui, também a `sessao_api`
  vencida há mais de 6 meses, com `RepositorioSessoesApi.ApagarVencidasAsync`).
- `RecalculoDaFaixaNormal` (a cada 15 minutos, depois do job do satélite, e na virada do ano; em seguida gera as notificações das fazendas com foto nova, para o aviso não esperar a hora).

As quatro últimas são registradas em `AddRotinas` (`DependencyInjectionConfig`). Cada uma tem um método público com uma
rodada (`BuscarAsync`, `GerarAsync`, `LimparAsync`, `RecalcularAsync`), que os testes (`RotinasApiTestes`) chamam à mão.

Os clientes das fontes públicas estão no Core. Os do mercado (SEAGRI, B3, AgroDoc) já estão registrados com o
`AddHttpClient` (`AddMercado`, em `DependencyInjectionConfig`), e os do CAR (`ClientesConsultaCar.cs`, com a
`ConsultaPorCar`, a `ConsultaPorLocal` e o `LimiteCadastro`) em `AddConsultaCar`.

## Passagens com nuvem (16/12/2026)

"Foto do satélite de 8 de dezembro (há 8 dias)" parecia o sistema parado: o Sentinel-2 passou na Campo Formoso em 10 e
13 de dezembro, mas a nuvem cobriu a fazenda (1% e 9% limpa; a leitura só vale com 80%). O banco não sabia dessas
passagens: área sem pixel limpo fica sem leitura, e cena com mais de 60% de nuvem nem era buscada.

- **Banco:** `passagem_satelite` (migration 0105), uma linha por fazenda e cena.
- **Job:** busca as cenas com qualquer nuvem, lê só as com até 60% (como antes) e grava a passagem das que conferiu
  (lidas sem erro, agora ou antes, ou com nuvem demais). Cena com erro não conta. Rodado de verdade na Campo Formoso
  (15/11 a 16/12): 11 passagens, das quais 3 com mais de 60% de nuvem, que antes ficavam invisíveis.
- **API:** `GET .../pastos` traz `resumo.nuvensCurta`, o chip ao lado da foto ("Nublado em 10 e 13 dez"; com mais de
  3, "Nublado em 5 passagens"), e `resumo.fraseNuvens`, o que ele explica ao tocar ("O satélite passou em 10 e 13 de
  dezembro, mas as nuvens cobriram a fazenda. Vale a última foto boa."). Nulas quando o satélite não passou depois da
  foto. Regra em `LeituraDoPastoService.Nuvens`, frases em `foto.nuvemCurta*` e `foto.nuvemUma/Varias/Muitas`. O chip da
  foto ficou curto também ("Foto do satélite: 8 dez · há 8 dias"), em "Meus pastos" e no detalhe da área.
- **Front:** os dois chips lado a lado em "Meus pastos"; tocar no da nuvem abre a frase (branch `claude/aviso-das-nuvens`
  do rebrota-front).
- Só o job deste repositório (`rebrota-job-satelite`) grava as passagens: enquanto o `pasto-job-satelite` do protótipo
  for o que roda, a frase não aparece. Na primeira rodada do job novo, as passagens dos últimos 20 dias entram juntas.

## Landsat no job diário (16/12/2026)

O job (`rebrota-job-satelite`) passa a ler o Landsat 8 e 9 junto com o Sentinel-2: mais fotos boas na época de chuva,
sem o envio do arquivo do script.

- **Banco:** `ajuste_satelite` (migration 0106), a reta Sentinel-2 = a + b × Landsat de cada fazenda, por índice.
- **Job:** fazenda sem reta lê o Landsat desde 2018, mede a reta contra as leituras do Sentinel-2 do banco (a conta do
  `harmonizar.py`, 15 pares ou mais), grava a reta e as leituras já na escala do Sentinel-2. Depois, só as cenas novas
  com a reta guardada. Com poucos pares, o Landsat fica de fora e o job mede de novo depois de um mês. Catálogo do
  Landsat fora do ar: o Sentinel-2 é gravado e o "lido até" não anda. Leitura que veio pelo arquivo não é trocada. As
  passagens do Landsat entram no aviso das nuvens.
- **Rodado de verdade na Campo Formoso** (cópia do banco local): 149 cenas do Landsat de 2018 a 2026 em 97 s; reta do
  NDVI −0,112 + 1,085 × Landsat com 23 pares (o script mediu −0,116 + 1,087), erro típico entre os satélites de 0,075
  para 0,015. Num banco sem o Landsat, o job gravou as mesmas 179 leituras do arquivo do script (diferença média de
  0,003 no NDVI, mesma validade). Em 2024 e 2025, os dias com foto boa da Área aberta passam de 18 para 24 (na época de
  chuva, de 7 para 12); os da Caatinga, de 24 para 35 (de 8 para 12).
- **API e front:** nada muda. A faixa normal, "o que mudou" e o aviso "Mais fotos do seu pasto" já tratavam o Landsat
  do arquivo (o Sentinel-2 vem antes no mesmo dia).
- **Rotina:** as leituras do pasto não precisam mais do envio do `serie_cenas.csv` (o job grava os dois satélites). O
  `analisar_fazenda.py --landsat` continua no mês para o `prever_pasto.py`, que lê o `serie_cenas.csv`, e para os anos
  de 2013 a 2017 (o job começa em 2018).

## Base da ANM só dos estados com fazenda, todo dia (16/12/2026)

O banco de produção tinha a base da ANM dos 27 estados (369 dos 399 MB) com fazenda só na Bahia. O
`carregar_sigmine.py --das-fazendas`, rodado à mão, deixou só a Bahia: o banco foi para 51 MB.

- **Rotina:** o cron `rebrota-carga-sigmine` passa de semanal a diário. A UF de fazenda nova de outro estado é
  carregada na rodada seguinte (no dia seguinte ao cadastro, não mais até a outra segunda); as que já têm base são
  baixadas de novo só com 7 dias ou mais; as UFs sem fazenda saem. Rodada sem nada a baixar termina em segundos.
- **Testes:** `pipeline/test_carregar_sigmine.py`, com banco de verdade e o download simulado.
- Nada muda na API, no banco nem no front.

## Ficha da água e medida do sal (16/12/2026)

A tela Qualidade da água (`GET .../agua/qualidade`) passa a ter, além do laudo do laboratório, o que o produtor vê e
mede sem técnico, sempre com o que fazer e o porquê tirados de documento da Embrapa (os links vêm em `referencias`):

- **Ficha da fonte** (`PUT .../agua/qualidade/ficha`, uma por fonte por dia, em `ficha_fonte_agua`): o gado entra na
  represa, a cor da água, bicho morto, o bebedouro (limpo, sujo, não tem), o piso em volta e a sombra. As perguntas e as
  respostas vêm da API (`perguntas`); cada resposta ruim vira um aviso (`fichas[].ficha.avisos`), o bicho morto primeiro
  e marcado como urgente. Base: Embrapa, "Água na pecuária", cap. 5 (cercar a represa, bebedouro, piso áspero, água
  sanitária 1:32 por 15 minutos, sombra, botulismo, alga na seca, até 9% mais ganho no bezerro com água boa).
- **Medida do sal** (`POST .../agua/qualidade/sal`, `DELETE .../agua/qualidade/sal/{medidaId}`, em `medida_sal_agua`):
  a leitura do medidor de bolso como apareceu na tela, em µS/cm, mS/cm (= dS/m) ou ppm (= mg/L). A faixa é da tabela da
  Embrapa Semiárido: Runyan e Bader para a condutividade, Bagley e outros para os sólidos, cada uma com a frase da sua
  fonte. Mostra também a troca aos poucos e os lotes de vaca, novilha e bezerro que bebem ali quando a tabela pede
  cuidado com vaca prenhe, vaca dando leite e animal novo. Sem sinal: `envio`.
- **Pastos longe da água** (`longe`): a parte de cada pasto a mais de 300 m da represa ou da fonte e do bebedouro
  marcados no mapa, calculada no PostGIS. Parte menor que 1 tarefa ou que 5% do pasto não aparece.
- Banco: migration `0107_ficha_e_sal_da_agua.sql` (a fonte tem de ser da fazenda, conferido por gatilho; a medida não se
  apaga). Testes: `QualidadeAguaTestes`, `QualidadeAguaNoBancoTestes` e dois em `AguaApiTestes`.
- O laudo do laboratório continua como veio, sem conta do app em cima. Ficaram de fora, para depois: o aviso de seca
  pelo nível da represa e o tamanho do bebedouro para o lote.

## Catálogo dos alimentos conferido com as tabelas publicadas (16/12/2026)

O catálogo (`ingrediente_catalogo`) deixa de ser o meio das faixas do documento "Gado Confinado no Semiárido Nordestino"
e passa a ter a composição das tabelas publicadas, com a fonte de cada número (migration
`0108_alimentos_conferidos_nas_tabelas.sql`; os links estão no comentário dela):

| Alimento | MS | PB | NDT | FDN | EE | De onde |
|---|---|---|---|---|---|---|
| Palma forrageira | 10,2 | 4,95 | 65,04 | 32,06 | 0,98 | Tabela brasileira (Valadares Filho et al., 2006) na Embrapa Semiárido (Pereira et al., 2007); EE: Tosto et al. (Embrapa Semiárido, 2007) |
| Silagem de sorgo | 30,82 | 6,69 | 57,23 | 61,41 | 1,1 | Tabela brasileira em "Alimentos para gado de leite" (2009); EE: Embrapa Agroindústria de Alimentos, BPD 35 (2020) |
| Feno de capim buffel | 93,28 | 4,92 | 51,5 | 77,3 | 1,4 | Tabela brasileira na Embrapa Semiárido; EE: Embrapa Semiárido, Doc. 259; **NDT do documento** |
| Milho grão moído | 87,64 | 9,11 | 87,24 | 13,98 | 4,07 | Tabela brasileira (Embrapa Semiárido, 2007, e "Alimentos para gado de leite") |
| Sorgo grão moído | 87,9 | 9,54 | 80,35 | 14,21 | 3,03 | idem |
| Farelo de soja | 88,61 | 48,78 | 81,54 | 14,62 | 1,71 | idem |
| Caroço de algodão | 90,64 | 22,62 | 81,92 | 46,04 | 18,9 | Tabela brasileira em "Alimentos para gado de leite" (cap. do caroço) |
| Ureia pecuária | 99 | 281 | 0 | 0 | 0 | Embrapa Rondônia, Doc. 167 (2020) |
| Núcleo ou sal mineral | 98 | 0 | 0 | 0 | 0 | rótulo do fabricante |

- Sai o "a validar" de todos, menos do feno de capim buffel: nenhuma tabela publicada consultada traz o NDT do feno
  (a da Embrapa Semiárido deixa o campo vazio), e ele continua o do documento (48 a 55%).
- A migration só muda o que a área técnica não corrigiu (`atualizado_em` nulo) e não mexe nas cópias das fazendas.
- A dieta-exemplo do documento continua com o mesmo resultado (só o aviso da proteína abaixo da faixa: 11,4% contra
  11,2%). Os testes da conta (`DietaTestes`) seguem com a composição do documento; `IngredientesNoBancoTestes` confere o
  banco contra a tabela acima.
- A tabela CQBAL 4.0 (UFV) só abre com CAPTCHA e não foi consultada de forma automática: o zootecnista pode conferir
  por lá o NDT do feno de buffel.

## Papéis e perfis só pelo nome (21/12/2026)

Endurecimento contra pedidos forjados (o mesmo contrato do OpenAPI, o front não muda):

- **`PapelNoSistema`** (Core): os papéis do token com números fixos, `Nenhum = 0` (o padrão de um enum em .NET cai em
  "sem acesso", nunca no de mais poder), `Produtor = 1`, `Admin = 2`, `Tecnico = 3`, `Credito = 4`, `Suporte = 5`. O
  token continua levando o nome ("Admin"); `Nenhum` nunca sai, e perfil desconhecido não recebe papel. As políticas e
  o `UsuarioAtual` conferem por `nameof(PapelNoSistema.X)`, sem texto solto.
- **Enum no JSON só pelo nome** (`EnumSoPeloNome`, para todos os enums): `"papel": 99`, `1`, `"1"`, `"Gerente,
  Vaqueiro"` (que o conversor padrão lia como a soma dos dois) e nome que não existe dão 400 com o campo, não mais
  500 no CHECK do banco. Na rota e na query, o mesmo (`EnumSoPeloNomeNaRota`: `?categoria=1` dá 400).
- Equipe da fazenda confere que o papel existe. Criar acesso pelo suporte **sem perfil é erro** ("Escolha o perfil."),
  não vira mais administrador. Pela área técnica, sem perfil continua produtor (o de menos poder).
- **`usuario.suporte` só pelo console do banco** (migração 0118): o gatilho recusa ligar ou desligar a marca, e criar
  usuário já marcado, sem `SET LOCAL rebrota.mudar_suporte = 'sim'` na mesma transação (procedimento no comentário da
  migração). Nenhum pedido nem comando tem campo `Suporte` (teste de arquitetura em `PapeisSoPeloNomeTestes`).
- Testes de ataque em `PapeisSoPeloNomeTestes`: número, vírgula e nome inventado no corpo e na query, criar sem
  perfil, token de produtor, técnico e administrador nas rotas de outro perfil (403), token com a assinatura trocada
  (401) e o gatilho do banco.

## Cotações lidas de prints (21/12/2026)

"Ler de prints" no "Lançar o dia" da área técnica (`POST api/v1/admin/cotacoes/dia/prints`, multipart `arquivos`):

- Até 5 prints de uma tabela de cotação (a do Agrolink: praça, preço, variação, atualização). O Tesseract instalado
  na imagem (Dockerfile: `tesseract-ocr` e `tesseract-ocr-por`) lê o texto, chamado como programa: sem pacote NuGet,
  sem serviço de fora, a imagem não fica guardada. Um print de cada vez, uma linha de execução, 30 s no máximo
  (`Cotacoes__Tesseract`, `Cotacoes__SegundosParaLerPrint`). Sem o programa: 409 e a tela pede para lançar à mão.
- Só PNG ou JPG pelo conteúdo, 5 MB cada, e o tamanho em pixels conferido no cabeçalho antes de ler (imagem
  pequena em bytes que diz ter 50 mil pixels de lado é recusada).
- A regra (`LeituraDePrintDeCotacao`, no Core) tira a sobra do ícone, corrige a vírgula da variação que o leitor perde
  ("24%" é 2,4%: o Agrolink sempre mostra uma casa) e monta o formulário. Não grava: quem lança é a pessoa, pelo
  `POST cotacoes/dia` de sempre. Vem desmarcada, com o motivo: a praça repetida com preços diferentes, a de outro dia
  (ou depois de hoje), a já lançada, a com o preço mais de 15% longe do último. Praça nova vem desmarcada e marcada como
  `nova`; a acompanhada que não estava no print, desmarcada com o último preço. Dois prints que se cruzam não repetem.
- A variação aparece para conferir com o print, mas não é guardada (a tabela não tem a coluna).

## Média do estado em vários anos (21/12/2026)

"Mercado do boi" ganha o bloco recolhido "Média da Bahia desde 2017" (campo `historicoDoEstado` de
`GET api/v1/fazendas/{fazendaId}/mercado`, nulo com menos de 24 meses no estado da fazenda):

- Migração 0119: `media_mensal_estado` (estado, categoria, ano, mês, preço e fonte), com a Bahia de janeiro de 2017
  a dezembro de 2026 (médias mensais estaduais da Agrolink). Os meses novos chegam pelo job local, direto no banco.
- A regra (`ServicoMediaDoEstado`, no Core): só meses até hoje; o gráfico com todos os meses do primeiro ao último (o
  que falta vem sem preço); a média de cada ano pelos meses ("2027 (até março)" no ano que não fechou); e os dois meses
  em que a arroba costumou ficar mais alta e os dois mais baixos, comparando cada mês com a média do próprio ano, só
  com 3 anos completos ou mais e diferença de 3% ou mais (abaixo disso não diz nada). Sem previsão.
- O contrato do job local com o banco (o preço do dia por praça em `cotacao_arroba` e a média do mês em
  `media_mensal_estado`) está em `docs/cotacoes-pelo-job.md`.

## Arquivo de cotações no "Lançar o dia" (21/12/2026)

`POST api/v1/admin/cotacoes/dia/arquivo` (área técnica, multipart: `arquivo` com o JSON do job, até 1 MB, e `fonte`):
grava na hora as praças com UF, dia e preço, sem conferência, e devolve o "Lançar o dia" só com as praças que vieram
repetidas no mesmo dia com preços diferentes (uma linha por preço, desmarcadas) e o campo novo `arquivo` (resumo,
detalhe, quantas lançadas e quantas repetidas). O que já está no sistema com o mesmo preço não entra de novo, e o
mesmo arquivo de novo não duplica. A regra: `ArquivoDeCotacoes` (Core); o JSON: `docs/cotacoes-pelo-job.md`.

## Virada (quando o front estiver no ar)

**Pronto neste repositório** (o protótipo não foi alterado):

- O `render.yaml` liga as rotinas na API em produção (`Rotinas__Ligadas=true`, com `Processamento__JobLeFila=true`) e
  traz as variáveis que eram do protótipo (`Previsao__Contato`, `ConsultaCar__AlertaEmail`/`AlertaSenha`,
  `ConsultaCar__UrlRecortes`/`ChaveRecortes`/`SegundosRecortes`).
- O pipeline está no `render.yaml`, com nomes novos para não se confundir com os do protótipo: `rebrota-recortes`
  (era `pasto-recortes`), `rebrota-carga-sigmine` (era `pasto-carga-sigmine`) e `rebrota-job-satelite` (era
  `pasto-job-satelite`), todos com `ConnectionStrings__Rebrota`. Os scripts em `pipeline/` são os do protótipo, só com
  a variável de conexão trocada.
- O `appsettings.json` continua com `Rotinas:Ligadas = false`: na máquina de quem desenvolve e nos testes, nada liga sozinho.

**Falta, à mão, nesta ordem** (Render e GitHub; nada disso se faz por commit aqui):

1. No Render, suspender os serviços do protótipo: a aplicação (`rebrota-app`, criada à mão), o `pasto-job-satelite` e
   o `pasto-carga-sigmine`. Daqui em diante, quem roda as rotinas e o pipeline é este repositório; com os dois no ar,
   tudo seria buscado e gravado em dobro no mesmo banco.
2. Sincronizar o blueprint deste repositório (Blueprints → este repositório → Sync, ou criar o blueprint se ainda não
   existe) e preencher o que o Render pedir: `ConnectionStrings__Rebrota` na API e nos dois crons (a mesma do Neon),
   `Previsao__Contato`, a conta do MapBiomas Alerta e as variáveis `RECORTES_*` do `rebrota-recortes` (copiar do
   `pasto-recortes`). Depois que o `rebrota-recortes` subir, pôr o endereço dele (com `https://`) em
   `ConsultaCar__UrlRecortes` da API.
3. Conferir: `/saude/banco` e `/versao` da API, a área técnica (cotações com uma busca automática do dia, "Processar
   agora" com o job novo), a previsão do tempo gravada no dia seguinte e o log da `LimpezaDeAcessos`.
4. Com tudo certo por alguns dias, apagar no Render os serviços suspensos do protótipo (inclusive o `pasto-recortes`)
   e arquivar o repositório `pasto-satelite` no GitHub (Settings → Archive).
