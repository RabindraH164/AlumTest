$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Get-InlineStep {
    param([string]$Id)

    $path = Join-Path $PSScriptRoot '..\..\.github\workflows\build.yml'
    $lines = [System.IO.File]::ReadAllLines($path)
    $index = [Array]::FindIndex($lines, [Predicate[string]]{ param($line) $line.Trim() -eq "id: $Id" })
    if ($index -lt 0) { throw "Workflow step not found: $Id" }
    while (++$index -lt $lines.Length -and $lines[$index].Trim() -ne 'run: |') {
        if ($lines[$index].StartsWith('      - name:')) { throw "Step has no inline script: $Id" }
    }
    $scriptLines = [System.Collections.Generic.List[string]]::new()
    while (++$index -lt $lines.Length -and $lines[$index].StartsWith('          ')) {
        $scriptLines.Add($lines[$index].Substring(10))
    }
    if ($scriptLines.Count -eq 0) { throw "Empty inline script: $Id" }
    return [ScriptBlock]::Create($scriptLines -join "`n")
}

function gh {
    param([Parameter(ValueFromRemainingArguments = $true)][string[]]$Arguments)

    $script:ApiCalls++
    $script:LastArguments = $Arguments
    $global:LASTEXITCODE = $script:MockExitCode
    return $script:MockResponse
}

function Assert-Contains {
    param([string]$Path, [string]$Expected)

    if (-not [System.IO.File]::ReadAllText($Path).Contains($Expected)) {
        throw "Expected output was not recorded: $Expected"
    }
}

function Assert-Throws {
    param([ScriptBlock]$Action, [string]$Message)

    $didThrow = $false
    try { & $Action }
    catch {
        $didThrow = $true
        if (-not $_.Exception.Message.Contains($Message)) { throw }
    }
    if (-not $didThrow) { throw 'Expected failure was not raised.' }
}

function Test-Workflow {
    param([string]$Name, [ScriptBlock]$Action)

    $script:TestCount++
    $script:ApiCalls = 0
    $script:MockExitCode = 0
    $script:MockResponse = ''
    $script:LastArguments = @()
    $env:PR_NUMBER = ''
    [System.IO.File]::WriteAllText($env:GITHUB_OUTPUT, '')
    [System.IO.File]::WriteAllText($env:GITHUB_STEP_SUMMARY, '')
    try {
        & $Action
        Write-Host "PASS: $Name"
    }
    catch {
        $script:Failures.Add("${Name}: $($_.Exception.Message)")
        Write-Host "FAIL: $Name"
    }
}

$environmentNames = @('GH_TOKEN', 'GH_REPO', 'EXPECTED_SHA', 'PR_NUMBER', 'GITHUB_OUTPUT', 'GITHUB_STEP_SUMMARY')
$originalEnvironment = @{}
foreach ($name in $environmentNames) {
    $originalEnvironment[$name] = [Environment]::GetEnvironmentVariable($name)
}
$outputFile = [System.IO.Path]::GetTempFileName()
$summaryFile = [System.IO.Path]::GetTempFileName()
$script:Failures = [System.Collections.Generic.List[string]]::new()
$script:TestCount = 0

