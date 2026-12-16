#!/usr/bin/env bash
# Repo Potato Mode - instalador para Linux / Steam Deck (R.E.P.O. via Proton)
# Copia o BepInEx 5 (build Windows x64, usado pelo Proton) e o plugin para a pasta do jogo.
set -euo pipefail

SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
PAYLOAD_BEPINEX="${SCRIPT_DIR}/bepinex"
PLUGIN_DLL="${SCRIPT_DIR}/RepoPotatoMode.dll"
APP_NAME="Repo Potato Mode"

ACTION="install"
GAME_DIR="${REPO_DIR:-}"

usage() {
    cat <<'EOF'
Repo Potato Mode - instalador para Linux / Steam Deck (Proton)

Uso:
  ./install.sh [--game-dir CAMINHO] [--uninstall] [--status] [--help]

Opções:
  --game-dir CAMINHO   Pasta do R.E.P.O. (onde fica REPO.exe). Se omitido,
                       o instalador procura nas bibliotecas do Steam.
  --uninstall          Remove apenas o plugin RepoPotatoMode e sua configuração.
  --status             Mostra o que está instalado na pasta do jogo.
  -h, --help           Mostra esta ajuda.

Variável de ambiente:
  REPO_DIR             Equivalente a --game-dir.

Observação: R.E.P.O. não tem versão nativa para Linux; ele roda via Proton.
Por isso o pacote usa o BepInEx 5 para Windows dentro da pasta do jogo e exige
a opção de inicialização do Steam:
  WINEDLLOVERRIDES="winhttp=n,b" %command%
EOF
}

while [ "$#" -gt 0 ]; do
    case "$1" in
        --game-dir)
            if [ "$#" -lt 2 ]; then
                echo "Erro: --game-dir precisa de um caminho." >&2
                exit 2
            fi
            GAME_DIR="$2"
            shift 2
            ;;
        --game-dir=*)
            GAME_DIR="${1#*=}"
            shift
            ;;
        --uninstall)
            ACTION="uninstall"
            shift
            ;;
        --status)
            ACTION="status"
            shift
            ;;
        -h|--help)
            usage
            exit 0
            ;;
        *)
            echo "Erro: opção desconhecida: $1" >&2
            echo >&2
            usage >&2
            exit 2
            ;;
    esac
done

is_game_dir() {
    [ -n "${1:-}" ] && [ -f "$1/REPO.exe" ] && [ -d "$1/REPO_Data/Managed" ]
}

# Percorre as raízes do Steam (nativo, Flatpak, Snap e caminho customizado)
# e imprime todas as pastas de biblioteca encontradas.
steam_roots() {
    local root
    for root in \
        "${STEAM_DIR:-}" \
        "$HOME/.steam/steam" \
        "$HOME/.steam/root" \
        "$HOME/.local/share/Steam" \
        "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam" \
        "$HOME/snap/steam/common/.local/share/Steam"; do
        [ -n "$root" ] && [ -d "$root" ] && printf '%s\n' "$root"
    done | awk '!seen[$0]++'
}

