# Construit l'installateur de Rempart : publication autonome (.NET inclus) puis compilation Inno Setup.
# Résultat : dist\Rempart-Installation-<version>.exe
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

Remove-Item "$root\publish" -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish "$root\Rempart.csproj" -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -p:DebugType=none -p:DebugSymbols=false -o "$root\publish"
if ($LASTEXITCODE) { throw "La publication a échoué." }

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 est introuvable." }
& $iscc "$PSScriptRoot\Rempart.iss"
if ($LASTEXITCODE) { throw "La compilation de l'installateur a échoué." }
Get-ChildItem "$root\dist\*.exe"
