# Classificador 5.2

Data: 16/12/2026. Classificador `sakr-5.2`, motor `anatomy-0.4`, leitor `leitor-2`.

SHA-256 dos 19 arquivos do motor e do classificador: `ba1b04458d4b082cd99b7daa674c3b49fb8977327d162d4ac8790ef3e995afa1`. O leitor fica fora dessa conta: `NifReader.cs` tem `bc06800d8808317f44b0883d7692e938ea849698cc92ddb64c5051b40f153915`.

**Ainda não tem prova.** As roupas da prova da 5.1 foram usadas para escrever estas regras.

## Leitor: roupas de outros autores abriam desmontadas

O BodySlide grava os ossos soltos, já no espaço do corpo. Triggermen e Minutemen Operator gravam a cadeia do esqueleto, com cada osso medido a partir do anterior. O leitor ignorava a cadeia, e cada parte da roupa ia para um lugar: colete ao lado do corpo, sapato acima da cabeça. As 21 peças desses mods foram medidas e mostradas assim até a 5.1, e a resposta "nada" dada a elas não vale.

Agora o leitor sobe a cadeia quando a leitura direta não fecha. Nos 8 arquivos examinados, todos os ossos concordam, com desvio zero. As roupas que já abriam certo mantêm a mesma impressão digital.

## Regras

| Erro da 5.1 | Agora |
|---|---|
| Peça com o mamilo de fora ganhava top ou sutiã | O motor acha a ponta de cada seio pela malha do corpo e vê se há tecido na frente (`BustPeak`). Sem tecido, mesmo de um lado só, nada em cima |
| Decote até a cintura com o mamilo coberto ficava sem top | Low cut |
| Minissaia com meia opaca inteira virava calça comprida | Saia e meia, quando a barra é de mini, há vão por baixo e as pernas são coladas |
| Calcinha com liga ou placas virava hot pants | `CheekCover`: por trás, se o meio das nádegas está de fora, é calcinha. Regra confirmada por Jack |
| Meia de furinhos sumia | Pouco fio, transparente e sem falha da canela à coxa é meia |

## Medidas

| Conjunto | 5.1 | 5.2 |
|---|---:|---:|
| 102 de desenvolvimento, F1 | 91,0% | 91,0% |
| Exatas | 79 | 79 |
| 427 da prova da 5.1, F1 | 91,6% | 93,5% |
| Exatas | 367 | 379 |

Os números das 427 incluem as 21 respostas dadas a roupas desmontadas, e mostram só que as regras aprenderam o que foi corrigido.

Parte das diferenças que restam é resposta a rever, e não erro: peças em que a 5.1 não sugeriu nada e o vazio foi aprovado, como a Bodysuit V2, igual à Bodysuit V2 With Boots, que Jack corrigiu.

## O que ainda erra

- Hot pants ou calcinha por cima de meia-calça ficam sem marcar.
- Jaqueta aberta sobre biquíni ganha Low cut no lugar do sutiã.
- Thong e G-string são separadas só por trás.
- Armadura que cobre o busto sai como top comum.
