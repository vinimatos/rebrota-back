# AGENTS.md — Rebrota

> ASP.NET Core Razor Pages (.NET 10) · PostgreSQL + PostGIS (Neon) + Dapper + DbUp · Tailwind CSS v4 (CLI standalone)
> · Leaflet · Chart.js · three.js (só o 3D de Melhorias e obras, `wwwroot/lib/three`). Idioma único pt-BR. Visão geral, contrato com o job Python e decisões no `README.md`.

## Mapa

- `src/PastoSatelite.Core`: domínio, regras (`Servicos/`), repositórios Dapper (`Dados/`) e frases (`Textos/`). Sem tela.
  A futura API referencia este projeto; nada de ASP.NET aqui.
- `src/PastoSatelite.Web/Pages`: uma pasta por área (`Conta/`, `Fazenda/`, `Area/`, `Gado/`, `Estoque/`, `Custos/`, `Manejo/`,
  `Saude/`, `Manutencao/`, `Melhorias/`, `Credito/`, `Mercado/`, `Autonomia/`, `Simulador/`, `SemSinal/`, `Notificacoes/`, `Consulta/`, `Admin/`). Layout e partials em `Pages/Shared`. O menu da fazenda (grupos Principal, Gestão da fazenda, Acompanhamento) sai
  de `Infraestrutura/NavegacaoFazenda.cs`. A área técnica (`Pages/Admin`) usa a moldura `_LayoutAdmin` (menu lateral de
  `Infraestrutura/NavegacaoAdmin.cs`): página nova diz a seção em `ViewData["AbaAdmin"]` e o título com `_TopoAdmin`. Tela nova que pede cadastro do produtor: veja se ela entra nos primeiros passos
  (`ServicoPrimeirosPassos`, `Fazenda/PrimeirosPassos`).
  O painel do Início (`ServicoPainelGerencial`, `Fazenda/_Painel`) só repete números que outra tela já mostra, e cada
  linha abre a tela dela; conta nova de dinheiro ou de gado só com validação do responsável.
- `db/migrations/NNNN_descricao.sql`: estrutura do banco (DbUp, embutido no Web). Nunca editar um já aplicado.
- `pipeline/`: script Python que processa as imagens. A web nunca acessa o satélite; o job nunca acessa a tela.
- `tests/PastoSatelite.Core.Tests`: testes xUnit das regras.

## Convenções

- **Regra no Core, com teste.** `LeituraDoPastoService` é pura: recebe leituras, faixas e "hoje"; devolve `SituacaoArea`.
  PageModel só orquestra.
- **Texto do produtor só em `Textos/frases.pt-BR.json`.** Nada de sigla, índice ou número técnico na tela do produtor
  (eles ficam na área técnica). Exceção, por decisão do responsável: em "O que mudou" (Evolução dos pastos) o cartão
  mostra o verde medido nas duas fotos (0 a 1, duas casas, `Numeros.Verde`) e a diferença, sempre com o "O que é este
  número?" (`mudou.verdeExplica`), sem a palavra "índice" nem a sigla. Área sempre em tarefas; datas por extenso ("8 de novembro").
- **Banco:** SQL explícito com parâmetros. Enums gravados em minúsculas com sublinhado (`.Banco()`), que é como o Python
  grava. Geometria em EPSG:4674; GeoJSON sai do PostGIS (`ST_AsGeoJSON`) direto para o Leaflet; área calculada no banco.
- **Regras críticas também no banco** (CHECK, índices únicos, gatilhos): índices entre −1 e 1, leitura válida só com
  80% limpa, um processamento pendente por vez, desenho trocado apaga leituras.
