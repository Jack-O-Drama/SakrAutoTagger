# Classificador 4.0 · avaliação

Data: 15/12/2026. Código congelado antes da regressão, SHA-256 `9d1d31a3f1f01fd9769b6b12e3aab0e7c70f7d2c80a136c812d49298f8b3c72a` (`GarmentClassifier.cs` e `Anatomy.Engine/*.cs`, nessa ordem, com finais de linha LF).

## Resultado

| Conjunto | Versão | Precisão | Recall | F1 | Bases certas | Exatos | Erro médio de nota |
|---|---|---:|---:|---:|---:|---:|---:|
| Desenvolvimento, 46 peças | 3.1 | 90,0% | 75,7% | 82,2% | 41 | 31 | 4,4 |
| | 4.0 | 86,6% | 96,3% | 91,2% | 43 | 32 | 3,1 |
| | 4.0 sem nomes | 86,6% | 96,3% | 91,2% | 43 | 32 | 3,1 |
| **Teste antigo, 23 peças** | 3.1 | 87,5% | 59,6% | **70,9%** | 20 | 12 | 5,5 |
| | 4.0 | 63,8% | 63,8% | **63,8%** | 12 | 8 | 5,5 |
| | 4.0 sem nomes | 57,1% | 59,6% | 58,3% | 10 | 6 | 7,2 |

A 3.1 sem nomes tem recall de 0% nos dois conjuntos.

## Leitura

- **O 4.0 não substitui a 3.1.** O ganho no desenvolvimento não se repetiu. Os limites foram escolhidos olhando aquelas 46 peças, de um só autor, e parte deles não generaliza.
- O 4.0 funciona sem nomes, o que a 3.1 não faz. Perde quando o nome ajuda.
- O 4.0 tem mais falsos positivos, e bases erradas pesam mais no jogo.
- São só 8 famílias. Investigar peça a peça transformaria o teste em ajuste.

## Regras que continuam valendo

1. O teste antigo já tinha sido consumido pela 3.1. Esta foi uma rodada única do 4.0, como regressão.
2. **Nenhuma regra será alterada por causa destes 23 resultados.** A próxima versão precisa de peças de outros autores.
3. Nenhum nível "forte" é emitido.

## Divergências conhecidas com os rótulos

Os cinco `topTagTankTop` contados como erro no desenvolvimento (Nina, Nami e Hailey Leotard) seguem a definição oficial do SAKR: sem manga, com ombro e axila à mostra. Os rótulos não foram alterados.

## Próximo passo

Conjunto novo com outros autores, dividido por família entre desenvolvimento e reserva **antes** de qualquer medida. Enquanto isso, a aplicação deve mostrar as sugestões como não confiáveis, com a evidência ao lado.

## Reprodução

```powershell
dotnet run -c Release --project tests/Sakr.Evaluation -- <pacote da T3>\geometria <pasta da Phase3> --detalhe
```
