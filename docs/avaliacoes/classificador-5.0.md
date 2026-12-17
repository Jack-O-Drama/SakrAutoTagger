# Classificador 5.0 · avaliação

Data: 15/12/2026. Classificador `sakr-5.0`, motor `anatomy-0.2`.

**Congelado antes de abrir a reserva.** SHA-256 `7a807a7dde0b4222a9c8f11c13a1269ff2d56fff68ac2d4e07102b5b8dd3616d`, calculado sobre os 19 arquivos `.cs` de `src/` que fazem parte do motor e do classificador (`Anatomy.Bodies`, `Anatomy.Contracts`, `Anatomy.Engine`, `Anatomy.Geometry`, `Sakr.Classification`), em ordem de caminho: para cada um, caminho, byte zero e SHA-256 do conteúdo com finais de linha LF.

## O que mudou

Motor:

- Mede cada roupa no corpo que ela menos atravessa, em vez de usar sempre o CBBE.
- Não conta como tecido a malha recortada por transparência. Renda e tela continuam contando.
- Mede a camada que aparece, a barra de um tecido único entre as pernas, cada perna separada e o relevo do glúteo.

Classificador: regras de saia, calça, meia, sutiã, decote e tags refeitas sobre essas medidas, com as definições de `06_CONJUNTO_NOVO.md`.

## Ajuste

As regras e os limites foram escolhidos olhando estas peças. Estes números mostram que o classificador aprendeu o ajuste, **não** quanto ele acerta em roupa nova.

| Conjunto | Versão | Precisão | Recall | F1 | Bases certas | Exatas | Erro de nota |
|---|---|---:|---:|---:|---:|---:|---:|
| Desenvolvimento novo, 102 peças, rótulos revistos | 4.0 | 52,3% | 74,4% | 61,4% | 60 | - | 14,0 |
| | 5.0 | 89,4% | 93,1% | 91,2% | 91 | 79 | 2,3 |
| Desenvolvimento novo, só Jack (v1) | 5.0 | 83,9% | 89,8% | 86,7% | 82 | 69 | 4,1 |
| Desenvolvimento antigo, 46 peças | 4.0 | 86,6% | 96,3% | 91,2% | 43 | 32 | 3,1 |
| | 5.0 | 84,5% | 91,6% | 87,9% | 40 | 32 | 3,4 |

Nas 46 antigas o 5.0 perde 3,3 pontos de F1. Parte das diferenças vem das regras de rotulagem novas: costas nuas sem manga recebe Halter e Tank, e jaqueta com o busto à mostra não recebe Top. Parte é erro do 5.0, como os shorts Yukino e o decote da Rockabilly.

O teste antigo de 23 peças já foi consumido e não foi medido.

## Reserva: medição única

49 peças de 38 famílias que não foram usadas para escolher nenhuma regra. Medida uma vez, depois do congelamento. O código tinha o mesmo SHA-256 antes e depois.

| Versão | Precisão | Recall | F1 | Bases certas | Exatas | Erro de nota |
|---|---:|---:|---:|---:|---:|---:|
| Sempre `topFull` + `pantsLong` | 75,5% | 68,5% | 71,8% | - | - | - |
| 4.0 | 49,7% | 77,8% | 60,6% | 34 | 3 | 16,9 |
| **5.0** | **81,7%** | **90,7%** | **86,0%** | **43** | **29** | **4,5** |
| 5.0, rótulos só de Jack (v1) | 80,8% | 89,8% | 85,1% | 42 | 28 | 4,8 |

Para comparar: marcando 16 peças duas vezes, Jack teve F1 de 94,9% com ele mesmo.

| Recorte do 5.0 | Peças | F1 |
|---|---:|---:|
| Elianora | 31 | 91,9% |
| Outros autores | 18 | 75,0% |
| Com alguma parte idêntica a uma peça de desenvolvimento | 17 | 92,5% |
| Sem nenhuma parte idêntica | 32 | 82,4% |

## Leitura

- O ganho se repetiu fora do ajuste: de 60,6% para 86,0%. A queda em relação às 102 foi de 5,2 pontos.
- **A roupa da Elianora puxa o resultado para cima.** Nos outros autores o F1 é 75,0%, com só 18 peças. O valor é incerto, mas a diferença é grande o bastante para não prometer 86% em qualquer mod.
- **`pantsTagTight` não é confiável:** 11 das 22 sugestões erradas, e nenhuma certa. Sem essa tag, o F1 seria 90,7%. O problema já aparecia no desenvolvimento, com 7 sugestões a mais.
- Bases comuns vão bem: `pantsLong` 33 de 33, `topFull` 39 de 41. Keywords com menos de 5 exemplos não têm medida que se sustente.
- A reserva também não é cega por completo: os rótulos dela ficaram visíveis para Claude quando os arquivos foram anexados, e os autores aparecem nos dois lados. O código e as regras foram escolhidos só com as peças de desenvolvimento.

## Regras daqui em diante

1. Esta reserva está consumida. Serve de regressão, e uma versão nova precisa de roupas novas para provar ganho.
2. Nenhuma regra será alterada por causa de peças da reserva. O detalhe por peça está em `handoff/resultados/reserva-5.0.json` e não foi lido.
3. Nenhum nível "forte" é emitido. A aplicação mostra toda sugestão para revisão humana, e a de calça justa como palpite.

## Reprodução

```
dotnet run -c Release --project tests/Sakr.DevSet -- <pacote T6-R2> <rotulos-v3-desenvolvimento.json> <chaves.csv> --detalhe
dotnet run -c Release --project tests/Sakr.DevSet -- <pacote T6-R2> <rotulos-v3-reserva-LACRADA.json> <chaves.csv> --reserva <arquivo novo>
```

Resultados: `reserva-5.0.json` SHA-256 `c3ad68dc8046c3ad98d4c5d586e51e0c585188400cbc44e7b241de49d3bb9492`, `reserva-4.0.json` SHA-256 `26d95bf99e2debd49e1d13f55e7e0fea9f9314aafd270568e6f06a46b1cf1465`.

## Depois da medição: mudança de agendador

Os dois `Parallel.For` usados ao medir uma roupa (`BodyFitter.Best` e `AnatomyAnalyzer.Analyze`) passaram a usar o agendador de quem chamou, para o programa poder medir em prioridade baixa. Nenhuma conta mudou.

- Hash novo dos 19 arquivos: `be40665ef998014e69903fb5f668bba1127aca27d4b47937e2d5294b9b6409fa`.
- Desfeitas só essas duas linhas, o hash volta ao da avaliação.
- As 151 roupas do pacote dão exatamente o mesmo resultado antes e depois: corpo, sugestões, níveis, medidas e dúvidas, com resumo SHA-256 `1cc45e343ebd6e7937bb2eeefd235d76e398bb05a0c2e6ae0092b1b2fde7acc1` nos dois casos.
- Desenvolvimento: F1 91,2%, igual. A reserva não foi medida de novo.
