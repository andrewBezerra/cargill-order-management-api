#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Local quality gate: restore, formatting, build (warnings as errors), all tests with coverage, coverage report.

.DESCRIPTION
    The repository has no hosted CI, so this script is the gate to run before committing. Integration tests start a
    disposable PostgreSQL container, so Docker or Podman must be running.

.PARAMETER Mutation
    Also runs Stryker.NET mutation testing on the Domain and Application layers (slow: several minutes).

.EXAMPLE
    ./build.ps1
    ./build.ps1 -Mutation
#>
param([switch]$Mutation)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

function Step([string]$name, [scriptblock]$action) {
    Write-Host "==> $name" -ForegroundColor Cyan
    & $action
    if ($LASTEXITCODE -ne 0) { throw "$name failed (exit code $LASTEXITCODE)." }
}

Step 'Restore tools' { dotnet tool restore }
Step 'Restore' { dotnet restore OrderManagement.slnx }
Step 'Check formatting and code style' { dotnet format OrderManagement.slnx --verify-no-changes --no-restore }
Step 'Build (warnings are errors)' { dotnet build OrderManagement.slnx -c Release --no-restore }

Get-ChildItem tests -Recurse -Directory -Filter TestResults | Remove-Item -Recurse -Force
# One run per test project, each with its own results folder, so the coverage files do not overwrite each other.
foreach ($project in Get-ChildItem tests -Recurse -Filter *.csproj) {
    $results = Join-Path $project.DirectoryName 'TestResults'
    Step "Test with coverage: $($project.BaseName)" {
        dotnet test --project $project.FullName -c Release --no-build --results-directory $results `
            --coverage --coverage-output-format cobertura --coverage-output coverage.cobertura.xml
    }
}

Step 'Coverage report' {
    dotnet reportgenerator `
        "-reports:tests/**/TestResults/coverage.cobertura.xml" `
        "-targetdir:coverage" `
        "-reporttypes:Html;TextSummary;MarkdownSummaryGithub" `
        "-assemblyfilters:+OrderManagement.*;-*Tests*" `
        "-classfilters:-*.Migrations.*"
}
Get-Content coverage/Summary.txt | Select-Object -First 16

if ($Mutation) {
    foreach ($project in 'OrderManagement.Domain', 'OrderManagement.Application') {
        Push-Location "src/$project"
        try {
            Step "Mutation testing: $project" {
                dotnet stryker --test-runner mtp --test-project "../../tests/$project.UnitTests/$project.UnitTests.csproj" `
                    --reporter html --reporter cleartext --output "../../StrykerOutput/$project"
            }
        }
        finally {
            Pop-Location
        }
    }
}

Write-Host 'All quality gates passed. Coverage report: coverage/index.html' -ForegroundColor Green
