"""
Carga da base de processos minerários da ANM (SIGMINE, dados abertos) no banco do Rebrota.

A consulta por CAR cruza o contorno do imóvel com a tabela base_mineracao_processo (migration 0061). Este script baixa o
shapefile de cada UF, junta os polígonos de cada processo e troca, numa transação só, os processos daquela UF; no fim
registra a carga em base_carga (a consulta usa a data da última carga da UF e diz "não foi possível consultar" se a UF
nunca foi carregada).

O nome do titular só é gravado quando é de empresa ou órgão público (LTDA, S.A., Mineração, Prefeitura...): a mesma
regra de TitularMineracao.cs. Nome de pessoa física não entra no banco.

Uso:
  pip install -r requirements-sigmine.txt
  export ConnectionStrings__Rebrota='postgresql://...'   # a mesma conexão da aplicação (ou Host=…;Database=…)
  python carregar_sigmine.py BA                      # uma UF
  python carregar_sigmine.py BA MG PA                # várias
  python carregar_sigmine.py --todas                 # as 27
  python carregar_sigmine.py --das-fazendas          # só as UFs com fazenda cadastrada; tira as outras (o cron diário)
  python carregar_sigmine.py BA --arquivo BA.zip     # zip já baixado (site da ANM fora do ar ou sem certificado)
  python carregar_sigmine.py BA --so-ler             # lê e resume, sem gravar

Variáveis:
  ConnectionStrings__Rebrota  a mesma conexão da aplicação C#, nos mesmos formatos: a URL do Neon
                                    (postgresql://…?sslmode=require) ou a do Npgsql (Host=…;Database=…;Username=…).
                                    Sem ela, usa a de src/Rebrota.Api/appsettings.Development.json (banco local,
                                    como o dotnet run em desenvolvimento).
  SIGMINE_URL                       modelo do endereço ({uf} = sigla em maiúsculas)

--das-fazendas (o cron do Render, todo dia): a UF de fazenda que ainda não tem base (fazenda nova de outro estado, ou
carga que falhou) é carregada na hora; a que já tem é atualizada quando a última carga tem DIAS_PARA_ATUALIZAR dias ou
mais (a ANM muda pouco de uma semana para outra). Depois tira do banco as UFs sem fazenda (processos e o registro da
carga, para a consulta dizer "não foi possível consultar" nelas, nunca "nada encontrado") e devolve o espaço (VACUUM
FULL). A base da ANM do Brasil inteiro passa de 350 MB; só a Bahia, cerca de 45 MB. Rodada sem UF nova nem base vencida
termina em segundos. Sem fazenda nenhuma, não tira nada.

Saída: 0 tudo carregado; 1 sem conexão com o banco; 2 erro nos argumentos ou alguma UF falhou (as outras ficam carregadas).
"""

from __future__ import annotations

import argparse
import http.client
import io
import json
import os
import re
import ssl
import sys
import time
import unicodedata
import urllib.error
import urllib.parse
import urllib.request
import zipfile

try:
    import shapefile  # pyshp
except ModuleNotFoundError:
    sys.exit("Faltam os pacotes da carga. Rode: pip install -r requirements-sigmine.txt")

URL_PADRAO = "https://dadosabertos.anm.gov.br/SIGMINE/PROCESSOS_MINERARIOS/{uf}.zip"
UFS = ["AC", "AL", "AM", "AP", "BA", "CE", "DF", "ES", "GO", "MA", "MG", "MS", "MT", "PA", "PB", "PE", "PI", "PR", "RJ",
       "RN", "RO", "RR", "RS", "SC", "SE", "SP", "TO"]

