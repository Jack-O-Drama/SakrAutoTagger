# Monta o zip para quem só quer usar o programa: traz o .NET junto e não precisa instalar nada.
# Uso: pwsh tools/empacotar.ps1 <pasta de saída>
param([Parameter(Mandatory)][string]$Saida)
$ErrorActionPreference = 'Stop'
$raiz = Split-Path $PSScriptRoot -Parent
$projeto = Join-Path $raiz 'src/Sakr.App/Sakr.App.csproj'
$versao = ([xml](Get-Content $projeto)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$nome = "SAKR-Auto-Tagger-$versao"
$pasta = Join-Path $Saida $nome
$zip = "$pasta.zip"
if ((Test-Path $pasta) -or (Test-Path $zip)) { throw "Ja existe: $pasta" }

dotnet publish $projeto -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -p:DebugType=none -p:NuGetAudit=false -o $pasta
if ($LASTEXITCODE -ne 0) { throw 'O programa nao compilou.' }
Copy-Item (Join-Path $raiz 'LICENSE'), (Join-Path $raiz 'README.md'), (Join-Path $raiz 'README.pt-BR.md') $pasta

Compress-Archive -Path $pasta -DestinationPath $zip -CompressionLevel Optimal
Get-Item $zip | Select-Object Name, Length
(Get-FileHash $zip -Algorithm SHA256).Hash
