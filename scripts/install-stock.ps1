[CmdletBinding(SupportsShouldProcess)]
param(
    [string] $OsuDataDirectory,
    [string] $OsuExe
)

$ErrorActionPreference = 'Stop'
$expectedVersion = '2026.1117.0-lazer+078f5a226368e62fd2974f8eb167303b41d71cab'
$addonName = 'osu.Game.Rulesets.ReformPreview.dll'
$supportName = 'ReformPreview-2026.1117.0'
$knownPreviousAddons = @(
    '4F62422B5538CFA65BB505E759A0396C898CEB52B2A91F79E6103107260072D9',
    'B8645121AFCB8C2FFB96CC9EA89A04A8E3DBD77890F7E771CB87B4B2B9C9DF29',
    '34504835B52F7DDFC095D176D3249073B0F8E14D4FD2A2E3834D8AC3D4611467'
)
$supportFiles = @(
    'Acornima.dll', 'Jint.dll', 'reform/evaluate.mjs', 'vendor/reform/dan_bridge.js',
    'vendor/reform/dan_calibration.js', 'vendor/reform/dan_rank.js', 'vendor/reform/LICENSE', 'vendor/reform/osu_parser.js'
)

function Assert-DirectoryNotLink([string] $Path) {
    if (Test-Path -LiteralPath $Path) {
        $item = Get-Item -LiteralPath $Path -Force
        if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Expected a regular directory at $Path."
        }
    }
}

function Read-Sha256([string] $Path) {
    $algorithm = [Security.Cryptography.SHA256]::Create()
    $stream = $null
    try {
        $stream = [IO.File]::OpenRead($Path)
        return [BitConverter]::ToString($algorithm.ComputeHash($stream)).Replace('-', '')
    }
    finally {
        if ($stream) { $stream.Dispose() }
        $algorithm.Dispose()
    }
}

if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
    throw 'This package supports Windows. Extract and install it on Windows.'
}
if (-not $OsuExe) {
    $OsuExe = Join-Path $env:LOCALAPPDATA 'osulazer/current/osu!.exe'
}
if (-not (Test-Path -LiteralPath $OsuExe -PathType Leaf)) {
    throw "Could not find osu!lazer at $OsuExe. Set -OsuExe to the path of osu!.exe."
}
$game = Get-Item -LiteralPath $OsuExe
if ($game.VersionInfo.ProductVersion -ne $expectedVersion) {
    throw "This build requires $expectedVersion. Detected '$($game.VersionInfo.ProductVersion)' at $($game.FullName)."
}

if (-not $OsuDataDirectory) {
    $OsuDataDirectory = Join-Path $env:APPDATA 'osu'
    if (Test-Path -LiteralPath (Join-Path $OsuDataDirectory 'storage.ini')) {
        throw 'osu!lazer has a storage configuration. Pass its actual data directory with -OsuDataDirectory.'
    }
}
if (-not (Test-Path -LiteralPath $OsuDataDirectory -PathType Container)) {
    throw "Data directory not found at $OsuDataDirectory. Open osu!lazer once or pass -OsuDataDirectory."
}
$dataRoot = (Get-Item -LiteralPath $OsuDataDirectory).FullName
$rulesetRoot = [IO.Path]::GetFullPath((Join-Path $dataRoot 'rulesets'))
$supportRoot = [IO.Path]::GetFullPath((Join-Path $rulesetRoot $supportName))
$ratingRoot = Join-Path $rulesetRoot 'ReformPreview-data'
$backupRoot = Join-Path $dataRoot 'ReformPreview-backups'
Assert-DirectoryNotLink $rulesetRoot
Assert-DirectoryNotLink $supportRoot
Assert-DirectoryNotLink $ratingRoot
Assert-DirectoryNotLink $backupRoot

$manifestPath = Join-Path $PSScriptRoot 'manifest.json'
if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
    throw 'manifest.json is missing. Extract the full release ZIP before running Install.ps1.'
}
$manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
$addonPath = "rulesets/$addonName"
$payloadPaths = @($addonPath) + @($supportFiles | ForEach-Object { "rulesets/$supportName/$_" })
if ($manifest.lazerProductVersion -ne $expectedVersion -or @($manifest.files.PSObject.Properties).Count -ne $payloadPaths.Count) {
    throw 'Package manifest does not match the supported version and file list.'
}
$hashes = @{}
foreach ($path in $payloadPaths) {
    $hash = [string] $manifest.files.PSObject.Properties[$path].Value
    $payload = Join-Path $PSScriptRoot $path
    if ($hash -notmatch '\A[0-9A-Fa-f]{64}\z' -or -not (Test-Path -LiteralPath $payload -PathType Leaf) -or (Read-Sha256 $payload) -ne $hash) {
        throw "Package file is missing or fails its SHA-256 check: $path."
    }
    $hashes[$path] = $hash
}