# Mesmo padrão de src/Rebrota.Core/Servicos/TitularMineracao.cs (mude os dois juntos)
_JURIDICA = re.compile(
    r"(^|[^A-Z0-9])(LTDA|LIMITADA|S\.\s?A\.?|S/A|EIRELI|EPP|CIA\.?|COMPANHIA|MINERA\w*|MINERIO\w*|MINERAIS|"
    r"MINAS|EMPRESA\w*|EMPREEND\w*|INDUSTRI\w*|COMERCI\w*|COOPERATIV\w*|CONSORCIO|ASSOCIACAO|SOCIEDADE|PREFEITURA|MUNICIPIO|"
    r"SECRETARIA|DEPARTAMENTO|DNIT|DER|ESTADO|GOVERNO|UNIAO|INSTITUTO|FUNDACAO|CONSTRU\w*|ENGENHARIA|AGROPECUARIA|"
    r"PARTICIPACOES|HOLDING|INVESTIMENTOS|TRANSPORTES|SERVICOS|EXTRACAO|EXPLORACAO|PEDREIRA|AREIA\w*|CERAMICA|CIMENTO\w*|"
    r"CALCARIO|GRANITO\w*|MARMORE\w*|RESOURCES|MINING)([^A-Z0-9]|$)")

DIAS_PARA_ATUALIZAR = 7   # --das-fazendas: a base de uma UF é baixada de novo quando a última carga tem isso ou mais

# Tamanhos dos CHECK da tabela
_LIMITES = {"processo": 30, "fase": 120, "substancia": 200, "titular": 300, "uso": 120, "ultimo_evento": 500}


class FalhaCarga(Exception):
    pass


def sem_acento(texto: str) -> str:
    decomposto = unicodedata.normalize("NFD", texto.strip().lower())
    return "".join(c for c in decomposto if unicodedata.category(c) != "Mn")


def pessoa_juridica(titular: str | None) -> bool:
    return bool(titular and titular.strip()) and _JURIDICA.search(sem_acento(titular).upper()) is not None


def limitar(texto, tamanho: int) -> str | None:
    if texto is None:
        return None
    texto = str(texto).strip()
    return texto[:tamanho] if texto else None


def contexto_tls(intermediarias: list[str] | None = None) -> ssl.SSLContext:
    """
    Verificação normal, pelas raízes do sistema. Certificados intermediários baixados (ver completar_cadeia) só ajudam
    a montar a cadeia: sem a cadeia parcial, cada um ainda precisa ter sido assinado por uma raiz confiável.
    """
    contexto = ssl.create_default_context()
    contexto.verify_flags &= ~getattr(ssl, "VERIFY_X509_PARTIAL_CHAIN", 0)
    for pem in intermediarias or []:
        contexto.load_verify_locations(cadata=pem)
    return contexto


def _certificado_do_servidor(url: str) -> bytes:
    """O certificado que o servidor apresenta (sem verificar: serve só para ler onde baixar o intermediário)."""
    partes = urllib.parse.urlsplit(url)
    sem_verificar = ssl.create_default_context()
    sem_verificar.check_hostname = False
    sem_verificar.verify_mode = ssl.CERT_NONE
    proxy = urllib.request.getproxies().get("https")
    if proxy and not urllib.request.proxy_bypass(partes.hostname or ""):
        p = urllib.parse.urlsplit(proxy if "://" in proxy else f"http://{proxy}")
        conexao = http.client.HTTPSConnection(p.hostname, p.port or 8080, timeout=30, context=sem_verificar)
        conexao.set_tunnel(partes.hostname, partes.port or 443)
    else:
        conexao = http.client.HTTPSConnection(partes.hostname, partes.port or 443, timeout=30, context=sem_verificar)
    try:
        conexao.connect()
        return conexao.sock.getpeercert(binary_form=True)
    finally:
        conexao.close()


def completar_cadeia(url: str) -> list[str]:
    """
    O site da ANM não manda o certificado intermediário (o navegador busca sozinho; o Python não). Lê no certificado
    do servidor o endereço do emissor (campo "CA Issuers") e baixa o intermediário, como o navegador faz.
    """
    folha = _certificado_do_servidor(url)
    # No DER, o endereço é texto ASCII; o byte depois dele pode ser imprimível, então para no primeiro .crt/.cer
    enderecos = re.findall(rb"https?://[\x21-\x7e]+?\.(?:crt|cer)", folha)
    pems = []
    for endereco in enderecos[:2]:
        with urllib.request.urlopen(endereco.decode("ascii"), timeout=30) as resposta:
            conteudo = resposta.read(65536)
        if b"-----BEGIN CERTIFICATE-----" in conteudo:
            pems.append(conteudo.decode("ascii", "replace"))
        else:
            pems.append(ssl.DER_cert_to_PEM_cert(conteudo))
    return pems