try {
    $env:GH_REPO = 'RabindraH164/AlumTest'
    $env:EXPECTED_SHA = 'a' * 40
    $env:GITHUB_OUTPUT = $outputFile
    $env:GITHUB_STEP_SUMMARY = $summaryFile
    $resolve = Get-InlineStep 'resolve-pr'
    $request = Get-InlineStep 'request-review'

    Test-Workflow 'Build dispatch discovers its matching open PR without input' {
        $script:MockResponse = '[{"number":1,"state":"open","head":{"sha":"' + $env:EXPECTED_SHA + '"}}]'
        & $resolve
        Assert-Contains $outputFile 'number=1'
        if ($script:ApiCalls -ne 1 -or ($script:LastArguments -join ' ') -notlike '*commits/*/pulls?per_page=100*') {
            throw 'Automatic PR discovery did not use the built commit.'
        }
    }
    Test-Workflow 'No matching open PR is explicitly not applicable' {
        $script:MockResponse = '[{"number":1,"state":"closed","head":{"sha":"' + $env:EXPECTED_SHA + '"}}]'
        & $resolve
        Assert-Contains $summaryFile 'not applicable'
        Assert-Contains $outputFile 'number='
        if ([System.IO.File]::ReadAllText($outputFile).Trim() -ne 'number=') {
            throw 'An inapplicable PR was selected.'
        }
    }
    Test-Workflow 'Explicit stale PR is rejected' {
        $env:PR_NUMBER = '1'
        $script:MockResponse = '{"number":1,"state":"open","head":{"sha":"' + ('b' * 40) + '"}}'
        Assert-Throws { & $resolve } 'head SHA does not match'
    }
    Test-Workflow 'Ambiguous open PRs are rejected' {
        $script:MockResponse = '[{"number":1,"state":"open","head":{"sha":"' + $env:EXPECTED_SHA +
            '"}},{"number":2,"state":"open","head":{"sha":"' + $env:EXPECTED_SHA + '"}}]'
        Assert-Throws { & $resolve } 'Multiple open PRs'
    }
    Test-Workflow 'Invalid explicit PR is rejected before API access' {
        $env:PR_NUMBER = '../1'
        Assert-Throws { & $resolve } 'positive integer'
        if ($script:ApiCalls -ne 0) { throw 'Invalid PR input reached the API.' }
    }
    Test-Workflow 'Missing review credential cannot appear successful' {
        $env:GH_TOKEN = ''
        $env:PR_NUMBER = '1'
        Assert-Throws { & $request } 'Configure COPILOT_REVIEW_TOKEN'
        if ($script:ApiCalls -ne 0) { throw 'Missing credential reached the API.' }
    }
    Test-Workflow 'Accepted review is reported as a request, not completion' {
        $env:GH_TOKEN = [Guid]::NewGuid().ToString()
        $env:PR_NUMBER = '1'
        $script:MockResponse = @('HTTP/2.0 201 Created', '', '{"state":"PENDING"}')
        & $request
        Assert-Contains $summaryFile 'not completed review evidence'
        if ($script:ApiCalls -ne 1) { throw 'Review was not requested exactly once.' }
    }
    Test-Workflow 'Already pending review does not trigger a duplicate or failure' {
        $env:PR_NUMBER = '1'
        $script:MockExitCode = 1
        $script:MockResponse = @('HTTP/2.0 409 Conflict', '', '{"message":"Review already pending"}')
        & $request
        Assert-Contains $summaryFile 'already pending'
        if ($script:ApiCalls -ne 1) { throw 'Pending review was retried.' }
    }
    Test-Workflow 'Ineligible account remains an explicit failure' {
        $env:PR_NUMBER = '1'
        $script:MockExitCode = 1
        $script:MockResponse = @('HTTP/2.0 422 Unprocessable Entity', '', '{"failure_reason":"ACTOR_INELIGIBLE"}')
        Assert-Throws { & $request } 'ACTOR_INELIGIBLE'
        if ([System.IO.File]::ReadAllText($summaryFile).Contains('requested')) {
            throw 'Rejected review was reported as requested.'
        }
    }
}
finally {
    foreach ($name in $environmentNames) {
        [Environment]::SetEnvironmentVariable($name, $originalEnvironment[$name])
    }
    Remove-Item -LiteralPath $outputFile, $summaryFile
}

Write-Host "$($script:TestCount - $script:Failures.Count)/$script:TestCount workflow checks passed."
foreach ($failure in $script:Failures) { [Console]::Error.WriteLine($failure) }
if ($script:Failures.Count -gt 0) { exit 1 }
