$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$output = Join-Path $root 'artifacts/preview'
$publish = Join-Path $output 'Companion'
$addonZip = Join-Path $output 'RuneLingo-addon-0.8.3.zip'
$version = ([xml](Get-Content -Raw (Join-Path $root 'companion/RuneLingo.Companion/RuneLingo.Companion.csproj'))).Project.PropertyGroup.Version
$companionZip = Join-Path $output "RuneLingo-companion-$version.zip"

$null = New-Item -ItemType Directory -Path $output -Force
dotnet publish (Join-Path $root 'companion/RuneLingo.Companion') --configuration Release --self-contained false --output $publish
if ($LASTEXITCODE -ne 0) {
    throw "Companion build failed with exit code $LASTEXITCODE."
}

Compress-Archive -LiteralPath (Join-Path $root 'addon/RuneLingo') -DestinationPath $addonZip -Force
Compress-Archive -LiteralPath $publish -DestinationPath $companionZip -Force
Get-Item -LiteralPath $addonZip, $companionZip