def baixar(url: str, tentativas: int = 3) -> bytes:
    ultimo = ""
    contexto = contexto_tls()
    cadeia_completada = False
    for tentativa in range(1, tentativas + 1):
        try:
            pedido = urllib.request.Request(url, headers={"User-Agent": "rebrota-carga-sigmine"})
            with urllib.request.urlopen(pedido, timeout=120, context=contexto) as resposta:
                return resposta.read()
        except urllib.error.HTTPError as erro:
            ultimo = f"respondeu com erro {erro.code}"
            if erro.code == 404:
                break
        except (urllib.error.URLError, TimeoutError, OSError) as erro:
            motivo = getattr(erro, "reason", erro)
            ultimo = str(motivo)
            if isinstance(motivo, ssl.SSLCertVerificationError) and not cadeia_completada:
                # Servidor sem o intermediário: busca no emissor e tenta de novo já, ainda verificando tudo
                cadeia_completada = True
                try:
                    contexto = contexto_tls(completar_cadeia(url))
                    continue
                except (OSError, ValueError, ssl.SSLError) as falha:
                    ultimo = f"{ultimo} (e não foi possível completar a cadeia do certificado: {falha})"
        if tentativa < tentativas:
            time.sleep(5 * tentativa)
    raise FalhaCarga(f"não foi possível baixar {url}: {ultimo}. Baixe o zip no navegador e use --arquivo")

def campo(registro: dict, *nomes):
    for nome in nomes:
        if nome in registro and registro[nome] not in (None, ""):
            return registro[nome]
    return None


def ler_zip(conteudo: bytes) -> list[dict]:
    """Lê o shapefile do zip: um dicionário por polígono, com o desenho em GeoJSON (EPSG:4674, como a ANM publica)."""
    try:
        pacote = zipfile.ZipFile(io.BytesIO(conteudo))
    except zipfile.BadZipFile as erro:
        raise FalhaCarga("o arquivo baixado não é um zip (o site pode ter respondido uma página de erro)") from erro
    nomes = {n.lower(): n for n in pacote.namelist()}
    base = next((n[:-4] for n in nomes if n.endswith(".shp")), None)
    if base is None:
        raise FalhaCarga("o zip não tem arquivo .shp")
    prj = pacote.read(nomes[base + ".prj"]).decode("latin-1") if base + ".prj" in nomes else ""
    if prj and "SIRGAS" not in prj.upper().replace("_", " ") and "4674" not in prj:
        raise FalhaCarga(f"o shapefile não está em SIRGAS 2000 (EPSG:4674): {prj[:80]}")
    codificacao = pacote.read(nomes[base + ".cpg"]).decode("ascii").strip() if base + ".cpg" in nomes else "latin-1"
    leitor = shapefile.Reader(
        shp=io.BytesIO(pacote.read(nomes[base + ".shp"])),
        shx=io.BytesIO(pacote.read(nomes[base + ".shx"])) if base + ".shx" in nomes else None,
        dbf=io.BytesIO(pacote.read(nomes[base + ".dbf"])),
        encoding=codificacao, encodingErrors="replace")
    campos = [c[0].upper() for c in leitor.fields[1:]]
    linhas = []
    for forma, valores in zip(leitor.iterShapes(), leitor.iterRecords()):
        if forma.shapeType not in (shapefile.POLYGON, shapefile.POLYGONZ, shapefile.POLYGONM) or not forma.points:
            continue
        r = dict(zip(campos, valores))
        processo = campo(r, "PROCESSO", "DSPROCESSO")
        if processo is None and campo(r, "NUMERO") is not None and campo(r, "ANO") is not None:
            processo = f"{int(r['NUMERO'])}/{int(r['ANO'])}"
        if processo is None:
            continue
        titular = campo(r, "NOME", "TITULAR")
        area = campo(r, "AREA_HA", "AREA")
        linhas.append({
            "processo": limitar(processo, _LIMITES["processo"]),
            "fase": limitar(campo(r, "FASE"), _LIMITES["fase"]),
            "substancia": limitar(campo(r, "SUBS", "SUBSTANCIA"), _LIMITES["substancia"]),
            "titular": limitar(titular, _LIMITES["titular"]) if pessoa_juridica(titular) else None,
            "uso": limitar(campo(r, "USO"), _LIMITES["uso"]),
            "ultimo_evento": limitar(campo(r, "ULT_EVENTO"), _LIMITES["ultimo_evento"]),
            "area_declarada_ha": float(area) if isinstance(area, (int, float)) else None,
            "geometria": json.dumps(forma.__geo_interface__, separators=(",", ":")),
        })
    return linhas


