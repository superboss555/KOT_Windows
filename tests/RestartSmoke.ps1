$ErrorActionPreference='Stop'
$root=Join-Path $env:TEMP ('KOT-restart-test-'+[Guid]::NewGuid().ToString('N'))
$test=Join-Path $root 'target'
$other=Join-Path $root 'other'
New-Item -ItemType Directory -Path $test,$other | Out-Null
$project=Split-Path -Parent $PSScriptRoot
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$testExe=Join-Path $test 'KOT Windows.exe'
$otherExe=Join-Path $other 'KOT Windows.exe'
$restart=Join-Path $test 'Restart-KOT.ps1'
Copy-Item -LiteralPath (Join-Path $project 'Restart-KOT.ps1') -Destination $restart
& $csc /nologo /target:exe "/out:$testExe" (Join-Path $PSScriptRoot 'RestartFixture.cs')
if($LASTEXITCODE -ne 0){throw 'Fixture build failed.'}
Copy-Item -LiteralPath $testExe -Destination $otherExe
function Wait-StopSignal([int]$procId) {
    $timer=[Diagnostics.Stopwatch]::StartNew()
    do {
        try { $event=[Threading.EventWaitHandle]::OpenExisting(('Local\KOT.Windows.Stop.'+$procId));$event.Dispose();return }
        catch [Threading.WaitHandleCannotBeOpenedException] { Start-Sleep -Milliseconds 25 }
    } while ($timer.ElapsedMilliseconds -lt 3000)
    throw 'Fixture did not register its signal.'
}
$instances=@()
try{
    $neighbor=Start-Process -FilePath $otherExe -ArgumentList '--hang' -WindowStyle Hidden -PassThru
    $instances+=,$neighbor
    $original=Start-Process -FilePath $testExe -WindowStyle Hidden -PassThru
    $instances+=,$original
    Wait-StopSignal $original.Id
    $normal=@(& $restart)
    if (($normal -join ' ') -notmatch 'KOT started: (\d+)') { throw 'Restart did not launch a successor.' }
    $successor=Get-Process -Id ([int]$Matches[1])
    $instances+=,$successor
    if (($normal -join ' ') -notmatch 'KOT stopped normally:') { throw ('Graceful restart was not observed: '+($normal -join ', ')) }
    if (!$original.HasExited -or $successor.Id -eq $original.Id -or $neighbor.HasExited){throw 'Graceful restart identity check failed.'}
    $stop=@(& $restart -StopOnly)
    if (!$successor.WaitForExit(1000) -or $neighbor.HasExited){throw 'Stop-only damaged adjacent copy or did not stop the target.'}
    $frozen=Start-Process -FilePath $testExe -ArgumentList '--hang' -WindowStyle Hidden -PassThru
    $instances+=,$frozen
    Wait-StopSignal $frozen.Id
    $forced=@(& $restart)
    if (($forced -join ' ') -notmatch 'KOT started: (\d+)') { throw 'Forced restart did not launch a successor.' }
    $forceSuccessor=Get-Process -Id ([int]$Matches[1])
    $instances+=,$forceSuccessor
    if (($forced -join ' ') -notmatch 'KOT stopped forcibly:' -or !$frozen.HasExited -or $neighbor.HasExited){throw 'Forced restart identity check failed.'}
    'Restart checks passed: graceful shutdown, successor launched, force fallback, stop-only mode, same-name neighbor unaffected.'
}
finally {
    # Только процессы, запущенные этим тестом из его временной папки.
    foreach($p in $instances){if(!$p.HasExited){$p.Kill();$null=$p.WaitForExit(5000)}}
}
