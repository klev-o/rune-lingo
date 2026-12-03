param(
    [Parameter(Mandatory)] [string] $Archive,
    [Parameter(Mandatory)] [string] $ProjectId,
    [Parameter(Mandatory)] [string] $GameVersionIds,
    [Parameter(Mandatory)] [string] $Changelog,
    [switch] $PublishAfterApproval
)
$ErrorActionPreference = 'Stop'
if ($ProjectId -notmatch '^[1-9][0-9]*$' -or $GameVersionIds -notmatch '^[1-9][0-9]*(\s*,\s*[1-9][0-9]*)*$') {
    throw 'Set the CurseForge project ID and the game version IDs for WoW Forever.'
}
if ([string]::IsNullOrWhiteSpace($env:CURSEFORGE_API_TOKEN)) {
    throw 'Set the CURSEFORGE_API_TOKEN secret.'
}
$file = Get-Item -LiteralPath $Archive
if ($file.Name -notmatch '^RuneLingo-addon-\d+\.\d+\.\d+\.zip$') { throw 'Expected a versioned addon ZIP.' }
$changes = (Get-Content -Raw -LiteralPath $Changelog).Trim()
if (!$changes) { throw 'The CurseForge changelog is empty.' }
$metadata = @{
    changelog = $changes
    changelogType = 'markdown'
    displayName = $file.BaseName
    gameVersions = @($GameVersionIds.Split(',') | ForEach-Object { [int]$_.Trim() })
    releaseType = 'release'
    isMarkedForManualRelease = -not $PublishAfterApproval.IsPresent
} | ConvertTo-Json -Compress
$result = Invoke-RestMethod -Method Post -Uri "https://wow.curseforge.com/api/projects/$ProjectId/upload-file" `
    -Headers @{ 'X-Api-Token' = $env:CURSEFORGE_API_TOKEN } -MaximumRedirection 0 -TimeoutSec 90 `
    -Form @{ metadata = $metadata; file = $file }
if (-not $result.id) { throw 'CurseForge did not return a file ID.' }
if ($PublishAfterApproval) {
    Write-Output "CurseForge file ID $($result.id). CurseForge will publish it after approval."
} else {
    Write-Output "CurseForge file ID $($result.id). Release it after approval in the author dashboard."
}