def gravar(conexao, uf: str, linhas: list[dict], origem: str, forcar: bool) -> int:
    """Troca os processos da UF numa transação: some o que saiu, entra o que veio. Devolve quantos processos ficaram."""
    with conexao.transaction(), conexao.cursor() as cur:
        cur.execute("SELECT count(*) FROM base_mineracao_processo WHERE uf = %s", (uf,))
        antes = cur.fetchone()[0]
        cur.execute("""
            CREATE TEMP TABLE sigmine_carga (processo text, fase text, substancia text, titular text, uso text,
              ultimo_evento text, area_declarada_ha numeric, geometria text) ON COMMIT DROP
            """)
        with cur.copy("COPY sigmine_carga FROM STDIN") as copia:
            for l in linhas:
                copia.write_row((l["processo"], l["fase"], l["substancia"], l["titular"], l["uso"], l["ultimo_evento"],
                                 l["area_declarada_ha"], l["geometria"]))
        # Um processo pode vir em mais de um polígono: junta num só desenho
        cur.execute("""
            CREATE TEMP TABLE sigmine_pronto ON COMMIT DROP AS
            SELECT processo, (array_agg(fase))[1] AS fase, (array_agg(substancia))[1] AS substancia,
                   (array_agg(titular) FILTER (WHERE titular IS NOT NULL))[1] AS titular, (array_agg(uso))[1] AS uso,
                   (array_agg(ultimo_evento))[1] AS ultimo_evento, max(area_declarada_ha) AS area_declarada_ha,
                   ST_Multi(ST_CollectionExtract(ST_MakeValid(ST_Union(ST_SetSRID(ST_GeomFromGeoJSON(geometria), 4674))), 3)) AS geom
            FROM sigmine_carga GROUP BY processo
            """)
        cur.execute("DELETE FROM sigmine_pronto WHERE geom IS NULL OR ST_IsEmpty(geom)")
        cur.execute("SELECT count(*) FROM sigmine_pronto")
        novos = cur.fetchone()[0]
        # Proteção contra download cortado: a base não encolhe pela metade de uma vez sem --forcar
        if antes > 100 and novos < antes / 2 and not forcar:
            raise FalhaCarga(f"a carga nova tem {novos} processos e a atual {antes}; confira o arquivo ou use --forcar")
        cur.execute("DELETE FROM base_mineracao_processo WHERE uf = %s", (uf,))
        cur.execute("""
            INSERT INTO base_mineracao_processo (uf, processo, fase, substancia, titular, uso, ultimo_evento, area_declarada_ha, geom)
            SELECT %s, processo, fase, substancia, titular, uso, ultimo_evento, area_declarada_ha, ST_Force2D(geom) FROM sigmine_pronto
            """, (uf,))
        cur.execute("INSERT INTO base_carga (base, uf, registros, origem) VALUES ('sigmine', %s, %s, %s)", (uf, novos, origem[:500]))
    return novos


def ufs_das_fazendas(conexao) -> list[str]:
    """As UFs com alguma fazenda cadastrada, em ordem (só siglas válidas)."""
    with conexao.cursor() as cur:
        cur.execute("SELECT DISTINCT uf FROM fazenda ORDER BY uf")
        return [u for (u,) in cur.fetchall() if u in UFS]