$hasSupport = Test-Path -LiteralPath $supportRoot -PathType Container
if ($hasSupport) {
    foreach ($path in $supportFiles) {
        $installed = Join-Path $supportRoot $path
        if (-not (Test-Path -LiteralPath $installed -PathType Leaf) -or (Read-Sha256 $installed) -ne $hashes["rulesets/$supportName/$path"]) {
            throw "The existing support directory differs at $installed. Move that directory aside before retrying."
        }
    }
}
$addonTarget = Join-Path $rulesetRoot $addonName
$existingHash = $null
if (Test-Path -LiteralPath $addonTarget) {
    $file = Get-Item -LiteralPath $addonTarget -Force
    if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected a regular DLL at $addonTarget."
    }
    $existingHash = Read-Sha256 $addonTarget
    if ($existingHash -ne $hashes[$addonPath] -and $existingHash -notin $knownPreviousAddons) {
        throw "An unrecognized DLL exists at $addonTarget. Back it up separately before installing."
    }
}
if (-not $PSCmdlet.ShouldProcess($rulesetRoot, 'Install the Reform Preview ruleset')) {
    return
}
if (Get-Process -Name 'osu!' -ErrorAction SilentlyContinue) {
    throw 'Close osu!lazer before installing, then run this installer again.'
}

[void] [IO.Directory]::CreateDirectory($rulesetRoot)
$installationId = [Guid]::NewGuid().ToString('N')
$stagedSupport = [IO.Path]::GetFullPath((Join-Path $rulesetRoot ".reform-support-$installationId"))
$stagedAddon = Join-Path $rulesetRoot ".reform-addon-$installationId.tmp"
$backup = $null
if ([IO.Path]::GetDirectoryName($stagedSupport) -ne $rulesetRoot -or [IO.Path]::GetDirectoryName($supportRoot) -ne $rulesetRoot) {
    throw 'Could not verify the installation paths.'
}

try {
    if (-not $hasSupport) {
        foreach ($path in $supportFiles) {
            $relative = "rulesets/$supportName/$path"
            $destination = Join-Path $stagedSupport $path
            [void] [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
            [IO.File]::Copy((Join-Path $PSScriptRoot $relative), $destination, $false)
            if ((Read-Sha256 $destination) -ne $hashes[$relative]) {
                throw "Copied support file failed the SHA-256 check: $path."
            }
        }
        [IO.Directory]::Move($stagedSupport, $supportRoot)
    }

    [void] [IO.Directory]::CreateDirectory($ratingRoot)
    $ratingFile = Join-Path $ratingRoot 'ratings.json'
    if (-not (Test-Path -LiteralPath $ratingFile)) {
        $stream = [IO.File]::Open($ratingFile, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try {
            $bytes = [Text.Encoding]::UTF8.GetBytes("[]`n")
            $stream.Write($bytes, 0, $bytes.Length)
            $stream.Flush($true)
        }
        finally { $stream.Dispose() }
    }

    if ($existingHash -ne $hashes[$addonPath]) {
        [IO.File]::Copy((Join-Path $PSScriptRoot $addonPath), $stagedAddon, $false)
        if ((Read-Sha256 $stagedAddon) -ne $hashes[$addonPath]) {
            throw 'Copied Reform Preview DLL failed its SHA-256 check.'
        }
        if ($existingHash) {
            if ((Read-Sha256 $addonTarget) -ne $existingHash) {
                throw 'The installed DLL changed during the update. Retry the installer.'
            }
            [void] [IO.Directory]::CreateDirectory($backupRoot)
            $backup = Join-Path $backupRoot "ReformPreview-$installationId.dll"
            [IO.File]::Replace($stagedAddon, $addonTarget, $backup)
        }
        else {
            [IO.File]::Move($stagedAddon, $addonTarget)
        }
    }
}
finally {
    if ([IO.File]::Exists($stagedAddon)) { [IO.File]::Delete($stagedAddon) }
    if ([IO.Directory]::Exists($stagedSupport)) { [IO.Directory]::Delete($stagedSupport, $true) }
}

if ((Read-Sha256 $addonTarget) -ne $hashes[$addonPath]) {
    throw 'Installed Reform Preview DLL failed its SHA-256 check.'
}
Write-Output 'Reform Preview is installed. Open osu!lazer and select an osu!taiko beatmap in Solo.'
Write-Output "Ratings: $ratingFile"
if ($backup) { Write-Output "Previous plugin backup: $backup" }
