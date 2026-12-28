# Runs the kit's offline behaviour tests (no Unity needed). Needs the .NET SDK 8 or newer:
#   winget install Microsoft.DotNet.SDK.10
# Usage, from anywhere:  ./Tools/Verification/run-tests.ps1          (all tests)
#                        ./Tools/Verification/run-tests.ps1 B0       (tests whose name contains "B0")
param([string]$Filter = "")

$tests = Join-Path $PSScriptRoot "Tests"
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host "The .NET SDK isn't installed. Run: winget install Microsoft.DotNet.SDK.10" -ForegroundColor Yellow
    exit 2
}
if ($Filter) { dotnet run --project $tests -- $Filter } else { dotnet run --project $tests }
exit $LASTEXITCODE
