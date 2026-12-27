param(
    [Parameter(Mandatory)][string]$Previous,
    [Parameter(Mandatory)][string]$Candidate
)
$ErrorActionPreference = 'Stop'
$Previous = (Resolve-Path -LiteralPath $Previous).Path
$Candidate = (Resolve-Path -LiteralPath $Candidate).Path
$oldVersion = [version](Get-Item -LiteralPath $Previous).VersionInfo.FileVersion
$newVersion = [version](Get-Item -LiteralPath $Candidate).VersionInfo.FileVersion
if ($oldVersion -ge $newVersion) { throw 'Use two different versions, oldest first.' }

$root = [IO.Directory]::CreateTempSubdirectory('KeyCase-recovery-').FullName
$target = Join-Path $root 'KeyCase.Portable.exe'
$helper = Join-Path $root 'KeyCase.Update.exe'
$settings = Join-Path $root 'Data/shortcuts.json'
$menu = Join-Path $root 'sample.keycase'
$notice = Join-Path $root 'Data/update-error.txt'
[IO.Directory]::CreateDirectory((Split-Path $settings)) | Out-Null
$content = '{"Pages":[{"Name":"Test","Shortcuts":{"16":{"Name":"Test","Target":"notepad.exe"}}}],"Favorites":{"59":{"Name":"Printers","Target":"shell:PrintersFolder"}}}'
[IO.File]::WriteAllText($menu, ($content -replace '^\{','{"FormatVersion":1,'))
[IO.File]::WriteAllText($settings, ($content -replace '^\{','{"Preferences":{"Hotkey":"Alt + Oem3"},'))
Copy-Item -LiteralPath $Previous -Destination $target
Copy-Item -LiteralPath $Candidate -Destination $helper
$oldHash = (Get-FileHash $target).Hash
$newHash = (Get-FileHash $helper).Hash
$before = Get-FileHash -LiteralPath $settings,$menu

function Test-Install([string]$case, [int]$exit, [string]$hash, [switch]$Restart) {
    if ([IO.File]::Exists($notice)) { Move-Item -LiteralPath $notice -Destination "$notice.$case" }
    $arguments = @(
        '--install-update', ('"' + $target + '"'), '2147483647', '0'
    )
    if ($Restart) { $arguments += 'hidden' }
    $process = Start-Process -FilePath $helper -ArgumentList $arguments -PassThru
    if (!$process.WaitForExit(15000)) { $process.Kill(); throw "$case timed out" }
    if ($process.ExitCode -ne $exit -or (Get-FileHash $target).Hash -ne $hash) {
        throw "$case failed with exit code $($process.ExitCode)"
    }
    foreach ($file in $before) {
        if ((Get-FileHash -LiteralPath $file.Path).Hash -ne $file.Hash) { throw "$case changed $($file.Path)" }
    }
    if ($exit -ne 0 -and ![IO.File]::Exists($notice)) { throw "$case missing error notice" }
    if (Get-ChildItem $root -Filter '.KeyCase-*.tmp*' -Force) { throw "$case left temporary files" }
    Write-Output "PASS $case"
}

$lock = [IO.File]::Open($target, 'Open', 'Read', 'Read')
try { Test-Install 'locked executable' 1 $oldHash } finally { $lock.Dispose() }
$name = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData(
    [Text.Encoding]::UTF8.GetBytes($settings.ToUpperInvariant())))
$mutex = [Threading.Mutex]::new($true, "Local\KeyCase-$name")
try { Test-Install 'another launcher owns the mutex' 1 $oldHash }
finally { $mutex.ReleaseMutex(); $mutex.Dispose() }
Test-Install 'upgrade' 0 $newHash -Restart
$app = Get-Process -Name KeyCase.Portable -ErrorAction SilentlyContinue | Where-Object Path -eq $target
if (!$app) { throw 'The upgraded portable launcher did not restart.' }
try {
    $guard = $null
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (![Threading.Mutex]::TryOpenExisting("Local\KeyCase-$name", [ref]$guard)) {
        if ($app.HasExited -or $clock.Elapsed.TotalSeconds -gt 10) { throw 'Launcher startup failed.' }
        Start-Sleep -Milliseconds 50
    }
    try {
        if ($guard.WaitOne(0)) { $guard.ReleaseMutex(); throw 'The restarted launcher did not acquire its mutex.' }
    } finally { $guard.Dispose() }
    Write-Output 'PASS restarted launcher'
} finally {
    $app.Kill()
    $app.WaitForExit()
}
Test-Install 'same version' 0 $newHash
Copy-Item -LiteralPath $Previous -Destination $helper -Force
Test-Install 'reject downgrade' 0 $newHash
Write-Output "Test files: $root"