def ufs_para_carregar(conexao, ufs: list[str], dias: int = DIAS_PARA_ATUALIZAR) -> tuple[list[str], dict]:
    """
    Das UFs com fazenda, as que precisam de carga agora: sem carga nenhuma (fazenda nova de outro estado, ou a carga
    falhou) ou com a última de `dias` dias ou mais. Devolve (a carregar, {UF em dia: data da última carga}).
    """
    with conexao.cursor() as cur:
        cur.execute("""SELECT uf, max(carregado_em), max(carregado_em) > now() - make_interval(days => %s)
                       FROM base_carga WHERE base = 'sigmine' AND uf = ANY(%s) GROUP BY uf""", (dias, ufs))
        cargas = {uf: (quando, em_dia) for uf, quando, em_dia in cur.fetchall()}
    carregar = [uf for uf in ufs if uf not in cargas or not cargas[uf][1]]
    return carregar, {uf: cargas[uf][0] for uf in ufs if uf not in carregar}


def tirar_outras_ufs(conexao, manter: list[str]) -> int:
    """
    Tira os processos e o registro da carga das UFs fora de `manter` (numa transação) e, se tirou algo, devolve o espaço
    ao banco (VACUUM FULL: trava a tabela por alguns segundos). Devolve quantos processos saíram.
    """
    with conexao.transaction(), conexao.cursor() as cur:
        cur.execute("SELECT uf, count(*) FROM base_mineracao_processo WHERE uf <> ALL(%s) GROUP BY uf ORDER BY uf", (manter,))
        saindo = cur.fetchall()
        cur.execute("DELETE FROM base_mineracao_processo WHERE uf <> ALL(%s)", (manter,))
        tirados = cur.rowcount
        cur.execute("DELETE FROM base_carga WHERE base = 'sigmine' AND uf <> ALL(%s)", (manter,))
    if tirados:
        print("Tiradas (sem fazenda): " + ", ".join(f"{uf} ({n})" for uf, n in saindo))
        with conexao.cursor() as cur:
            cur.execute("VACUUM FULL base_mineracao_processo")
        print(f"{tirados} processos tirados; espaço devolvido ao banco")
    return tirados


# ---------------------------------------------------------------------------------------------------------------
# Conexão: a mesma da aplicação C# (StringConexao.cs), nos dois formatos que ela aceita
# ---------------------------------------------------------------------------------------------------------------

APPSETTINGS_DEV = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "Rebrota.Api",
                               "appsettings.Development.json")

# Chaves do Npgsql (sem espaço, minúsculas) → parâmetros do libpq
_NPGSQL = {
    "host": "host", "server": "host", "port": "port", "database": "dbname", "db": "dbname",
    "username": "user", "userid": "user", "user": "user", "password": "password", "psw": "password", "pwd": "password",
    "sslmode": "sslmode", "channelbinding": "channel_binding", "timeout": "connect_timeout",
    "rootcertificate": "sslrootcert",
}
_SSL = {"disable": "disable", "allow": "allow", "prefer": "prefer", "require": "require",
        "verifyca": "verify-ca", "verify-ca": "verify-ca", "verifyfull": "verify-full", "verify-full": "verify-full"}


def conexao_da_aplicacao() -> tuple[str | None, str]:
    """A conexão como a aplicação acha: a variável de ambiente; sem ela, a do appsettings de desenvolvimento."""
    if valor := os.environ.get("ConnectionStrings__Rebrota"):
        return valor, "da variável ConnectionStrings__Rebrota"
    try:
        with open(APPSETTINGS_DEV, encoding="utf-8-sig") as arquivo:
            valor = (json.load(arquivo).get("ConnectionStrings") or {}).get("Rebrota")
    except (OSError, ValueError):
        valor = None
    return valor, "do appsettings.Development.json"


def _limpar(valor: str) -> str:
    """Como StringConexao.Limpar: tira espaços, caracteres invisíveis e aspas em volta (comuns ao copiar do painel)."""
    invisiveis = " \t\r\n\ufeff\u200b\u200c\u200d\u2060"
    valor = valor.strip(invisiveis)
    for abre, fecha in (('"', '"'), ("'", "'"), ("\u201c", "\u201d"), ("\u2018", "\u2019")):
        if valor.startswith(abre):
            fim = valor.rfind(fecha)
            return (valor[1:fim] if fim > 0 else valor[1:]).strip(invisiveis)
    return valor


