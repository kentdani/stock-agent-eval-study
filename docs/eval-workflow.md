# Eval workflow

Who does what when an agent is built with evals. This is a proposal that came out of this study, not an industry standard.

```mermaid
flowchart TD
    DEF["Product and QA define the expected behaviour<br/>and what is critical"] --> CASES

    subgraph DEV["Development loop (developer)"]
        CASES["Write cases and graders"] --> CHANGE["Build or change the agent<br/>one change at a time"]
        CHANGE --> RUN["Run the suite<br/>several trials per case"]
        RUN --> READ["Grade and read the failures"]
    end

    READ --> GATE{{"Stop rule met?"}}
    GATE -->|"No: the agent is wrong"| CHANGE
    GATE -->|"No: the criterion is wrong"| CRIT["Change it by pull request,<br/>approved by Product and QA,<br/>then record a new baseline"]
    CRIT --> RUN
    GATE -->|"Yes"| BASE["Record the baseline<br/>and hand over to QA"]

    subgraph QA["Quality (QA)"]
        ADD["Add stress and exception cases<br/>keep some hidden from the developer"] --> RES{"New case<br/>passes?"}
        RES -->|"Yes"| REG["Joins the regression set"]
        RES -->|"No, not critical"| WIP["In-progress list:<br/>outside the target until fixed"]
    end

    BASE --> ADD
    RES -->|"No, critical: blocks the release"| CHANGE
    REG --> REL["Release"]
    WIP --> REL
    WIP -.->|"backlog"| CHANGE
    REL --> PROD["Production failures become new cases"]
    PROD --> ADD
```

## Stop rule

| Check | Target |
|---|---|
| Critical cases | Pass every trial |
| All trials | At least 95% |
| Each case | None failing every trial, and none below the baseline |
| New QA case | Not critical: listed as in progress, outside the target. Critical: blocks the release |

The 95% is a starting point. The right number depends on the risk the product accepts. With 48 trials, asking for 98% is the same as asking for 100%.

A 100% score is expected for critical and regression cases. On the whole suite it means the suite has stopped showing what to improve.

## Changing the rules

- Anyone can add a case.
- Changing or removing an expected result goes through a pull request approved by someone other than whoever is changing the agent. Old scores stop being comparable, so record a new baseline.