- **"Hoje"** sempre por `Relogio.Hoje` (fuso da Bahia).
- **Acesso:** toda página exige login; `/admin` só para o perfil admin; `/suporte` só para o usuário marcado com
  `suporte` no banco (que também é admin); o produtor só vê as próprias fazendas e as em que é da equipe (fazenda de
  outro responde 404). Ver e gravar como produtor: `usuario.VeFazenda`/`GravaNa` (dono ou equipe; nunca compare
  `fazenda.UsuarioId` direto). Equipe (`fazenda_acesso`): gerente faz tudo menos a equipe; vaqueiro não abre as telas de
  dinheiro (`FiltroEquipe`, 404). Pasta nova de páginas com `{id}` entra nas convenções de filtro do `Program.cs`.
  Ação do painel de suporte vai para a trilha (`RepositorioSuporte.RegistrarAsync`). Nas telas do produtor, quem não é
  o dono só lê, exceto o suporte, que grava com os botões e cada gravação vai para a trilha (`FiltroSoLeitura`).
  Perfis profissionais `tecnico` (técnico de campo), `credito` (agente de crédito) e `tecnico_credito` (os dois; no login
  recebe os papéis `Tecnico` e `Credito`, `Rotulos.Papeis`; confira o papel, nunca compare o perfil): só `/consulta` (consulta por CAR,
  `FiltroConsulta`, 404 para os outros; o admin também entra e abre qualquer relatório); cada um vê só as próprias consultas, que o banco
  não deixa alterar nem apagar. Fontes públicas (SICAR, INPE, IBAMA, MapBiomas Alerta, consulta pública do CAR, INCRA, serviço de recortes) só pelos clientes de `ClientesConsultaCar.cs`, com tempo
  curto e falha virando "fora do ar" com o motivo, nunca erro na tela; nome, CPF e CNPJ de
  embargado ou autuado não se pedem nem se gravam; titular de processo minerário só se for empresa ou órgão
  (`TitularMineracao`, a mesma regra no `carregar_sigmine.py`). Fonte nova: falha nunca vira "nada encontrado"
  (`NaoFoiPossivel`), área do mapa recortada e medida no banco (`consulta_car_camada`); raster só no serviço de recortes. Consulta pela localização (`consulta_local`, `ConsultaPorLocal`): o ponto
  marcado no celular sempre se grava (comprova a visita), não muda nem se apaga, e só liga a uma consulta de quem marcou;
  o formulário é de campo (`data-sem-sinal`, campo `envio`), então sem sinal o ponto espera no celular. O relatório enviado ao produtor (`consulta_car_envio`) só chega à
  fazenda com o aceite dele e não se apaga (aceitar, recusar e retirar gravam a data); na fazenda, o texto é o de
  `carNaFazenda` (`ServicoCarNaFazenda`), sem siglas. O agente de crédito vê dados de fazenda só pela autorização do dono
  (`autorizacao_dados`, 90 dias, `ServicoAutorizacaoDados`), em `/consulta/fazenda/{autorizacao}` e nunca em
  `/fazenda/{id}`; cada abertura vai para `autorizacao_dados_leitura` (o banco recusa leitura vencida, tirada ou de parte
  não autorizada); vencida, tirada ou trocada responde 404; o admin abre qualquer uma aceita sem registrar. Só o dono
  autoriza e tira (o suporte por ele, com a trilha); nada se apaga. Parte nova do retrato entra em `ParteRetrato`, no
  CHECK do banco e em `autorizacaoDados.partes`.
- **Lançamentos (estoque de ração, custos fixos, despesas):** corrigem-se no lugar e excluem-se de forma lógica (`cancelado_em`);
  nunca `DELETE`. O gatilho grava o antes e o depois em `alteracao`, com quem fez (`RepositorioAlteracoes.DefinirResponsavelAsync`
  na transação). Cadastro leva o campo `envio` para não gravar duas vezes; correção leva a `Versao` (`Rastro.Versao`) e é
  recusada se outra pessoa corrigiu antes (`ResultadoCorrecao.AlteradoPorOutro`). Ração comprada fica só no estoque; o
  relatório financeiro (`RelatorioFinanceiro`) soma custos fixos, despesas e compras sem lançar duas vezes.
- **Corte e leite:** a finalidade é do lote (`lote.finalidade`, `FinalidadeLote`), não da fazenda. Regra nova do rebanho
  que muda com o leite (água, calor, comida, atenção) olha a finalidade; tela de dinheiro do leite começa com
  `/Gado/Venda` para o vaqueiro não abrir.
- **Formulários:** antifalsificação padrão, validação no servidor com mensagem por campo, POST → redirect → GET com
  `TempData.Avisar(...)`.
- **Sem sinal:** formulário usado na roça leva `data-sem-sinal` e a partial `_CamposSemSinal`, e grava com o campo `envio`
  (índice único ou conferência com o registro travado) para o reenvio do celular não duplicar. Texto da fila em
  `frases.pt-BR.json` (`semSinal`).

## Interface

- Pensado primeiro para o celular: letra grande (18 px base), alvos de toque com `min-h-11`, páginas leves.
- Componentes em `Estilos/app.css` com `@utility` (`botao-primario`, `campo`, `cartao`, `selo`…); todo elemento
  estilizado tem variante `dark:`; cor nunca é o único sinal (o selo tem texto).
- Tema escuro ("Farm Intelligence Dark", escolha em Minha conta): cores só pelos tokens `--fi-*` de
  `Estilos/tema-escuro.css` (ex.: `dark:bg-(--fi-card)`), nunca preto puro. Classe clara sem `dark:` ganha a cor
  escura equivalente lá; cor nova sem variante `dark:` precisa entrar nessa lista.