def parametros_conexao(valor: str) -> dict:
    """URL do Neon (postgresql://…) ou formato do Npgsql (Host=…;Database=…) → parâmetros do psycopg.connect."""
    valor = _limpar(valor)
    # O Neon desliga o banco parado: a primeira conexão pode levar alguns segundos (a aplicação também espera 30 s)
    if valor.lower().startswith(("postgres://", "postgresql://")):
        consulta = dict(urllib.parse.parse_qsl(urllib.parse.urlsplit(valor).query))
        return _raizes_do_sistema({"conninfo": valor, "connect_timeout": 30}, consulta.get("sslmode", ""), consulta)
    parametros: dict = {"connect_timeout": 30}
    for parte in valor.split(";"):
        if not parte.strip():
            continue
        if "=" not in parte:
            raise ValueError(f"o trecho '{parte.strip()[:20]}' não tem '=' (use Host=…;Database=… ou postgresql://…)")
        chave, conteudo = parte.split("=", 1)
        nome = _NPGSQL.get(chave.strip().lower().replace(" ", "").replace("_", ""))
        if nome is None:
            continue  # chave do Npgsql sem equivalente (Pooling, Maximum Pool Size...): não importa aqui
        conteudo = conteudo.strip()
        if nome == "sslmode":
            conteudo = _SSL.get(conteudo.lower().replace(" ", ""), conteudo.lower())
        elif nome == "channel_binding":
            conteudo = conteudo.lower()
        parametros[nome] = conteudo
    if "host" not in parametros:
        raise ValueError("falta o Host")
    return _raizes_do_sistema(parametros, parametros.get("sslmode", ""), parametros)


def _raizes_do_sistema(parametros: dict, modo: str, ja_tem: dict) -> dict:
    """
    Verificação completa do certificado (VerifyFull/verify-full): o Npgsql usa as raízes do sistema; o libpq procura
    ~/.postgresql/root.crt. Aqui vale o mesmo que na aplicação: as raízes do sistema.
    """
    if modo.lower() in ("verify-ca", "verify-full") and "sslrootcert" not in ja_tem:
        parametros["sslrootcert"] = _arquivo_de_raizes()
    return parametros


# Onde as distribuições guardam as raízes num arquivo só (Debian/Ubuntu, Fedora/RHEL, Alpine/macOS, openSUSE)
_RAIZES_CONHECIDAS = ("/etc/ssl/certs/ca-certificates.crt", "/etc/pki/tls/certs/ca-bundle.crt", "/etc/ssl/cert.pem",
                      "/etc/ssl/ca-bundle.pem")


def _arquivo_de_raizes() -> str:
    """
    O arquivo com as raízes do sistema. "system" sozinho não serve: o libpq do psycopg[binary] traz o próprio OpenSSL,
    que procura as raízes na pasta da máquina onde o pacote foi montado (/usr/lib/psycopg-openssl), e aí nenhum
    certificado confere. Sem arquivo achado (Windows), fica "system", que lá usa o repositório do sistema.
    """
    padrao = ssl.get_default_verify_paths()
    for caminho in (os.environ.get("SSL_CERT_FILE"), padrao.cafile, padrao.openssl_cafile, *_RAIZES_CONHECIDAS):
        if caminho and os.path.isfile(caminho):
            return caminho
    return "system"


def descrever(parametros: dict) -> str:
    """Servidor e banco, para a tela (a senha nunca aparece)."""
    if "conninfo" in parametros:
        from urllib.parse import urlsplit
        partes = urlsplit(parametros["conninfo"])
        return f"{partes.hostname}/{partes.path.lstrip('/')}"
    return f"{parametros.get('host')}/{parametros.get('dbname', '')}"

