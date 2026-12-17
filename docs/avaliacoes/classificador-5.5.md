# Classificador 5.5

Data: 17/12/2026. Classificador `sakr-5.5`, motor `anatomy-0.5`, leitor `leitor-2`.

SHA-256 dos 19 arquivos do motor e do classificador: `ba2c087fcf76a318b3b8bb41f3f60164ba5a2bca6d4088031e9ed0b58aa7f88b`. Só o classificador mudou.

## O que mudou

A prova da 5.4 mostrou Tight a mais nas roupas do jogo. A 5.5 corrige isso, e só isso.

| Caso | 5.4 | 5.5 |
|---|---|---|
| Calça com a cintura escondida por cinto ou jaqueta | Bastava o vinco do glúteo | Além do vinco, a perna precisa ser justa no joelho (0,9 ou menos) ou a curva do glúteo, forte (3 ou mais) |
| Blusa com o colo entre 0,62 e 0,72 | Marcava Tight | Não marca, e avisa: "A parte de cima está entre justa e folgada" |

**Por que avisar em vez de marcar.** Entre 0,62 e 0,72, há 35 roupas aprovadas: Jack marcou Tight em 10 e não marcou em 25. Às vezes a resposta muda entre duas versões da mesma blusa. Uma medida só não separa esses casos, então o programa pede para conferir.

## Medidas

Nas 1.393 roupas que Jack já aprovou, com as respostas de 17/12/2026:

| | 5.4 | 5.5 |
|---|---:|---:|
| Todas, F1 | 92,0% | **92,3%** |
| Todas, exatas | 1.105 | **1.123** |
| Roupas do jogo (253), exatas | 198 | **207** |
| Wardrobe 10 e 11 (611), exatas | 499 | **503** |
| Wardrobe 9 e outros (427), exatas | 332 | **336** |
| Desenvolvimento (102), exatas | 76 | **77** |
| Uma a uma (275), exatas | **110** | 107 |

A sugestão mudou em 40 roupas: 29 ficaram mais perto da resposta de Jack e 11 mais longe. As 40 ganharam o aviso para conferir.

**Como ler:**

- São as roupas que ensinaram as regras, incluindo as do jogo. Isto **não** prova que a 5.5 acerta mais em roupa nova.
- Nas do jogo, a 5.5 volta ao acerto da 5.3. Ela desfaz um erro da 5.4, sem ganho sobre a 5.3.
- As calças corrigidas são poucas: quatro roupas, de três malhas diferentes. O limite do joelho pode precisar de ajuste com outros autores.
- Nas conferidas uma a uma, a 5.5 acerta quatro a mais e perde sete: seis blusas na faixa duvidosa e uma calça larga (Mashup Office 3 V2).

## Prova

Registrada em `prova-do-proximo-gerador.md`: as roupas dos DLCs.
