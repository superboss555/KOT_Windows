param([switch]$Test,[switch]$Public,[switch]$RequireGameArt,[switch]$Bridge,[string]$OutputDirectory=$PSScriptRoot)
$ErrorActionPreference = 'Stop'
if (!(Test-Path -LiteralPath $OutputDirectory -PathType Container)) { New-Item -Path $OutputDirectory -ItemType Directory | Out-Null }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw '.NET Framework compiler is missing.' }
$out = Join-Path $OutputDirectory 'KOT Windows.exe'
$icon = Join-Path $PSScriptRoot 'assets\kot.ico'
$manifest = Join-Path $PSScriptRoot 'src\KOT.manifest'
$defines = @()
if ($Bridge) { $defines += '/define:KOT_UPDATE_BRIDGE'; if ($Test) { throw 'Bridge cannot be a test build.' } }
$gameArt = Test-Path -LiteralPath (Join-Path $PSScriptRoot 'assets\neon-v9') -PathType Container
if ($RequireGameArt -and ($Public -or !$gameArt)) { throw 'The release requires assets/neon-v9; generic artwork is not allowed.' }
if ($Public -or !$gameArt) { $defines += '/define:KOT_PUBLIC_RELEASE' }
# Ship only known, external art. Staged builds are independently runnable.
$pack = if ($Public -or !$gameArt) { 'neon-public' } else { 'neon-v9' }
$artFiles = @('signature.png')
foreach ($phase in 'dawn','day','dusk','night') {
    $artFiles += @("$phase.jpg","background/$phase.jpg","underlay/$phase.jpg","foreground/$phase.png",
        "shade/$phase.png","static/$phase.png","lockscreen-ring/$phase.jpg","stars/$phase.txt")
    if ($pack -eq 'neon-v9') { $artFiles += "lockscreen/$phase.jpg" }
}
if ($pack -eq 'neon-v9') { $artFiles += & (Join-Path $PSScriptRoot 'art\Backgrounds.ps1') }
if ($pack -eq 'neon-v9') { $artFiles += & (Join-Path $PSScriptRoot 'art\Characters.ps1') }
if (!$Bridge) {
    $relativeFiles = @('assets/kot.ico') + @($artFiles | ForEach-Object { "assets/$pack/$_" })
    foreach ($relative in $relativeFiles) {
        $source = Join-Path $PSScriptRoot $relative
        $dest = Join-Path $OutputDirectory $relative
        if (!(Test-Path -LiteralPath $source -PathType Leaf)) { throw "Missing external art: $relative" }
        if ([IO.Path]::GetFullPath($source) -eq [IO.Path]::GetFullPath($dest)) { continue }
        if ((Test-Path -LiteralPath $dest -PathType Leaf) -and
            (Get-FileHash -LiteralPath $source).Hash -eq (Get-FileHash -LiteralPath $dest).Hash) { continue }
        $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $dest))
        Copy-Item -LiteralPath $source -Destination $dest -Force
    }
}
$main = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' -File | ForEach-Object FullName)
$refs = @('/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll','/r:Accessibility.dll')
$wpf = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF'
foreach ($name in 'UIAutomationClient.dll','UIAutomationTypes.dll','WindowsBase.dll') {
    $dll = Join-Path $wpf $name
    if (!(Test-Path -LiteralPath $dll)) { throw "Missing Windows accessibility library: $name" }
    $refs += "/r:$dll"
}
$sdkRoot = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\UnionMetadata'
$winmd = Get-ChildItem -Path (Join-Path $sdkRoot '*\Windows.winmd') -File | Where-Object { $_.Directory.Name -match '^\d+\.\d+\.\d+\.\d+$' } | Sort-Object { [version]$_.Directory.Name } -Descending | Select-Object -First 1
$frameworkRefs = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework'
$runtimeContract = Get-ChildItem -Path (Join-Path $frameworkRefs '*\Facades\System.Runtime.dll') -File | Sort-Object { [version]$_.Directory.Parent.Name.TrimStart('v') } | Select-Object -First 1
if(!$winmd -or !$runtimeContract){throw 'Windows SDK and .NET Framework developer targeting pack are required to build lock-screen support.'}
$refs += "/r:$($winmd.FullName)","/r:$($runtimeContract.FullName)","/r:$(Join-Path (Split-Path $csc) 'System.Runtime.WindowsRuntime.dll')"
& $csc /nologo /optimize+ /platform:x64 /target:winexe /main:KOT.Program "/win32icon:$icon" "/win32manifest:$manifest" "/out:$out" @defines @refs @main
if ($LASTEXITCODE -ne 0) { throw 'Application build failed.' }
if ($Test) {
    $testExe = Join-Path $OutputDirectory 'KOT.Tests.exe'
    & $csc /nologo /optimize+ /platform:x64 /target:exe /main:KOT.Tests "/win32icon:$icon" "/win32manifest:$manifest" "/out:$testExe" @defines @refs @main (Join-Path $PSScriptRoot 'tests\Tests.cs') (Join-Path $PSScriptRoot 'tests\WallpaperLayoutTests.cs') (Join-Path $PSScriptRoot 'tests\SettingsLayoutTests.cs') (Join-Path $PSScriptRoot 'tests\UpdateTests.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
}
