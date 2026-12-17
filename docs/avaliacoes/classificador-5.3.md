# Classificador 5.3

Data: 16/12/2026. Classificador `sakr-5.3`, motor `anatomy-0.5`, leitor `leitor-2`.

SHA-256 dos 19 arquivos do motor e do classificador: `7009fdcc4d4b6f65e14dae5c3191c18115120eaaf1aedafbf82febb61e0dbc98`. **Ainda não tem prova.**

## O que mudou

Jack perguntou como o programa acha o mamilo em roupa que não segue a forma do corpo de referência. Não achava bem. Das 305 peças com tecido no busto e corpo próprio com a ponta presente, só 66 tinham a ponta a até 1 unidade da de referência, que é o raio examinado. Em 205 ela estava a até 2, e em 304, a até 3.

- **A roupa traz o próprio corpo:** vale a ponta dele, achada pela posição na textura da pele, que é a mesma em qualquer forma da mesma família de corpo.
- **A ponta foi recortada desse corpo, com pele em volta:** conta como coberta. Só se recorta a pele que a roupa esconde.
- **Sem corpo próprio:** a peça aparece no jogo sobre o corpo dos mods, que está entre os de referência.
- **No limite, entre 35% e 80% da ponta coberta:** a sugestão continua, com um aviso para conferir. Abaixo de 35%, nada em cima.

Entre as peças com resposta de Jack, todas as que ficaram abaixo de 35% sem o resto do busto coberto tinham "nada" em cima.

## Medidas

| | 5.2 | 5.3 |
|---|---:|---:|
| 102 de desenvolvimento, F1 | 91,0% | 91,0% |
| 427 da prova da 5.1, exatas | 379 | 379 |
| Peças entre 20% e 80% da ponta, nas 1.159 | 54 | 29 |

As respostas mudam em 4 peças. O ganho é de segurança em decote e biquíni no limite, e não de acerto nestes conjuntos.

Uma delas é defeito do mod, e não do gerador: na WD11 Bikini Mandy Outfit SB, o busto do corpo gerado é maior que o biquíni e o engole.

## Depois: corpo da tela separado do corpo das medidas

Jack viu o conjunto WD10 2B Ceremonial Attire solto no corpo. `BodyFitter.Best` escolhe o corpo que a roupa menos atravessa, e por isso tende ao mais magro. Nas 478 roupas que trazem corpo próprio, ele coincidia com o mais parecido em 84.

`BodyFitter.Closest` conta também a folga e, quando a roupa traz corpo próprio, escolhe pelo mais parecido com ele. Sem olhar o corpo próprio, o critério de folga acerta 388 das 478. Ele vale só para a tela e para as fotos.

As medidas ficam em `Best`. Com o corpo novo também nelas, as exatas nas 427 cairiam de 379 para 346 e nas 102, de 79 para 74, porque os limites foram ajustados com a escolha antiga. Trocar exige recalibrar, e fica para uma versão futura.

As sugestões das 1.159 roupas de estudo são idênticas. Hash novo dos 19 arquivos, só por causa do método acrescentado: `43e77a9f00c1994abe8f2c960bec60875ae3e5dd16dbae9ed92737723e1f9d43`.
