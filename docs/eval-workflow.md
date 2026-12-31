# Eval workflow

Who does what when an agent is built with evals. This is a proposal that came out of this study, not an industry standard.

QA takes part from the start and can run the suite at any time. There are two gates: one to start the formal QA round and one to release.

```mermaid
flowchart TD
    DEF["Product and QA define the expected behaviour<br/>and what is critical"] --> CASES

    subgraph DEV["Development loop (developer)"]
        CASES["Write cases and graders"] --> CHANGE["Build or change the agent<br/>one change at a time"]
        CHANGE --> RUN["Run the suite<br/>several trials per case"]
        RUN --> READ["Grade and read the failures"]
    end

    READ --> ENTRY{{"Gate 1: critical<br/>cases at 100%?"}}
    ENTRY -->|"No"| CHANGE
    ENTRY -->|"Yes: start the QA round"| ADD

    subgraph QA["Quality (QA)"]
        ADD["Add stress and exception cases<br/>keep some hidden from the developer"] --> RES{"New case<br/>passes?"}
        RES -->|"Yes"| REG["Joins the regression set"]
        RES -->|"No, not critical"| WIP["In-progress list:<br/>outside the target until fixed"]
    end

    RES -->|"No, critical"| CHANGE
    REG --> GATE{{"Gate 2: release<br/>rule met?"}}
    WIP --> GATE
    WIP -.->|"backlog"| CHANGE
    GATE -->|"No: the agent is wrong"| CHANGE
    GATE -->|"No: the criterion is wrong"| CRIT["Change it by pull request,<br/>approved by Product and QA,<br/>then record a new baseline"]
    CRIT --> RUN
    GATE -->|"Yes"| REL["Record the baseline<br/>and release"]
    REL --> PROD["Production failures become new cases"]
    PROD --> ADD
```

## Gates

| Gate | Requirement |
|---|---|
| 1. Start the formal QA round | Every critical case passes every trial |
| 2. Release | Critical cases pass every trial, at least 95% of all trials pass, no case fails every trial and none is below the baseline |

A new QA case that is not critical is listed as in progress, outside the target. A new critical case that fails blocks the release.

The 95% is a choice made in this study, not a figure from any source. The right number depends on the risk the product accepts. With 48 trials, asking for 98% is the same as asking for 100%.

A 100% score is expected for critical and regression cases. On the whole suite it means the suite has stopped showing what to improve.

## Changing the rules

- Anyone can add a case.
- Changing or removing an expected result goes through a pull request approved by someone other than whoever is changing the agent. Old scores stop being comparable, so record a new baseline.

## Why two gates

- **Decided by** the project owner on 2026-12-31, on a proposal by Claude.
- **Context:** an earlier version had a single percentage gate between development and QA. The owner asked whether the literature supports that.
- **Reason:** the sources below, in the parts read, place evaluation throughout development and set no pass rate for handing over to QA. Gate 1 borrows a testing idea, an entry criterion such as passing smoke tests. Applying it to critical eval cases is an inference made here.
- **Strongest counterargument:** QA may start while the agent is far below the release bar and spend time on failures the developer already knows.
- **Alternative that drops the premise:** no handover at all. Developer and QA share the suite from the first day, and release is the only gate.

## Background

- [Xia et al., Evaluation-Driven Development and Operations of LLM Agents](https://arxiv.org/html/2411.13768v3) (preprint, 2025; read in part): evaluation as an ongoing capability rather than a one-time gate.
- [Anthropic, Demystifying evals for AI agents](https://www.anthropic.com/engineering/demystifying-evals-for-ai-agents) (vendor blog, 2026): start early and run on each agent change; regression evals near 100%, capability evals start low.
- [Microsoft Azure Well-Architected, test and evaluate AI workloads](https://learn.microsoft.com/en-us/azure/well-architected/ai/test) (vendor documentation, 2025): evaluation is iterative during development, with a go or no-go decision before production.
- [ISTQB Certified Tester Foundation Level syllabus 4.0.1](https://www.istqb.org/wp-content/uploads/2024/11/ISTQB_CTFL_Syllabus_v4.0.1.pdf), section 5.1.3 (2024): entry criteria per test level; software testing in general, not evals.
