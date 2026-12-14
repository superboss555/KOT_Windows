[CmdletBinding()]
param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist'), [switch]$Replace, [switch]$UpdateAssets)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$assetRoot = Join-Path $root 'assets\neon-v9'
$versionCode = [IO.File]::ReadAllText((Join-Path $root 'src\AssemblyInfo.cs'))
if ($versionCode -notmatch 'const string Version="([0-9]+\.[0-9]+\.[0-9]+)";') {
    throw 'Could not read the package version.'
}
$version = $Matches[1]
$null = [IO.Directory]::CreateDirectory($OutputDirectory)
$zip = Join-Path $OutputDirectory "KOT-Windows-v$version-win-x64.zip"
$checksum = "$zip.sha256"
$updateFolder = Join-Path $OutputDirectory "update-assets-v$version"
if ($UpdateAssets -and (Test-Path -LiteralPath $updateFolder)) {
    throw 'The update asset folder already exists; choose a clean output directory.'
}
if (!$Replace -and ((Test-Path -LiteralPath $zip) -or (Test-Path -LiteralPath $checksum))) {
    throw 'Package already exists. Use -Replace only if this is intentional.'
}
$work = Join-Path ([IO.Path]::GetTempPath()) ('kot-verified-release-' + [Guid]::NewGuid().ToString('N'))
$package = Join-Path $work 'package'
$build = Join-Path $work 'build'
$assetTarget = Join-Path $package 'assets\neon-v9'
$dirs = @{'underlay'='.jpg';'foreground'='.png';'static'='.png';'lockscreen'='.jpg';'lockscreen-ring'='.jpg';'stars'='.txt'}
$files = @('README.md','Restart-KOT.ps1','ART-CREDITS.md','LOCATION-DATA-LICENSE.md','assets/kot.ico')
$entries = @{}
foreach ($phase in 'dawn','day','dusk','night') {
    $entries.Add("$phase.jpg", (Join-Path $assetRoot "$phase.jpg"))
    foreach ($dir in $dirs.Keys) {
        $rel = $dir + '/' + $phase + $dirs[$dir]
        $entries.Add($rel,(Join-Path $assetRoot $rel))
    }
}
foreach ($f in $entries.Values) {
    if (!(Test-Path -LiteralPath $f -PathType Leaf)) { throw "Missing required game artwork: $f" }
}
$null = [IO.Directory]::CreateDirectory($assetTarget)
$emptyStarLists = @{}
foreach ($rel in $entries.Keys) {
    $dest = Join-Path $assetTarget $rel
    $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $dest))
    if ((Get-Item -LiteralPath $entries[$rel]).Length -eq 0) {
        if ($rel -notlike 'stars/*.txt') { throw "Unexpected empty artwork: $rel" }
        # GitHub cannot store an empty release asset. A blank line still defines zero stars.
        [IO.File]::WriteAllBytes($dest,[byte[]]@(10))
        $emptyStarLists[$rel] = $true
    } else {
        Copy-Item -LiteralPath $entries[$rel] -Destination $dest
    }
}
foreach ($rel in $files) {
    Copy-Item -LiteralPath (Join-Path $root $rel) -Destination (Join-Path $package $rel)
}
$null = [IO.Directory]::CreateDirectory($build)
New-Item -ItemType Junction -Path (Join-Path $build 'assets') -Target (Join-Path $package 'assets') | Out-Null
& (Join-Path $root 'build.ps1') -RequireGameArt -OutputDirectory $build -Test
$tests = Join-Path $build 'KOT.Tests.exe'
foreach ($scenario in '--settings-layout','--reopen-smoke','--refresh-map','--updates') {
    & $tests $scenario
    if ($LASTEXITCODE -ne 0) { throw "Validation failed: $scenario" }
}
$exe = Join-Path $build 'KOT Windows.exe'
if ((Get-Item -LiteralPath $exe).VersionInfo.FileVersion -ne "$version.0") { throw 'Unexpected EXE version.' }
Copy-Item -LiteralPath $exe -Destination $package
Add-Type -AssemblyName System.IO.Compression.FileSystem
$temporary = "$zip.$([Guid]::NewGuid().ToString('N')).tmp"
[IO.Compression.ZipFile]::CreateFromDirectory($package,$temporary,[IO.Compression.CompressionLevel]::Optimal,$false)
try {
    $archive = [IO.Compression.ZipFile]::OpenRead($temporary)
    try {
        $expected = @($files + 'KOT Windows.exe' + @($entries.Keys | ForEach-Object { "assets/neon-v9/$_" }))
        $found = @($archive.Entries | ForEach-Object { $_.FullName.Replace('\','/') })
        if (Compare-Object $expected $found) { throw 'Unexpected files in the ZIP; release package was not written.' }
        foreach ($rel in $entries.Keys) {
            $name = "assets/neon-v9/$rel"
            $item = $archive.Entries | Where-Object { $_.FullName.Replace('\','/') -eq $name } | Select-Object -First 1
            $stream=$item.Open()
            try { $hash=(Get-FileHash -InputStream $stream).Hash } finally {$stream.Dispose()}
            if ($emptyStarLists.ContainsKey($rel)) {
                if ($item.Length -ne 1 -or $hash -ine '01ba4719c80b6fe911b091a7c05124b64eeece964e09c058ef8f9805daca546b') { throw "Invalid blank star list: $rel" }
            } elseif ($hash -ne (Get-FileHash -LiteralPath $entries[$rel]).Hash) { throw "Artwork differs: $rel" }
        }
    } finally { $archive.Dispose() }
    if (Test-Path -LiteralPath $zip) { [IO.File]::Replace($temporary,$zip,[NullString]::Value) }
    else { [IO.File]::Move($temporary,$zip) }
    $sha = (Get-FileHash -LiteralPath $zip).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText($checksum,($sha+'  '+[IO.Path]::GetFileName($zip)+[char]10),[Text.UTF8Encoding]::new($false))
    Write-Output "Package: $zip"
    if ($UpdateAssets) {
        $assetWork=Join-Path $work 'update-assets'
        $null=[IO.Directory]::CreateDirectory($assetWork)
        $relativeFiles=@($files + 'KOT Windows.exe' + @($entries.Keys | ForEach-Object { "assets/neon-v9/$_" }))
        $list=foreach($relative in ($relativeFiles | Sort-Object)) {
            $source=Get-Item -LiteralPath (Join-Path $package $relative)
            $digest=(Get-FileHash -LiteralPath $source.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
            $asset=Join-Path $assetWork "kot-file-$digest.bin"
            if(!(Test-Path -LiteralPath $asset)) { Copy-Item -LiteralPath $source.FullName -Destination $asset }
            if((Get-FileHash -LiteralPath $asset -Algorithm SHA256).Hash.ToLowerInvariant() -ne $digest) {
                throw "Update asset differs from package: $relative"
            }
            [ordered]@{path=$relative;size=$source.Length;sha256=$digest}
        }
        $json=[ordered]@{schema=1;version=$version;files=@($list)} | ConvertTo-Json -Depth 5 -Compress
        [IO.File]::WriteAllText((Join-Path $assetWork 'kot-update.json'),$json,[Text.UTF8Encoding]::new($false))
        $null=[IO.Directory]::CreateDirectory($updateFolder)
        Get-ChildItem -LiteralPath $assetWork -File | Copy-Item -Destination $updateFolder
        Write-Output "Optional GitHub update assets: $updateFolder"
    }
} finally{
    if(Test-Path -LiteralPath $temporary){Remove-Item -LiteralPath $temporary}
}

