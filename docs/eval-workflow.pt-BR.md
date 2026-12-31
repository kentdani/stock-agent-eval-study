# Fluxo de evals

Quem faz o quê quando um agente é construído com evals. É uma proposta que saiu deste estudo, não um padrão de mercado.

```mermaid
flowchart TD
    DEF["Produto e QA definem o comportamento esperado<br/>e o que é crítico"] --> CASES

    subgraph DEV["Laço de desenvolvimento (dev)"]
        CASES["Escrever casos e avaliadores"] --> CHANGE["Construir ou mudar o agente<br/>uma mudança por vez"]
        CHANGE --> RUN["Rodar o conjunto<br/>várias tentativas por caso"]
        RUN --> READ["Corrigir e ler as falhas"]
    end

    READ --> GATE{{"Atingiu a regra<br/>de parada?"}}
    GATE -->|"Não: o agente está errado"| CHANGE
    GATE -->|"Não: o critério está errado"| CRIT["Mudar por pull request,<br/>aprovado por Produto e QA,<br/>e gravar nova referência"]
    CRIT --> RUN
    GATE -->|"Sim"| BASE["Gravar a referência<br/>e entregar ao QA"]

    subgraph QA["Qualidade (QA)"]
        ADD["Acrescentar casos de estresse e exceção<br/>alguns sem o dev ver"] --> RES{"Caso novo<br/>passa?"}
        RES -->|"Sim"| REG["Entra na regressão"]
        RES -->|"Não, não crítico"| WIP["Lista em evolução:<br/>fora da meta até resolver"]
    end

    BASE --> ADD
    RES -->|"Não, crítico: bloqueia a entrega"| CHANGE
    REG --> REL["Publicar"]
    WIP --> REL
    WIP -.->|"pendência"| CHANGE
    REL --> PROD["Falha em produção vira caso novo"]
    PROD --> ADD
```

## Regra de parada

| Verificação | Meta |
|---|---|
| Casos críticos | Passam em todas as tentativas |
| Total de tentativas | Pelo menos 95% |
| Cada caso | Nenhum falhando sempre, e nenhum pior que a referência |
| Caso novo do QA | Não crítico: fica "em evolução", fora da meta. Crítico: bloqueia a entrega |

Os 95% são um ponto de partida. O número certo depende do risco que o produto aceita. Com 48 tentativas, exigir 98% é o mesmo que exigir 100%.

100% é o esperado nos casos críticos e de regressão. No conjunto inteiro, quer dizer que ele parou de mostrar o que melhorar.

## Mudar a régua

- Qualquer pessoa pode acrescentar um caso.
- Mudar ou remover um resultado esperado passa por pull request aprovado por alguém que não seja quem está mudando o agente. A nota antiga deixa de ser comparável, então grave uma nova referência.
