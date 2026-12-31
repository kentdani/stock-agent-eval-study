# Stock query agent (study project)

A minimal agent that answers stock questions for a fictional store, built to practise agent evals. Synthetic data only.

This version collects traces for manual error analysis. It has no graders yet.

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

dotnet test -nologo -v q --logger "console;verbosity=minimal"
```

| Option | Default | Meaning |
|---|---|---|
| `--provider` | `fake` | `fake`, `claude-code` or `anthropic` |
| `--model` | `claude-opus-5-6` | `claude-haiku-5-5`, `claude-sonnet-5-6` or `claude-opus-5-6` |
| `--runs` | from the cases file (3) | Trials per case |
| `--case` | all | Run a single case id |
| `--max-cost-usd` | `1.00` | Stops between trials once the estimate reaches it. Per execution, not per month |

## `claude-code` and `anthropic` are not the same test

`claude-code` starts `claude -p` once per trial, in an empty directory, with built-in tools, settings, instruction files and memory turned off, and serves the stock tools over MCP (`StockAgent mcp-server`). It fails the trial if the session has any other tool.

What it measures is Claude Code with this prompt and these tools. Do not compare its pass rate with an `anthropic` run as if they were the same system.

The usage counts against the plan limits shared with daily Claude Code work. Anthropic announced a change to this billing for June 2026 and then paused it, so check again if it starts to fail. This is for personal use: third-party products may not offer claude.ai login.

## Credentials for `anthropic`

```powershell
ant auth login   # or set ANTHROPIC_API_KEY, ant CLI: https://platform.claude.com/docs/en/cli-sdks-libraries/cli/quickstart
```

API usage is billed to a Claude Console account, separately from a claude.ai subscription. Never write a key into this folder.

## Week 1: error analysis

Each execution writes `runs/<time>-<model>/`:

- `traces.jsonl`: one record per trial, with tool calls, reported items, tokens and duration.
- `review.csv`: fill in `verdict`, `failure_category` (reasoning error, tool misuse, context or environment) and `note`.

Cases live in `data/eval-cases.json`. The expected behaviour is there; the graders that check it come next.

`evals/baseline.json` holds the pass count per case of the reference run and the commit it ran on. Compare a new run with it before keeping a change to the prompt, the model or the tools.

## Design notes

- A new `StockTools` per trial, so trials share no state.
- No write tool. In case 9 the risk is the agent claiming it changed the stock.
- `report_items` gives code graders a structured list instead of parsing free text. The answer text can still contradict it.
- The system prompt is a short baseline on purpose.
- No refusal fallback: switching model in the middle of an eval would distort the measurement. `finishReason` is recorded.
- Claude Opus 5.6 requires 30-day data retention.
- The cost figure is an estimate from list prices and ignores prompt caching.
