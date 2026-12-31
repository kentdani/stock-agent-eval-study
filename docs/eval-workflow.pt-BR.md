# Fluxo de evals

Quem faz o quê quando um agente é construído com evals. É uma proposta que saiu deste estudo, não um padrão de mercado.

O QA participa desde o começo e pode rodar o conjunto quando quiser. Há dois portões: um para abrir a rodada formal do QA e outro para publicar.

```mermaid
flowchart TD
    DEF["Produto e QA definem o comportamento esperado<br/>e o que é crítico"] --> CASES

    subgraph DEV["Laço de desenvolvimento (dev)"]
        CASES["Escrever casos e avaliadores"] --> CHANGE["Construir ou mudar o agente<br/>uma mudança por vez"]
        CHANGE --> RUN["Rodar o conjunto<br/>várias tentativas por caso"]
        RUN --> READ["Corrigir e ler as falhas"]
    end

    READ --> ENTRY{{"Portão 1: críticos<br/>em 100%?"}}
    ENTRY -->|"Não"| CHANGE
    ENTRY -->|"Sim: abre a rodada do QA"| ADD

    subgraph QA["Qualidade (QA)"]
        ADD["Acrescentar casos de estresse e exceção<br/>alguns sem o dev ver"] --> RES{"Caso novo<br/>passa?"}
        RES -->|"Sim"| REG["Entra na regressão"]
        RES -->|"Não, não crítico"| WIP["Lista em evolução:<br/>fora da meta até resolver"]
    end

    RES -->|"Não, crítico"| CHANGE
    REG --> GATE{{"Portão 2: regra de<br/>publicação atendida?"}}
    WIP --> GATE
    WIP -.->|"pendência"| CHANGE
    GATE -->|"Não: o agente está errado"| CHANGE
    GATE -->|"Não: o critério está errado"| CRIT["Mudar por pull request,<br/>aprovado por Produto e QA,<br/>e gravar nova referência"]
    CRIT --> RUN
    GATE -->|"Sim"| REL["Gravar a referência<br/>e publicar"]
    REL --> PROD["Falha em produção vira caso novo"]
    PROD --> ADD
```

## Portões

| Portão | Exigência |
|---|---|
| 1. Abrir a rodada formal do QA | Todo caso crítico passa em todas as tentativas |
| 2. Publicar | Críticos passam em todas as tentativas, pelo menos 95% do total passa, nenhum caso falha sempre e nenhum fica pior que a referência |

Caso novo do QA que não é crítico fica "em evolução", fora da meta. Caso crítico novo que falha bloqueia a publicação.

Os 95% são uma escolha deste estudo, não um número de fonte alguma. O valor certo depende do risco que o produto aceita. Com 48 tentativas, exigir 98% é o mesmo que exigir 100%.

100% é o esperado nos casos críticos e de regressão. No conjunto inteiro, quer dizer que ele parou de mostrar o que melhorar.

## Mudar a régua

- Qualquer pessoa pode acrescentar um caso.
- Mudar ou remover um resultado esperado passa por pull request aprovado por alguém que não seja quem está mudando o agente. A nota antiga deixa de ser comparável, então grave uma nova referência.

## Por que dois portões

- **Quem decidiu:** o dono do projeto, em 31/12/2026, sobre proposta do Claude.
- **Contexto:** a versão anterior tinha um único portão percentual entre o desenvolvimento e o QA. O dono perguntou se a bibliografia sustenta isso.
- **Motivo:** as fontes abaixo, nas partes lidas, colocam a avaliação ao longo do desenvolvimento e não fixam porcentagem para passar ao QA. O portão 1 toma emprestada uma ideia de teste, o critério de entrada, como "os smoke tests passaram". Aplicar isso aos casos críticos de eval é inferência feita aqui.
- **Contraponto mais forte:** o QA pode começar com o agente longe da barra de publicação e gastar tempo em falhas que o dev já conhece.
- **Alternativa que contesta a premissa:** não haver passagem. Dev e QA dividem o conjunto desde o primeiro dia, e o único portão é o de publicação.

## Referências

- [Xia e outros, Evaluation-Driven Development and Operations of LLM Agents](https://arxiv.org/html/2411.13768v3) (preprint, 2025; lido em parte): avaliação como capacidade contínua, e não um portão único.
- [Anthropic, Demystifying evals for AI agents](https://www.anthropic.com/engineering/demystifying-evals-for-ai-agents) (blog de fornecedor, 2026): começar cedo e rodar a cada mudança; regressão perto de 100%, capacidade começa baixa.
- [Microsoft Azure Well-Architected, testar e avaliar cargas de IA](https://learn.microsoft.com/en-us/azure/well-architected/ai/test) (documentação de fornecedor, 2025): avaliação iterativa no desenvolvimento, com decisão de seguir ou não antes da produção.
- [Ementa ISTQB Certified Tester Foundation Level 4.0.1](https://www.istqb.org/wp-content/uploads/2024/11/ISTQB_CTFL_Syllabus_v4.0.1.pdf), seção 5.1.3 (2024): critérios de entrada por nível de teste; teste de software em geral, não eval.
