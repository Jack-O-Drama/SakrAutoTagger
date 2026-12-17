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
$avisos = Join-Path $raiz 'THIRD-PARTY-NOTICES.txt'
Copy-Item (Join-Path $raiz 'LICENSE'), $avisos, (Join-Path $raiz 'README.md'), (Join-Path $raiz 'README.pt-BR.md') $pasta

# Toda biblioteca que vai no zip precisa estar nos avisos de licença. O .NET traz os dele no próprio pacote.
$linhas = Get-Content $avisos -Encoding utf8
$bibliotecas = (Get-Content (Join-Path $pasta 'SakrAutoTagger.deps.json') -Raw | ConvertFrom-Json).libraries.PSObject.Properties.Name
$nomes = $bibliotecas | ForEach-Object { ($_ -split '/')[0] -replace '^runtimepack\.', '' } | Where-Object { $_ -notmatch '^(Sakr|Anatomy)' }
$faltam = $nomes | Where-Object { $linhas -notcontains $_ }
if ($faltam) { throw "Sem aviso de licenca: $($faltam -join ', ')" }
$runtime = ($bibliotecas | Where-Object { $_ -like 'runtimepack.Microsoft.NETCore.App.Runtime*' }) -replace '^runtimepack\.', ''
$pacotes = (dotnet nuget locals global-packages --list) -replace '^.*?global-packages:\s*', ''
$dotnet = Join-Path $pacotes $runtime.ToLowerInvariant()
Copy-Item (Join-Path $dotnet 'LICENSE.TXT') (Join-Path $pasta 'DOTNET-LICENSE.txt')
Copy-Item (Join-Path $dotnet 'THIRD-PARTY-NOTICES.TXT') (Join-Path $pasta 'DOTNET-THIRD-PARTY-NOTICES.txt')

Compress-Archive -Path $pasta -DestinationPath $zip -CompressionLevel Optimal
Get-Item $zip | Select-Object Name, Length
(Get-FileHash $zip -Algorithm SHA256).Hash
