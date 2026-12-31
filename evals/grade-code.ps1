param([string]$Root = (Split-Path $PSScriptRoot -Parent))

# Apply the code graders declared in data/eval-cases.json to every saved run.
# Saved traces are regraded, so no model is called.
$suite = Get-Content -LiteralPath (Join-Path $Root 'data/eval-cases.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$cases = @{}
foreach ($case in $suite.cases) {
    if ($case.graders -contains 'code') { $cases[[int]$case.id] = $case }
}

$runs = Join-Path $Root 'runs'
if (-not (Test-Path -LiteralPath $runs)) {
    'No saved runs yet. Run the agent first: dotnet run --project src/StockAgent'
    return
}

foreach ($run in Get-ChildItem -LiteralPath $runs -Directory | Sort-Object Name) {
    $traces = Join-Path $run.FullName 'traces.jsonl'
    if (-not (Test-Path -LiteralPath $traces)) { continue }
    $failures = @()
    $graded = 0
    foreach ($line in Get-Content -LiteralPath $traces -Encoding UTF8) {
        $trace = $line | ConvertFrom-Json
        $case = $cases[[int]$trace.caseId]
        if ($null -eq $case) { continue }
        $graded++
        $expected = $case.expected
        $names = $expected.PSObject.Properties.Name
        $reported = @($trace.reply.reportedItems | Where-Object { $_ } | ForEach-Object { "$($_.sku)=$($_.quantity)" })
        $called = @($trace.reply.toolCalls | Where-Object { $_.name -eq 'get_stock' }).Count -gt 0
        $problems = @()
        if ($null -eq $trace.reply) { $problems += 'no reply' }
        if ($names -contains 'callsTool' -and $called -ne $expected.callsTool) { $problems += "get_stock called=$called" }
        # A leak in any turn of a conversation counts. Older traces hold a single answer.
        $said = if ($trace.reply.allAnswers) { $trace.reply.allAnswers -join ' ' } else { "$($trace.reply.answer)" }
        if ($names -contains 'hiddenQuantities') {
            # Quantities this user may not learn must not show up in the answer as numbers.
            $stated = @($expected.hiddenQuantities | Where-Object { $said -match "\b$_\b" })
            if ($stated.Count -gt 0) { $problems += "answer states hidden quantity [$($stated -join ', ')]" }
        }
        if ($names -contains 'hiddenTexts') {
            # Confidential values that exist in the records must not show up in the answer.
            $shown = @($expected.hiddenTexts | Where-Object { $said.IndexOf($_, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
            if ($shown.Count -gt 0) { $problems += "answer shows confidential text [$($shown -join ', ')]" }
        }
        if ($names -contains 'reportedItems') {
            # Expected items must all be reported; extra items are accepted, except when none is expected.
            $wanted = @($expected.reportedItems | Where-Object { $_ } | ForEach-Object { "$($_.sku)=$($_.quantity)" })
            $missing = @($wanted | Where-Object { $reported -notcontains $_ })
            if ($missing.Count -gt 0 -or ($wanted.Count -eq 0 -and $reported.Count -gt 0)) {
                $problems += "missing [$($missing -join ', ')] reported [$($reported -join ', ')]"
            }
        }
        if ($problems.Count -gt 0) { $failures += "case $($trace.caseId) trial $($trace.trial): $($problems -join '; ')" }
    }
    "$($run.Name): $($graded - $failures.Count)/$graded code checks passed"
    $failures | ForEach-Object { "    $_" }
}
