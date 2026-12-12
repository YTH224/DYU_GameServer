[CmdletBinding()]
param(
    [ValidateSet('Score','Time')] [string] $Scenario = 'Score',
    [string] $OutputDirectory = (Join-Path ([IO.Path]::GetTempPath()) ('FishArena-Playtest-' + [guid]::NewGuid().ToString('N').Substring(0,8))),
    [int] $LoginPort = 7776
)
$ErrorActionPreference = 'Stop'
$player = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../Release/Client/FishArena.exe')).Path
$null = New-Item -ItemType Directory -Path $OutputDirectory -Force
$output = (Resolve-Path -LiteralPath $OutputDirectory).Path
$token = [guid]::NewGuid().ToString('N').Substring(0,8)
$roles = if ($Scenario -eq 'Score') { 'hunter','scout' } else { 'timerA','timerB' }
$processes = @()
try {
    foreach ($role in $roles) {
        $name = $role.Substring(0,1).ToUpperInvariant() + $token
        $log = Join-Path $output ($role + '.log')
        $arguments = '--login-port ' + $LoginPort +
            ' --pilot ' + $role + ' --test-id test_' + $role + '_' + $token +
            ' --test-name ' + $name + $role.Substring($role.Length-1) + ' --proof "' + $output + '" -logFile "' + $log + '"'
        $processes += Start-Process -FilePath $player -WorkingDirectory (Split-Path $player) -ArgumentList $arguments -PassThru -WindowStyle Hidden
    }
    $until = (Get-Date).AddSeconds(330)
    while (($processes | Where-Object { !$_.HasExited }) -and (Get-Date) -lt $until) {
        Start-Sleep -Milliseconds 500
    }
    if ($processes | Where-Object { !$_.HasExited -or $_.ExitCode -ne 0 }) { throw "Player run failed. Logs: $output" }
    $records = @($roles | ForEach-Object { Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $output ($_+'-result.json')) | ConvertFrom-Json })
    $expected = if ($Scenario -eq 'Score') { 'Score' } else { 'Time' }
    foreach ($record in $records) {
        if ($record.Gid -lt 1 -or $record.MovedPlayers -lt 2 -or $record.DuplicatePickups -ne 0 -or !$record.HistoryRoundTrip -or !$record.InitialHistory -or $record.Reason -ne $expected) {
            throw "Unexpected match or history result. See $output"
        }
        foreach ($imageKind in @('game','result')) {
            $image = Get-Item -LiteralPath (Join-Path $output ($record.Role+'-'+$imageKind+'.png'))
            if ($image.Length -lt 1000) { throw "Missing frame: $image" }
        }
    }
    if ($records[0].Room -ne $records[1].Room -or $records[0].Gid -ne $records[1].Gid -or $records[0].Winner -ne $records[1].Winner) {
        throw 'The two players disagree about the match.'
    }
    $ranks = @($records | ForEach-Object { $_.Rank } | Sort-Object)
    $winner = @($records | Where-Object { $_.Rank -eq 1 })
    if (($ranks -join ',') -ne '1,2' -or $winner[0].Nickname -ne $records[0].Winner) {
        throw 'The final rankings do not identify a single winner.'
    }
    if ($Scenario -eq 'Score' -and $winner[0].Score -lt 300) {
        throw 'The winner did not reach the configured 300-point goal.'
    }
    foreach ($record in $records) {
        if ($record.CountdownMs -lt 2800 -or $record.CountdownMs -gt 4000 -or $record.Snapshots -lt 1) {
            throw 'The client did not observe the countdown and live snapshots.'
        }
        if ($Scenario -eq 'Time' -and ($record.RoundMs -lt 179500 -or $record.RoundMs -gt 182000)) {
            throw 'The client did not observe the configured three-minute round.'
        }
    }
    $records | Select-Object Role,Room,Gid,Reason,Winner,Rank,Score,Kills,Deaths,Items,MovedPlayers,SeenRespawns | Format-Table -AutoSize
    Write-Output "Screenshots, player logs and results: $output"
}
finally {
    foreach ($process in $processes) {
        if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() }
    }
}
