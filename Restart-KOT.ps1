[CmdletBinding()]
param(
    [switch]$StopOnly,
    [switch]$ShowSettings
)
$ErrorActionPreference = 'Stop'
$exe = Get-Item -LiteralPath (Join-Path $PSScriptRoot 'KOT Windows.exe')
$fullName = [IO.Path]::GetFullPath($exe.FullName)
$sessionId = (Get-Process -Id $PID).SessionId
# Блокируем параллельные перезапуски этой установки.
$sha = [System.Security.Cryptography.SHA256]::Create()
try {
    $tag = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($fullName.ToUpperInvariant()))).Replace('-', '')
} finally {
    $sha.Dispose()
}
$guard = New-Object System.Threading.Mutex -ArgumentList $false, ('Local\KOT.Windows.Restart.' + $tag)
$locked = $false
try {
    try { $locked = $guard.WaitOne(0) }
    catch [System.Threading.AbandonedMutexException] { $locked = $true }
    if (!$locked) { throw 'KOT Windows уже перезапускается.' }

    # Фильтруем по полному пути и текущему сеансу, не только по имени.
    Write-Verbose ("Restart target: " + $fullName + "; session " + $sessionId)
    $instances = @(Get-Process -Name 'KOT Windows' -ErrorAction SilentlyContinue | Where-Object {
        Write-Verbose ("Found " + $_.Id + ": " + $_.Path + "; session " + $_.SessionId)
        $_.SessionId -eq $sessionId -and
        $_.Path -and
        [string]::Equals([IO.Path]::GetFullPath($_.Path), $fullName, [StringComparison]::OrdinalIgnoreCase)
    })
    foreach ($instance in $instances) {
        if ($instance.HasExited) { continue }
        # Дескриптор остаётся привязан к проверенному процессу, даже если PID освободится.
        $null = $instance.Handle
        $signalled = $false
        try {
            $signal = [Threading.EventWaitHandle]::OpenExisting(('Local\KOT.Windows.Stop.' + $instance.Id))
            try { $signalled = $signal.Set() } finally { $signal.Dispose() }
        } catch [Threading.WaitHandleCannotBeOpenedException] {}

        if ($signalled -and $instance.WaitForExit(3500)) {
            Write-Output ('KOT stopped normally: ' + $instance.Id)
            continue
        }
        try {
            if (!$instance.HasExited) { $instance.Kill() }
        } catch [InvalidOperationException] {
            if (!$instance.HasExited) { throw }
        }
        if (!$instance.WaitForExit(5000)) { throw 'Не удалось остановить текущий KOT Windows.' }
        Write-Output ('KOT stopped forcibly: ' + $instance.Id)
    }

    if (!$StopOnly) {
        if ($ShowSettings) {
            $next = Start-Process -FilePath $fullName -WorkingDirectory $PSScriptRoot -PassThru
        } else {
            $next = Start-Process -FilePath $fullName -WorkingDirectory $PSScriptRoot -ArgumentList '--tray' -WindowStyle Hidden -PassThru
        }
        if ($next.WaitForExit(1100)) { throw ('Новый процесс KOT завершился сразу: код ' + $next.ExitCode) }
        Write-Output ('KOT started: ' + $next.Id)
    }
}
finally {
    if ($locked) { $guard.ReleaseMutex() }
    $guard.Dispose()
}