steam_library_paths() {
    local root vdf line path
    while IFS= read -r root; do
        printf '%s\n' "$root/steamapps/common"
        vdf="$root/steamapps/libraryfolders.vdf"
        [ -f "$vdf" ] || continue
        # Linhas no formato: "path"  "/caminho/da/biblioteca"
        while IFS= read -r line; do
            path="$(printf '%s\n' "$line" | sed -E 's/^[[:space:]]*"path"[[:space:]]+"([^"]+)".*$/\1/')"
            [ "$path" != "$line" ] || continue
            path="$(printf '%s' "$path" | tr '\\' '/')"
            path="$(printf '%s' "$path" | sed 's#//*#/#g')"
            [ -d "$path/steamapps/common" ] && printf '%s\n' "$path/steamapps/common"
        done < <(grep -E '^[[:space:]]*"path"[[:space:]]+"' "$vdf" 2>/dev/null || true)
    done < <(steam_roots) | awk '!seen[$0]++'
}

detect_game_dir() {
    local common candidate
    while IFS= read -r common; do
        candidate="$common/REPO"
        if is_game_dir "$candidate"; then
            (cd "$candidate" && pwd -P)
            return 0
        fi
    done < <(steam_library_paths)
    return 1
}

resolve_game_dir() {
    local detected
    if [ -n "$GAME_DIR" ]; then
        if is_game_dir "$GAME_DIR"; then
            (cd "$GAME_DIR" && pwd -P)
            return 0
        fi
        echo "Erro: '$GAME_DIR' não parece ser a pasta do R.E.P.O. (REPO.exe e REPO_Data/Managed não encontrados)." >&2
        return 1
    fi
    if detected="$(detect_game_dir)"; then
        printf '%s\n' "$detected"
        return 0
    fi
    echo "Erro: não encontrei o R.E.P.O. nas bibliotecas do Steam." >&2
    echo "Use: $0 --game-dir \"/caminho/para/steamapps/common/REPO\"" >&2
    echo "Dica: no Steam, clique com o botão direito em R.E.P.O. > Gerenciar > Explorar arquivos locais." >&2
    return 1
}

show_status() {
    local game
    game="$(resolve_game_dir)"
    echo "$APP_NAME - status"
    echo "Pasta do jogo: $game"
    if [ -f "$game/BepInEx/plugins/RepoPotatoMode.dll" ]; then
        echo "Plugin:        instalado ($(wc -c < "$game/BepInEx/plugins/RepoPotatoMode.dll" | tr -d ' ') bytes)"
    else
        echo "Plugin:        NÃO instalado"
    fi
    if [ -f "$game/BepInEx/core/BepInEx.dll" ] && [ -f "$game/winhttp.dll" ]; then
        echo "BepInEx 5:     presente (winhttp.dll + BepInEx/core)"
    else
        echo "BepInEx 5:     ausente/incompleto"
    fi
    if [ -f "$game/BepInEx/config/RepoPotatoMode.cfg" ]; then
        echo "Configuração:  $game/BepInEx/config/RepoPotatoMode.cfg"
    else
        echo "Configuração:  será criada no primeiro início do jogo"
    fi
}

do_install() {
    local game rel src dest dir installed skipped
    game="$(resolve_game_dir)"

    if [ ! -d "$PAYLOAD_BEPINEX" ] || [ ! -f "$PLUGIN_DLL" ]; then
        echo "Erro: payload incompleto. Extraia o pacote inteiro (install.sh, bepinex/ e RepoPotatoMode.dll)." >&2
        exit 1
    fi
    if [ ! -w "$game" ]; then
        echo "Erro: sem permissão de escrita em '$game'." >&2
        echo "Ajuste as permissões da pasta do jogo ou rode o instalador com um usuário que tenha acesso." >&2
        exit 1
    fi

    echo "$APP_NAME - instalando em:"
    echo "  $game"
    echo

    installed=0
    skipped=0
    while IFS= read -r -d '' src; do
        rel="${src#"$PAYLOAD_BEPINEX"/}"
        dest="$game/$rel"
        if [ -e "$dest" ]; then
            echo "  = mantido (já existe): $rel"
            skipped=$((skipped + 1))
            continue
        fi
        dir="$(dirname -- "$dest")"
        mkdir -p -- "$dir"
        cp -- "$src" "$dest"
        echo "  + instalado: $rel"
        installed=$((installed + 1))
    done < <(find "$PAYLOAD_BEPINEX" -type f -print0 | sort -z)

    mkdir -p -- "$game/BepInEx/plugins"
    cp -- "$PLUGIN_DLL" "$game/BepInEx/plugins/RepoPotatoMode.dll"
    echo "  + instalado: BepInEx/plugins/RepoPotatoMode.dll (atualizado)"
    echo
    echo "BepInEx: $installed arquivo(s) novo(s), $skipped já existente(s) preservado(s)."
    echo "Plugin:  instalado com sucesso."
    echo
    cat <<'EOF'
======================================================================
 FALTA 1 PASSO NO STEAM (obrigatório para o BepInEx carregar no Proton)
======================================================================
1. Abra o Steam e clique com o botão direito em R.E.P.O. > Propriedades.
2. No campo "Opções de Inicialização", cole exatamente:

   WINEDLLOVERRIDES="winhttp=n,b" %command%

3. Feche as propriedades e inicie o R.E.P.O. normalmente pelo Steam.

Pronto! O plugin já entra ativo no modo Potato (F8 liga/desliga).
Configuração: BepInEx/config/RepoPotatoMode.cfg (recarregada a cada 2 s).
Para desinstalar o plugin: rode este instalador de novo com --uninstall.
======================================================================
EOF
}

do_uninstall() {
    local game removed=0
    game="$(resolve_game_dir)"
    echo "$APP_NAME - desinstalando de:"
    echo "  $game"

    if [ -f "$game/BepInEx/plugins/RepoPotatoMode.dll" ]; then
        rm -f -- "$game/BepInEx/plugins/RepoPotatoMode.dll"
        echo "  - removido: BepInEx/plugins/RepoPotatoMode.dll"
        removed=$((removed + 1))
    fi
    if [ -f "$game/BepInEx/config/RepoPotatoMode.cfg" ]; then
        rm -f -- "$game/BepInEx/config/RepoPotatoMode.cfg"
        echo "  - removido: BepInEx/config/RepoPotatoMode.cfg"
        removed=$((removed + 1))
    fi
    if [ "$removed" -eq 0 ]; then
        echo "  Nada para remover (plugin já não estava instalado)."
    fi
    echo
    echo "O BepInEx e outros plugins/modificações foram mantidos."
    echo "Se quiser removê-los também, apague winhttp.dll, doorstop_config.ini, .doorstop_version e a pasta BepInEx"
    echo "(apenas se não usar outros mods). A opção de inicialização do Steam pode ser removida manualmente."
}

case "$ACTION" in
    install)   do_install ;;
    uninstall) do_uninstall ;;
    status)    show_status ;;
esac
