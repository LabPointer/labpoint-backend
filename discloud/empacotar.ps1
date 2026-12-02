# Gera os .zip para enviar à Discloud: um para a API (backend) e outro para o serviço de e-mail (email).
# Cada .zip leva o código do repositório (só arquivos versionados ou novos não ignorados pelo git, então os
# appsettings.json com senhas ficam de fora) e, na raiz, o Dockerfile e o discloud.config daquele app.
#
#   powershell -ExecutionPolicy Bypass -File discloud\empacotar.ps1            # os dois
#   powershell -ExecutionPolicy Bypass -File discloud\empacotar.ps1 backend    # só a API
#
# Saída: dist\discloud\labpoint-backend.zip e dist\discloud\labpoint-email.zip

param([ValidateSet('backend', 'email', 'todos')] [string] $App = 'todos')

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

$raiz = (git -C $PSScriptRoot rev-parse --show-toplevel).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Rode o script dentro do repositório labpoint-backend (precisa do git).' }
$saida = Join-Path $raiz 'dist\discloud'
New-Item -ItemType Directory -Force -Path $saida | Out-Null

$apps = @{
    backend = @{ Dockerfile = 'Backend\Dockerfile'; Config = 'discloud\backend\discloud.config'; Zip = 'labpoint-backend.zip' }
    email   = @{ Dockerfile = 'Email\Dockerfile';   Config = 'discloud\email\discloud.config';   Zip = 'labpoint-email.zip' }
}
$escolhidos = if ($App -eq 'todos') { 'backend', 'email' } else { , $App }

# Arquivos versionados + novos não ignorados (o .gitignore já tira bin/, obj/, appsettings.json e *.db).
$arquivos = git -C $raiz ls-files --cached --others --exclude-standard |
    Where-Object { $_ -notmatch '^(discloud|dist|\.github)/' -and (Test-Path -LiteralPath (Join-Path $raiz $_) -PathType Leaf) }

foreach ($nome in $escolhidos) {
    $cfg = $apps[$nome]
    $zipPath = Join-Path $saida $cfg.Zip
    if (Test-Path $zipPath) { Remove-Item $zipPath }

    $zip = [System.IO.Compression.ZipFile]::Open($zipPath, 'Create')
    try {
        # Nomes com "/" (e não "\"): o .zip é extraído num Linux, onde "\" não separa pastas.
        foreach ($arquivo in $arquivos) {
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $zip, (Join-Path $raiz $arquivo), $arquivo.Replace('\', '/'))
        }
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $raiz $cfg.Dockerfile), 'Dockerfile')
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $raiz $cfg.Config), 'discloud.config')
    }
    finally {
        $zip.Dispose()
    }
    Write-Host "Gerado $zipPath"
}
