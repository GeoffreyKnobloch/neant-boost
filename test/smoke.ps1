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
if (-not $auditObj.CPU -or $auditObj.RamTotalGb -le 0) {
    throw "Audit JSON missing expected hardware fields."
}
Write-Host "   PASS: NeantBoost.ps1 -Audit returned valid hardware report ($($auditObj.CPU))."

if (Test-Path $exe) {
    Write-Host "3. Running NeantBoost.exe --audit (read-only)..."
    $tmp = Join-Path $env:TEMP ("neant-boost-smoke-" + [guid]::NewGuid().ToString("N") + ".md")
    $p = Start-Process -FilePath $exe -ArgumentList "--audit --out `"$tmp`"" -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "NeantBoost.exe exited with code $($p.ExitCode)" }
    $md = Get-Content $tmp -Raw
    Remove-Item $tmp -Force -ErrorAction SilentlyContinue
    if ($md -notmatch "NEANT BOOST" -or $md -notmatch "## Findings") {
        throw "NeantBoost.exe --audit output invalid."
    }
    Write-Host "   PASS: NeantBoost.exe --audit produced valid Markdown audit report."
    Write-Host $md
}
Write-Host "ALL NEANT BOOST SMOKE TESTS PASSED!"
