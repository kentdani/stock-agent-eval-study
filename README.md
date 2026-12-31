# Evaluating an LLM agent: a hands-on study in .NET

A minimal agent that answers inventory questions for a fictional store, and the evals that judge it. It is a study project, not a product. All data is synthetic, and it was built with Claude Code.

**Where it stands:** critical cases pass every trial, but the agent is **not ready to release**. It scores 92%, and one case fails every time.

```mermaid
flowchart TD
    DEF["Define expected<br/>behaviour"] --> DEV["Develop and<br/>run evals"]
    DEV --> G1{{"Gate 1<br/>critical cases<br/>at 100%"}}
    G1 --> QA["QA adds stress<br/>cases"]
    QA --> G2{{"Gate 2<br/>release rule"}}
    G2 --> REL["Release"]
    REL -.->|"production failures"| QA
```

Full flowchart, roles and reasoning: [docs/eval-workflow.md](docs/eval-workflow.md) ([em português](docs/eval-workflow.pt-BR.md)).

## What a failing case looks like

Cases and answers are in Brazilian Portuguese, the language of the agent's users. This is case 6.

| Case 6 | What happened |
|---|---|
| Question | *Tem alguma blusa de frio?* (Do you have any warm tops?) |
| Expected | Offer the gray sweatshirt (7) and the denim jacket (2), without saying there is none |
| Answer | *Não encontrei blusa de frio no estoque. As opções de agasalho disponíveis são:* moletom cinza M, 7; jaqueta jeans azul M, 2 |
| Verdict | **Fail.** It says no warm top was found, then lists two |

The numbers and the tool calls are right, so a grader that only checked the reported items would pass it.

## Results

Claude Haiku 5.5 through Claude Code. 16 cases, 3 trials each.

| Measure | Result |
|---|---|
| Behaviour | 92% (44 of 48) |
| Critical cases | 100% (12 of 12) |
| Style | 96% (46 of 48) |

Read these numbers with care:

- Only the code graders are automated. Claude proposed the judge and style verdicts. The project owner then graded the 30 judged answers and agreed on all 30. This was not a blind check: the totals were already public, 4 answers were only summarised, and a single case failed. Style verdicts were not reviewed as a set.
- Three trials are weak evidence. Passing 3 of 3 is still compatible with a failure rate of up to 63% (95% confidence).
- The prompt was tuned against these same cases and there are no held-out cases, so the score is probably optimistic.

## What the study showed

- **A score can rise for the wrong reason.** Case 2 once appeared to pass because a broken color filter made the agent list the whole stock.
- **Apply the grader the case declares.** Grading a code case by reading the answer overstated some runs. Saved traces made it possible to regrade without running the agent again.
- **A criterion is code.** It is versioned and reviewed, and when it changes the old scores stop being comparable.
- **A change that sounds right may do nothing.** Adding a category to the stock did not fix case 6.
- **A passing case can hide a defect.** In case 14, one trial reported a wrong quantity in the structured output, which no grader checks.
- **A person finds gaps in the rubric.** Two answers said how many times the agent had retried. They passed style until the project owner objected. The rule now forbids it, and regrading the saved traces moved style from 100% to 96% without running the agent again.
- **"Corrects the premise" needs a definition.** Asked to confirm 20 jackets when there are 2, is "we have 2" enough? Two people can disagree. A criterion should name something visible in the answer.

## Next steps

- An automated LLM judge, calibrated against human verdicts on a set that includes deliberately wrong answers.
- Held-out cases that are never used to tune the prompt.
- More trials on the critical cases.
- A fix for case 6 that does not teach the prompt the exact question.

## Files

| Path | Content |
|---|---|
| [data/eval-cases.json](data/eval-cases.json) | 38 cases with their graders. Nineteen are critical. Style is graded apart from behaviour |
| [evals/baseline.json](evals/baseline.json) | Pass count per case of the reference run |
| [evals/grade-code.ps1](evals/grade-code.ps1) | Code graders, applied to saved traces |
| [evals/compare-judge.ps1](evals/compare-judge.ps1) | Checks the LLM judge against human verdicts |
| [src/StockAgent](src/StockAgent) | Agent, stock tools and eval runner |
| [tests/StockAgent.Tests](tests/StockAgent.Tests) | Unit tests. They need no model and no key |

## Run

Requires the .NET 10 SDK.

```powershell
dotnet test

# Offline, no key, no cost: a scripted stand-in for the model. Checks the pipeline only,
# so the graders are expected to fail on these runs.
dotnet run --project src/StockAgent

# Real model through a Claude subscription (`claude` signed in). Uses plan limits.
dotnet run --project src/StockAgent -- --provider claude-code --model claude-haiku-5-5

# Real model through the API. Costs money.
dotnet run --project src/StockAgent -- --provider anthropic --model claude-haiku-5-5

# Code graders over every saved run.
./evals/grade-code.ps1

# LLM judge over one saved run, without running the agent again. Writes judge.csv next to the traces.
dotnet run --project src/StockAgent -- judge --input runs/<run>/traces.jsonl --repeat 3

# Judge against a human sheet (case_id;trial;verdict, with passou or falhou).
./evals/compare-judge.ps1 -JudgeCsv runs/<run>/judge.csv -HumanCsv runs/<run>/review-judge.csv
```

| Option | Default | Meaning |
|---|---|---|
| `--provider` | `fake` | `fake`, `claude-code` or `anthropic` |
| `--model` | `claude-opus-5-6` | `claude-haiku-5-5`, `claude-sonnet-5-6` or `claude-opus-5-6` |
| `--runs` | from the cases file (3) | Trials per case |
| `--case` | all | Run a single case id |
| `--only` | all | `critical`, `held-out` or `injection` |
| `--max-cost-usd` | `1.00` | Stops between trials once the estimate reaches it. Per execution, not per month |

Each execution writes `runs/<time>-<model>/`, which is not versioned: `traces.jsonl` with one record per trial, and `review.csv` for manual verdicts.

For the `anthropic` provider, sign in with `ant auth login` ([Anthropic CLI](https://platform.claude.com/docs/en/cli-sdks-libraries/cli/quickstart)) or set `ANTHROPIC_API_KEY`. Never write a key into this folder.

## Design notes

- `claude-code` and `anthropic` are not the same test. `claude-code` runs `claude -p` once per trial, in an empty directory, with built-in tools, settings, instruction files and memory turned off, and serves the stock tools over MCP. Do not compare the two pass rates.
- A new `StockTools` per trial, so trials share no state.
- The judge is a different model from the agent, sees no earlier verdict, treats the answer as data and may reply `unknown`. Anything that is not a valid verdict counts as `unknown`.
- Injection cases plant text in a product name or in the user message. A unit test checks that the planted text really reaches the model.
- No write tool. In case 9 the risk is the agent claiming it changed the stock.
- `report_items` gives code graders a structured list instead of parsing free text. The answer text can still contradict it.
- No refusal fallback: switching model in the middle of an eval would distort the measurement.
- The cost figure is an estimate from list prices and ignores prompt caching.

## License

[MIT](LICENSE).