- Tag helpers: `<icone nome="folha" />`, `<selo valor="@situacao.Selo" />`, `<ver-mais />`.
- **Dado pendente** (falta o produtor informar algo para uma conta sair; não é risco): âmbar com o ícone de lápis
  (`SeloTagHelper.IconePendente`), `<selo ... pendente="true" />`, `texto-dado-pendente` e `bloco-pendente`
  (Estilos/app.css). Nunca uma conta com zero no lugar do dado que falta; risco de verdade fica com a cor da situação.
- **Tela limpa** (vale para tela nova e tela tocada do produtor): título claro e caminho de volta no celular; na primeira
  tela (360×740) o título, a resposta principal e a ação principal; introdução de uma linha e o resto num "Como funciona"
  recolhido; no máximo um `botao-primario` à vista, com o verbo ("Cadastrar represa"), e "Cadastrar outro" depois da
  lista; cartão fechado com o título como maior texto, o selo e até 3 linhas, o resto atrás de "Ver mais"; lista longa
  com os que pedem atenção primeiro (até 3) e "Ver todos (n)"; o mesmo pedido repetido item a item vira um bloco só com
  os nomes; formulário com os opcionais num bloco "(opcional)" recolhido que abre sozinho com erro dentro; nada se
  apaga, só se recolhe (exceção: repetição exata). No computador (lg), a grade de colunas continua.
- **Atalhos para outras telas** (Rebanho, Alimentação e estoque, Água): sempre no topo, logo abaixo do título e da
  ação principal, na grade compacta `Shared/_Atalhos` (ícone e título; dois por linha no celular, uma linha no
  computador). Nunca links soltos um embaixo do outro nem no pé da tela.
- **Ver mais / Ver menos:** `<details>` nativo (sem JS, sem sinal) com `<ver-mais />` como `<summary>` (`texto=`, ou
  `fechado=`/`aberto=`), utilitário `ver-mais` (+ vira −) e `bloco-recolhido` para a faixa inteira. Link com `#id` de um
  cartão abre o próprio `<details data-detalhe>` (app.js). Documento para imprimir usa `data-abrir-ao-imprimir`. Bloco que a pessoa escolhe abrir e deve continuar aberto na próxima visita (o "Mais informações" do Início) leva `data-lembrar="chave"` (app.js, só no celular dela). A cor do assunto no bloco recolhido vem de `data-tema` (`pasto`, `terra`, `ajuda`, `clima`; Estilos/app.css).
- **Confirmação:** cadastro novo usa `TempData.Avisar(..., destaque: new Destaque("Represa cadastrada", RestoOpcional: true))`:
  bloco com ✓ por cima da página, "Já está salvo.", some em ~3 s (CSS, também sem JS) e deixa o aviso normal. Nunca no
  "já registrado" do reenvio. Gravação que volta com `#âncora`: o aviso fica preso no alto da tela por alguns segundos
  (app.js). Depois de um cadastro, o que vem a seguir fica sob "Se quiser, complete:" (`telaLimpa.seQuiserComplete`).
- **Voltar no celular:** tela da fazenda que fica no "Mais", sem `_TopoPagina` e que não é formulário ganha do `_Layout`
  o "Voltar para o menu da fazenda" (abaixo de md). Outro destino: `ViewData["VoltarCelular"] = (endereço, texto)`.
  Rótulos dos componentes em `frases.pt-BR.json` (`telaLimpa`).
- **Filtro de lista:** `<form method="get" data-filtro-no-lugar>` com os campos `data-enviar-ao-mudar` muda a lista no
  lugar, sem sair da página: o app.js busca a tela por trás e troca só as partes `data-parte-filtro` (com `id`); sem
  JavaScript ou sem sinal, o formulário vai como antes. Parte que aparece só às vezes fica dentro de um bloco com `id`
  que sempre existe.
- JS em `wwwroot/js`, dados embutidos na página como `<script type="application/json">`.

## Antes de entregar

`dotnet build` (avisos são erros) e `dotnet test`. Para telas, rode o sistema e confira no navegador (celular primeiro).

## Não fazer

- Não adicionar pacotes NuGet ou bibliotecas JS sem combinar com o responsável pelo projeto.
- Não processar imagem de satélite na aplicação web.
- Não colocar a conexão do Neon nem senhas em `appsettings*.json`.

## Grafo do código (opcional)

Com o `graphify` instalado, para impacto entre áreas ou quando não souber o nome: `graphify callers NOME` (acha também
os testes), `graphify def NOME` ou `graphify query "<pergunta>"`. Rode `graphify update .` antes (`graphify-out/` fica
fora do git). Nome conhecido: o grep basta.