def main() -> int:
    argumentos = argparse.ArgumentParser(description="Carrega a base de processos minerários da ANM (SIGMINE) no banco do Rebrota.")
    argumentos.add_argument("ufs", nargs="*", help="siglas das UFs (ex.: BA MG)")
    argumentos.add_argument("--todas", action="store_true", help="as 27 UFs")
    argumentos.add_argument("--das-fazendas", action="store_true",
                            help="só as UFs com fazenda cadastrada; tira do banco as outras e devolve o espaço")
    argumentos.add_argument("--arquivo", help="zip já baixado (só com uma UF)")
    argumentos.add_argument("--url", default=os.environ.get("SIGMINE_URL", URL_PADRAO), help="modelo do endereço ({uf})")
    argumentos.add_argument("--so-ler", action="store_true", help="lê e resume, sem gravar no banco")
    argumentos.add_argument("--forcar", action="store_true", help="aceita carga com menos da metade dos processos da atual")
    a = argumentos.parse_args()

    if a.das_fazendas and (a.todas or a.ufs or a.arquivo or a.so_ler):
        argumentos.error("--das-fazendas não vai com UFs, --todas, --arquivo nem --so-ler")
    ufs = UFS if a.todas else [u.upper() for u in a.ufs]
    if not a.das_fazendas and (not ufs or any(u not in UFS for u in ufs)):
        argumentos.error("informe as UFs (ex.: BA), --todas ou --das-fazendas")
    if a.arquivo and len(ufs) != 1:
        argumentos.error("--arquivo vale para uma UF só")

    conexao = None
    if not a.so_ler:
        banco, de_onde = conexao_da_aplicacao()
        if not banco:
            print("Defina ConnectionStrings__Rebrota com a conexão do banco, a mesma da aplicação (ou crie o "
                  "appsettings.Development.json a partir do appsettings.Development.exemplo.json).", file=sys.stderr)
            return 1
        try:
            parametros = parametros_conexao(banco)
        except ValueError as erro:
            print(f"A conexão {de_onde} não é válida: {erro}", file=sys.stderr)
            return 1
        print(f"Banco: {descrever(parametros)} ({de_onde})")
        try:
            import psycopg
        except ModuleNotFoundError:
            print("Faltam os pacotes da carga. Rode: pip install -r requirements-sigmine.txt", file=sys.stderr)
            return 1
        try:
            conexao = psycopg.connect(autocommit=True, **parametros)
        except psycopg.Error as erro:
            print(f"Não foi possível conectar ao banco: {erro}", file=sys.stderr)
            return 1

    das_fazendas = []
    if a.das_fazendas:
        das_fazendas = ufs_das_fazendas(conexao)
        print(f"UFs com fazenda: {', '.join(das_fazendas) if das_fazendas else 'nenhuma'}")
        ufs, em_dia = ufs_para_carregar(conexao, das_fazendas)
        for uf, quando in sorted(em_dia.items()):
            print(f"{uf}: em dia (carregada em {quando:%d/%m/%Y}; atualiza com {DIAS_PARA_ATUALIZAR} dias)")

    falhas = 0
    for uf in ufs:
        origem = os.path.abspath(a.arquivo) if a.arquivo else a.url.format(uf=uf)
        inicio = time.time()
        try:
            conteudo = open(a.arquivo, "rb").read() if a.arquivo else baixar(origem)
            linhas = ler_zip(conteudo)
            if not linhas:
                raise FalhaCarga("o shapefile não tem processos")
            processos = len({l["processo"] for l in linhas})
            com_nome = sum(1 for l in linhas if l["titular"])
            if conexao is None:
                print(f"{uf}: {len(linhas)} polígonos, {processos} processos, titular gravado em {com_nome} (empresa ou órgão)")
                continue
            gravados = gravar(conexao, uf, linhas, origem, a.forcar)
            print(f"{uf}: {gravados} processos carregados em {time.time() - inicio:.0f} s")
        except (FalhaCarga, shapefile.ShapefileException, OSError) as erro:
            falhas += 1
            print(f"{uf}: FALHOU, {erro}. A base anterior da UF continua valendo.", file=sys.stderr)
        except Exception as erro:  # noqa: BLE001 - erro do banco numa UF não para as outras
            falhas += 1
            print(f"{uf}: FALHOU ao gravar, {type(erro).__name__}: {erro}. A base anterior da UF continua valendo.", file=sys.stderr)
    if a.das_fazendas and das_fazendas:
        try:
            tirar_outras_ufs(conexao, das_fazendas)
        except Exception as erro:  # noqa: BLE001 - a carga das UFs das fazendas já ficou gravada
            falhas += 1
            print(f"FALHOU ao tirar as outras UFs, {type(erro).__name__}: {erro}", file=sys.stderr)
    if conexao is not None:
        conexao.close()
    return 2 if falhas else 0


if __name__ == "__main__":
    sys.exit(main())
