# green-sweep.ps1 -- resumable chunked driver for scripts/green-contracts.txt.
#
# green-gate.ps1 runs the WHOLE contract set in one process (75 cases, ~1.3 min
# each on this host). A shell/tool call cap shorter than the full set would
# leave the gate unrun, so this driver records one result per case and skips
# already-recorded names on the next invocation. It asserts the SAME contract
# green-gate.ps1 asserts, per case:
#   1. difftest.ps1 exits 0, AND
#   2. the report JSON carries ok=true (a SKIP string is not a pass).
# The final exit code is 0 only when every contract case has a PASS record.
#
# Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts/green-sweep.ps1
#     -Out .opencode/tmp/green-sweep/results.txt -BudgetMin 8
# Re-run with the same -Out until it prints "ALL GREEN".
param(
    [string]$ContractList = "",
    [string]$Out = "",
    [string]$Compiler = "mingw",
    [string]$ReportDir = "",
    [int]$BudgetMin = 8
)
$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
if ($ContractList -eq "") { $ContractList = Join-Path $PSScriptRoot "green-contracts.txt" }
if ($Out -eq "") { $Out = Join-Path $Root ".opencode/tmp/green-sweep/results.txt" }
if ($ReportDir -eq "") { $ReportDir = Join-Path $Root ".opencode/tmp/green-sweep/reports" }
$diffTest = Join-Path $PSScriptRoot "difftest.ps1"
if (-not (Test-Path -LiteralPath $ContractList)) { throw "contract list not found: $ContractList" }
if (-not (Test-Path -LiteralPath $diffTest)) { throw "difftest.ps1 not found: $diffTest" }
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Out) | Out-Null
New-Item -ItemType Directory -Force -Path $ReportDir | Out-Null

$cases = New-Object System.Collections.Generic.List[string]
foreach ($raw in [System.IO.File]::ReadAllLines($ContractList)) {
    $line = $raw.Trim()
    if ($line.Length -eq 0) { continue }
    if ($line.StartsWith("#")) { continue }
    $name = ($line -split "#")[0].Trim()
    if ($name.Length -eq 0) { continue }
    if (-not $cases.Contains($name)) { $cases.Add($name) }
}

$done = @{}
if (Test-Path -LiteralPath $Out) {
    foreach ($raw in [System.IO.File]::ReadAllLines($Out)) {
        $parts = $raw -split "`t"
        if ($parts.Count -ge 2 -and $parts[0].Trim() -eq "PASS") { $done[$parts[1].Trim()] = $true }
    }
}

$deadline = (Get-Date).AddMinutes($BudgetMin)
$failed = 0
foreach ($case in $cases) {
    if ($done.ContainsKey($case)) { continue }
    if ((Get-Date) -ge $deadline) { Write-Host "budget reached; resume with the same -Out"; break }
    $log = Join-Path $ReportDir "$case.log"
    $rc = 1
    try {
        & powershell -NoProfile -ExecutionPolicy Bypass -File $diffTest -Case $case -Compiler $Compiler -ReportDir $ReportDir *> $log
        $rc = $LASTEXITCODE
    } catch {
        $_ | Out-String | Add-Content -Path $log -Encoding UTF8
        $rc = 1
    }
    $okValue = $null
    $json = Join-Path $ReportDir "$case.$Compiler.diffreport.json"
    if (Test-Path -LiteralPath $json) {
        try { $okValue = (Get-Content -LiteralPath $json -Raw | ConvertFrom-Json).ok } catch { $okValue = $null }
    }
    $status = "FAIL"
    $stage = "exit=$rc ok=$okValue"
    if ($rc -eq 0 -and $okValue -eq $true) { $status = "PASS"; $stage = "ok=true" }
    else { $failed++ }
    $line = "{0}`t{1}`t{2}`t{3}" -f $status, $case, $stage, (Get-Date).ToString("yyyy-MM-dd HH:mm:ss")
    [System.IO.File]::AppendAllText($Out, $line + [Environment]::NewLine, (New-Object System.Text.UTF8Encoding($false)))
    if ($status -eq "PASS") { $done[$case] = $true }
    Write-Host $line
}

$passCount = @($cases | Where-Object { $done.ContainsKey($_) }).Count
$remaining = $cases.Count - $passCount - $failed
Write-Host "green-sweep: $passCount/$($cases.Count) PASS, $failed FAIL this run, $remaining not yet run"
if ($passCount -eq $cases.Count) { Write-Host "ALL GREEN"; exit 0 }
exit 1
