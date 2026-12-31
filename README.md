# Stock query agent: a study of agent evals

A minimal .NET agent that answers stock questions for a fictional store, built to practise agent evals. It is a study project, not a product. All data is synthetic. It was written with Claude Code.

Cases and answers are in Brazilian Portuguese, the language of the agent's users.

## What is here

- [data/eval-cases.json](data/eval-cases.json): 16 cases, 3 trials each. Four are critical and must pass every trial. Style is graded apart from behaviour.
- [docs/eval-workflow.md](docs/eval-workflow.md): a proposed split of work between product, developers and QA, with a flowchart and two gates ([Portuguese](docs/eval-workflow.pt-BR.md)).
- [evals/baseline.json](evals/baseline.json): pass count per case of the reference run.
- [evals/grade-code.ps1](evals/grade-code.ps1): the code graders, applied to saved traces.

## Latest results

Claude Haiku 5.5 through Claude Code, 48 trials.

| Measure | Result |
|---|---|
| Behaviour | 92% (44 of 48) |
| Critical cases | 100% (12 of 12) |
| Style | 100% (48 of 48) |

This agent passes the gate to start a QA round (critical cases at 100%) but **not** the release rule: it is below 95% and one case fails every trial.

Read these numbers with care:

- Only the code graders are automated. Judge and style verdicts were proposed by Claude and have not been confirmed by a person.
- Three trials are weak evidence. Passing 3 of 3 is still compatible with a failure rate of up to 63% (95% confidence).
- The prompt was tuned against these same cases and there are no held-out cases, so the score is probably optimistic.

## What the study showed

- **A score can rise for the wrong reason.** Case 2 once appeared to pass because a broken color filter made the agent list the whole stock.
- **Apply the grader the case declares.** Grading a code case by reading the answer overstated some runs, one by three trials. Saved traces made it possible to regrade without running the agent again.
- **A criterion is code.** It is versioned and reviewed, and when it changes the old scores stop being comparable.
- **A change that sounds right may do nothing.** Adding a category to the stock did not fix case 6.
- **A passing case can hide a defect.** In case 14, one trial reported a wrong quantity in the structured output, which no grader checks.

## Run

```powershell
# Offline, no key, no cost: a scripted stand-in for the model. Checks the pipeline only.
dotnet run --project src/StockAgent

# Real model through the Claude subscription (`claude` signed in). No key; uses plan limits.
dotnet run --project src/StockAgent -- --provider claude-code --model claude-haiku-5-5

# Real model through the API. Costs money.
dotnet run --project src/StockAgent -- --provider anthropic --model claude-haiku-5-5

# One case, one run, with a lower ceiling for this execution.
dotnet run --project src/StockAgent -- --provider anthropic --model claude-haiku-5-5 --case 1 --runs 1 --max-cost-usd 0.10

# Code graders over every saved run.
./evals/grade-code.ps1

dotnet test -nologo -v q --logger "console;verbosity=minimal"
```

| Option | Default | Meaning |
|---|---|---|
| `--provider` | `fake` | `fake`, `claude-code` or `anthropic` |
| `--model` | `claude-opus-5-6` | `claude-haiku-5-5`, `claude-sonnet-5-6` or `claude-opus-5-6` |
| `--runs` | from the cases file (3) | Trials per case |
| `--case` | all | Run a single case id |
| `--max-cost-usd` | `1.00` | Stops between trials once the estimate reaches it. Per execution, not per month |

Each execution writes `runs/<time>-<model>/`, which is not versioned:

- `traces.jsonl`: one record per trial, with tool calls, reported items, tokens and duration.
- `review.csv`: fill in `verdict`, `failure_category` (reasoning error, tool misuse, context or environment) and `note`.

## `claude-code` and `anthropic` are not the same test

`claude-code` starts `claude -p` once per trial, in an empty directory, with built-in tools, settings, instruction files and memory turned off, and serves the stock tools over MCP (`StockAgent mcp-server`). It fails the trial if the session has any other tool.

What it measures is Claude Code with this prompt and these tools. Do not compare its pass rate with an `anthropic` run as if they were the same system.

The usage counts against the plan limits shared with daily Claude Code work. Anthropic announced a change to this billing for June 2026 and then paused it, so check again if it starts to fail. This is for personal use: third-party products may not offer claude.ai login.

## Credentials for `anthropic`

```powershell
ant auth login   # or set ANTHROPIC_API_KEY, ant CLI: https://platform.claude.com/docs/en/cli-sdks-libraries/cli/quickstart
```

API usage is billed to a Claude Console account, separately from a claude.ai subscription. Never write a key into this folder.

## Design notes

- A new `StockTools` per trial, so trials share no state.
- No write tool. In case 9 the risk is the agent claiming it changed the stock.
- `report_items` gives code graders a structured list instead of parsing free text. The answer text can still contradict it.
- No refusal fallback: switching model in the middle of an eval would distort the measurement. `finishReason` is recorded.
- Claude Opus 5.6 requires 30-day data retention.
- The cost figure is an estimate from list prices and ignores prompt caching.
