param(
    [string] $Compiler = 'ISCC.exe',
    [string] $ReleaseRepository = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'companion/RuneLingo.Companion/RuneLingo.Companion.csproj'
$addon = Join-Path $root 'addon/RuneLingo'
$output = Join-Path $root 'artifacts/release'
$payload = Join-Path $output 'payload'
$version = ([xml](Get-Content -Raw -LiteralPath $project)).Project.PropertyGroup.Version
$addonVersion = (Select-String -LiteralPath (Join-Path $addon 'RuneLingo.toc') -Pattern '^## Version:\s*(\S+)$').Matches[0].Groups[1].Value
if ($ReleaseRepository -and $ReleaseRepository -notmatch '^[A-Za-z0-9][A-Za-z0-9-]*/[A-Za-z0-9_.-]+$') {
    throw 'ReleaseRepository must be a GitHub owner/repository.'
}
$null = New-Item -ItemType Directory -Force -Path $output

dotnet publish $project -c Release -r win-x64 --self-contained true -o $payload `
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None "-p:RuneLingoReleaseRepository=$ReleaseRepository"
if ($LASTEXITCODE -ne 0) { throw 'Companion publish failed.' }

& $Compiler "/O$output" "/DCompanionVersion=$version" "/DAddonVersion=$addonVersion" `
    "/DPayload=$payload" "/DAddon=$addon" (Join-Path $root 'installer/RuneLingo.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }

$addonZip = Join-Path $output "RuneLingo-addon-$addonVersion.zip"
$portableZip = Join-Path $output "RuneLingo-companion-$version-win-x64.zip"
$setup = Join-Path $output 'RuneLingoSetup.exe'
# ZipFile preserves forward-slash entry names for the CurseForge package.
if (Test-Path -LiteralPath $addonZip) { Remove-Item -LiteralPath $addonZip }
[IO.Compression.ZipFile]::CreateFromDirectory($addon, $addonZip, 'Optimal', $true)
Compress-Archive -LiteralPath (Join-Path $payload 'RuneLingo.Companion.exe') -DestinationPath $portableZip -Force
Get-FileHash -LiteralPath $setup, $addonZip, $portableZip |
    ForEach-Object { "$($_.Hash.ToLowerInvariant())  $(Split-Path -Leaf $_.Path)" } |
    Set-Content -Encoding ascii -LiteralPath (Join-Path $output 'SHA256SUMS.txt')
Get-Item -LiteralPath $setup, $addonZip, $portableZip
