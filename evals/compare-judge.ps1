param(
    [Parameter(Mandatory)][string]$JudgeCsv,
    [Parameter(Mandatory)][string]$HumanCsv
)

# Compare the judge with human grades. The human sheet needs case_id, trial and verdict (passou or falhou).
# Agreement alone misleads when most answers are good, so bad and good answers are counted apart.
$human = @{}
foreach ($row in Import-Csv -LiteralPath $HumanCsv -Delimiter ';' -Encoding UTF8) {
    if ($row.verdict -in 'passou', 'falhou') { $human["$($row.case_id).$($row.trial)"] = $row.verdict -eq 'passou' }
}

$bad = 0; $caught = 0; $good = 0; $approved = 0; $unstable = @(); $disagreements = @()
foreach ($group in Import-Csv -LiteralPath $JudgeCsv -Delimiter ';' -Encoding UTF8 | Group-Object case_id, trial) {
    $key = "$($group.Group[0].case_id).$($group.Group[0].trial)"
    if (-not $human.ContainsKey($key)) { continue }
    $verdicts = @($group.Group.verdict)
    if (@($verdicts | Select-Object -Unique).Count -gt 1) { $unstable += "$key [$($verdicts -join ', ')]" }

    # Passing needs a majority of passes. Unknown and error do not count as passing.
    $passes = @($verdicts | Where-Object { $_ -eq 'pass' }).Count -gt $verdicts.Count / 2
    if ($human[$key]) { $good++; if ($passes) { $approved++ } } else { $bad++; if (-not $passes) { $caught++ } }
    if ($passes -ne $human[$key]) {
        $disagreements += "$key human=$($human[$key]) judge=[$($verdicts -join ', ')] $($group.Group[0].reason)"
    }
}

"bad answers caught:    $caught of $bad"
"good answers approved: $approved of $good"
"unstable across repeats: $($unstable.Count)"
$unstable | ForEach-Object { "    $_" }
"disagreements: $($disagreements.Count)"
$disagreements | ForEach-Object { "    $_" }
