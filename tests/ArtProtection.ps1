param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference='Stop'
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$type=$assembly.GetType('KOT.BuiltInArt',$true)
$pack=$assembly.GetType('KOT.Looks').GetField('ArtPack').GetRawConstantValue()
if(@($assembly.GetManifestResourceNames() | Where-Object { $_.StartsWith('assets/') }).Count){throw 'Art is still embedded in the EXE'}
$names=@($type.GetMethod('Files',[Reflection.BindingFlags]'NonPublic,Static').Invoke($null,$null) | ForEach-Object { "assets/$pack/$_" })
$expected=if($pack -eq 'neon-public'){33}else{152}
if($names.Count -ne $expected -or @($names|Sort-Object -Unique).Count -ne $expected){throw "Unexpected art count: $($names.Count)"}
$root=Join-Path ([IO.Path]::GetTempPath()) ("kot-guard-"+[Guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $root
function Open-ArtFixture {
    [Activator]::CreateInstance($type,[Reflection.BindingFlags]'NonPublic,Instance',$null,[object[]]@([string]$root),$null)
}
try {
    foreach($name in $names){
        $source=Join-Path (Split-Path -Parent (Resolve-Path -LiteralPath $Exe).Path) $name
        $target=Join-Path $root $name
        $null=[IO.Directory]::CreateDirectory((Split-Path -Parent $target))
        Copy-Item -LiteralPath $source -Destination $target
    }
    $guard=Open-ArtFixture
    try {
        foreach($name in $names){
            $path=Join-Path $root $name
            $original=Join-Path (Split-Path -Parent (Resolve-Path -LiteralPath $Exe).Path) $name
            if((Get-FileHash -LiteralPath $path).Hash -ne (Get-FileHash -LiteralPath $original).Hash){throw "External asset mismatch: $name"}
            try { [IO.File]::Delete($path); throw "Deletion succeeded: $name" }
            catch [IO.IOException] { if(($_.Exception.GetBaseException().HResult -band 65535) -ne 32){throw} }
        }
        $other=Join-Path $root "assets/$pack/user.jpg"
        [IO.File]::WriteAllText($other,'user')
        [IO.File]::Delete($other)
    } finally { $guard.Dispose() }
    $missing=Join-Path $root "assets/$pack/background/dawn.jpg"
    $existing=Join-Path $root "assets/$pack/day.jpg"
    [IO.File]::Delete($missing)
    [IO.File]::WriteAllText($existing,'keep')
    $guard=Open-ArtFixture
    try {
        if(Test-Path -LiteralPath $missing){throw 'Missing file was unexpectedly created'}
        if([IO.File]::ReadAllText($existing) -ne 'keep'){throw 'Existing file was overwritten'}
    } finally { $guard.Dispose() }
    Write-Output "Protected $expected external files. Shutdown unlock and unrelated files OK."
} finally {
    $target=(Resolve-Path -LiteralPath $root).Path
    if((Split-Path $target -Parent) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and
       (Split-Path $target -Leaf) -match '^kot-guard-[0-9a-f]{32}$'){
        Remove-Item -LiteralPath $target -Recurse -Force
    }
}
