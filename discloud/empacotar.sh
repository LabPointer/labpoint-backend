#!/usr/bin/env sh
# Mesmo que o empacotar.ps1, para Linux/macOS/Git Bash (precisa de git e zip).
#   sh discloud/empacotar.sh            # os dois
#   sh discloud/empacotar.sh backend    # só a API
# Saída: dist/discloud/labpoint-backend.zip e dist/discloud/labpoint-email.zip
set -eu

raiz=$(git -C "$(dirname "$0")" rev-parse --show-toplevel)
saida="$raiz/dist/discloud"
mkdir -p "$saida"

empacotar() {
    nome=$1 dockerfile=$2 zip=$3
    rm -f "$saida/$zip"
    # Arquivos versionados + novos não ignorados (o .gitignore já tira bin/, obj/, appsettings.json e *.db).
    (cd "$raiz" && git ls-files --cached --others --exclude-standard \
        | grep -Ev '^(discloud|dist|\.github)/' \
        | while IFS= read -r f; do [ -f "$f" ] && printf '%s\n' "$f"; done \
        | zip -q "$saida/$zip" -@)
    # Dockerfile e discloud.config do app na raiz do .zip.
    tmp=$(mktemp -d)
    cp "$raiz/$dockerfile" "$tmp/Dockerfile"
    cp "$raiz/discloud/$nome/discloud.config" "$tmp/discloud.config"
    zip -qj "$saida/$zip" "$tmp/Dockerfile" "$tmp/discloud.config"
    rm -rf "$tmp"
    echo "Gerado $saida/$zip"
}

app=${1:-todos}
case $app in
    backend) empacotar backend Backend/Dockerfile labpoint-backend.zip ;;
    email)   empacotar email Email/Dockerfile labpoint-email.zip ;;
    todos)
        empacotar backend Backend/Dockerfile labpoint-backend.zip
        empacotar email Email/Dockerfile labpoint-email.zip ;;
    *) echo "Uso: $0 [backend|email|todos]" >&2; exit 1 ;;
esac
