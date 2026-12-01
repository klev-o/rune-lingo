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
$portable = Join-Path $output 'portable'
$notices = Join-Path $payload 'licenses'
$projectLicense = Join-Path $root 'LICENSE'
$thirdPartyNotices = Join-Path $root 'THIRD_PARTY_NOTICES.md'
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

$assets = Get-Content -Raw -LiteralPath (Join-Path (Split-Path -Parent $project) 'obj/project.assets.json') | ConvertFrom-Json
$downloads = $assets.project.frameworks.PSObject.Properties.Value.downloadDependencies
function Find-RuntimePack([string] $package) {
    $runtimePack = $downloads | Where-Object name -EQ $package | Select-Object -First 1
    if ($null -eq $runtimePack -or $runtimePack.version -notmatch '^\[([^,\]]+)') {
        throw "Cannot find the restored version of $package."
    }
    $id = $Matches[1].Trim()
    foreach ($folder in $assets.packageFolders.PSObject.Properties.Name) {
        $candidate = Join-Path $folder "$($package.ToLowerInvariant())/$id"
        if (Test-Path -LiteralPath $candidate) { return $candidate }
    }
    throw "Cannot find restored package $package $id."
}

$core = Find-RuntimePack 'Microsoft.NETCore.App.Runtime.win-x64'
$desktop = Find-RuntimePack 'Microsoft.WindowsDesktop.App.Runtime.win-x64'
$null = New-Item -ItemType Directory -Force -Path $notices
Copy-Item -LiteralPath (Join-Path $core 'LICENSE.TXT') -Destination (Join-Path $notices 'DotNet-MIT.txt')
Copy-Item -LiteralPath (Join-Path $core 'THIRD-PARTY-NOTICES.TXT') -Destination (Join-Path $notices 'DotNet-Third-Party-Notices.txt')
Copy-Item -LiteralPath (Join-Path $desktop 'LICENSE') -Destination (Join-Path $notices 'WindowsDesktop-MIT.txt')

& $Compiler "/O$output" "/DCompanionVersion=$version" "/DAddonVersion=$addonVersion" `
    "/DPayload=$payload" "/DAddon=$addon" (Join-Path $root 'installer/RuneLingo.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }

$portableBinary = Join-Path $portable 'RuneLingo.Companion.exe'
dotnet publish $project -c Release -r win-x64 --self-contained false -o $portable `
    -p:PublishSingleFile=true -p:DebugType=None "-p:RuneLingoReleaseRepository=$ReleaseRepository"
if ($LASTEXITCODE -ne 0) { throw 'Portable Companion publish failed.' }

$addonZip = Join-Path $output "RuneLingo-addon-$addonVersion.zip"
$portableZip = Join-Path $output "RuneLingo-companion-$version-win-x64.zip"
$setup = Join-Path $output 'RuneLingoSetup.exe'
# ZipFile preserves forward-slash entry names for the CurseForge package.
if (Test-Path -LiteralPath $addonZip) { Remove-Item -LiteralPath $addonZip }
[IO.Compression.ZipFile]::CreateFromDirectory($addon, $addonZip, 'Optimal', $true)
$archive = [IO.Compression.ZipFile]::Open($addonZip, 'Update')
try {
    $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $projectLicense, 'RuneLingo/LICENSE')
} finally {
    $archive.Dispose()
}
Compress-Archive -LiteralPath $portableBinary, $projectLicense, $thirdPartyNotices, (Join-Path $notices 'DotNet-MIT.txt') `
    -DestinationPath $portableZip -Force
Get-FileHash -LiteralPath $setup, $addonZip, $portableZip |
    ForEach-Object { "$($_.Hash.ToLowerInvariant())  $(Split-Path -Leaf $_.Path)" } |
    Set-Content -Encoding ascii -LiteralPath (Join-Path $output 'SHA256SUMS.txt')
Get-Item -LiteralPath $setup, $addonZip, $portableZip
