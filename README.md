# toolbox-dotnet

Caixa de ferramentas em .NET: exemplos pequenos e executáveis, cada um resolvendo um problema específico.

## Ferramentas por finalidade

```mermaid
pie showData
    title Ferramentas por finalidade (total: 1)
    "Resiliência" : 1
```

| Ferramenta | Finalidade | Para que serve | Stack |
|---|---|---|---|
| [slow-http-dependency](resilience/slow-http-dependency/README.md) | Resiliência | Proteger a API de uma dependência HTTP lenta ou instável, com timeout, retry e circuit breaker | .NET 10, Polly |

## Mapa do repositório

```mermaid
flowchart LR
    raiz[toolbox-dotnet] --> res[resilience]
    res --> slow[slow-http-dependency]
    slow --> t[Timeout]
    slow --> r[Retry]
    slow --> cb[Circuit breaker]
```

## Como o exemplo de resiliência funciona

```mermaid
flowchart LR
    cliente([Cliente]) --> checkout["/checkout/{id}"]
    checkout --> cb{Circuito aberto?}
    cb -- sim --> indisponivel([503 imediato])
    cb -- não --> pagamento["Pagamento simulado<br/>timeout + 1 retry"]
    pagamento -- sucesso --> ok([200])
    pagamento -- não encontrado --> nf([404])
    pagamento -- falha ou demora --> indisponivel
```

## Começar

```powershell
cd resilience/slow-http-dependency
```

```powershell
dotnet watch run
```

Depois abra <http://localhost:5080/swagger>.

## Material de apoio

- [Circuit Breaker em .NET (português)](resilience/slow-http-dependency/Circuit_Breaker_em_Dotnet_PT-BR_V1.pdf)
- [Circuit Breaker in .NET (inglês)](resilience/slow-http-dependency/Circuit_Breaker_in_Dotnet_EN_V1.pdf)

## Ao adicionar uma ferramenta

1. Crie a pasta em `<finalidade>/<nome-da-ferramenta>`, com um README próprio.
2. Inclua uma linha na tabela.
3. Atualize o número no gráfico de pizza e o mapa do repositório.
