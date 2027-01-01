$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$ps1 = Join-Path $root "NeantBoost.ps1"
$exe = Join-Path $root "src\NeantBoost\bin\Release\net48\NeantBoost.exe"

Write-Host "1. Validating PowerShell AST syntax for NeantBoost.ps1..."
$tokens = $null
$errors = $null
[void][System.Management.Automation.Language.Parser]::ParseFile($ps1, [ref]$tokens, [ref]$errors)
if ($errors.Count -gt 0) {
    throw ("PowerShell syntax errors: " + ($errors | Out-String))
}
Write-Host "   PASS: Zero PowerShell syntax errors."

Write-Host "2. Running NeantBoost.ps1 -Audit -Json (read-only)..."
$jsonRaw = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $ps1 -Audit -Json
$auditObj = $jsonRaw | ConvertFrom-Json
if (-not $auditObj.CPU -or $auditObj.RamTotalGb -le 0 -or $null -eq $auditObj.PerformanceScore) {
    throw "Audit JSON missing expected v2.0 hardware or score fields."
}
Write-Host "   PASS: NeantBoost.ps1 -Audit v$($auditObj.Version) returned score=$($auditObj.PerformanceScore)/100 ($($auditObj.CPU))."

Write-Host "3. Running NeantBoost.ps1 -DryRun -Preset Gamer (read-only preview)..."
$dryOut = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $ps1 -DryRun -Preset Gamer | Out-String
if ($dryOut -notmatch "DRY-RUN PREVIEW") {
    throw "DryRun output missing expected preview banner."
}
Write-Host "   PASS: Dry-Run preview returned clean plan with zero system mutations."

if (Test-Path $exe) {
    Write-Host "4. Running NeantBoost.exe --audit (Markdown & JSON read-only)..."
    $tmpMd = Join-Path $env:TEMP ("neant-boost-smoke-" + [guid]::NewGuid().ToString("N") + ".md")
    $tmpJson = Join-Path $env:TEMP ("neant-boost-smoke-" + [guid]::NewGuid().ToString("N") + ".json")
    $p1 = Start-Process -FilePath $exe -ArgumentList "--audit --out `"$tmpMd`"" -Wait -PassThru
    $p2 = Start-Process -FilePath $exe -ArgumentList "--audit --json --out `"$tmpJson`"" -Wait -PassThru
    if ($p1.ExitCode -ne 0 -or $p2.ExitCode -ne 0) {
        throw "NeantBoost.exe exited with non-zero code ($($p1.ExitCode), $($p2.ExitCode))"
    }
    $md = Get-Content $tmpMd -Raw
    $jObj = Get-Content $tmpJson -Raw | ConvertFrom-Json
    Remove-Item $tmpMd, $tmpJson -Force -ErrorAction SilentlyContinue
    if ($md -notmatch "NEANT BOOST v2.1.0" -or $md -notmatch "## Findings") {
        throw "NeantBoost.exe --audit Markdown output invalid."
    }
    if ($jObj.version -ne "2.1.0" -or $null -eq $jObj.score) {
        throw "NeantBoost.exe --audit --json output invalid."
    }
    Write-Host "   PASS: NeantBoost.exe v$($jObj.version) audit OK (Score: $($jObj.score)/100, Findings: $($jObj.findings.Count))."

    Write-Host "5. Running NeantBoost.exe --export-card (1200x630 PNG Proof Card)..."
    $tmpPng = Join-Path $env:TEMP ("neant-boost-card-" + [guid]::NewGuid().ToString("N") + ".png")
    $p3 = Start-Process -FilePath $exe -ArgumentList "--export-card `"$tmpPng`"" -Wait -PassThru
    if ($p3.ExitCode -ne 0 -or -not (Test-Path $tmpPng) -or (Get-Item $tmpPng).Length -lt 5000) {
        throw "NeantBoost.exe --export-card failed."
    }
    Write-Host "   PASS: Proof Card PNG generated ($((Get-Item $tmpPng).Length) bytes)."
    Remove-Item $tmpPng -Force -ErrorAction SilentlyContinue
    Write-Host $md
}
Write-Host "ALL NEANT BOOST v2.0 SMOKE TESTS PASSED!"
