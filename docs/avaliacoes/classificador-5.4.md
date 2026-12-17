# Classificador 5.4

Data: 17/12/2026. Classificador `sakr-5.4`, motor `anatomy-0.5`, leitor `leitor-2`.

SHA-256 dos 19 arquivos do motor e do classificador: `915db2afa18901f5a70fad92131366dbaf6d721f6d4c219b8577c5fe7f6f495d`. Só o classificador mudou.

## O que mudou

Jack conferiu o Wardrobe 10 e o 11, 607 das roupas de estudo, e os erros se repetiam em bloco.

| Erro que ele apontou | Regra nova |
|---|---|
| Short que cobre a coxa nunca era Tight | Vale se o tecido desenha a curva e o vinco do glúteo |
| Cinto ou jaqueta por cima tirava o Tight da calça | O vinco (0,85 ou mais) dispensa a medida da cintura |
| Vestido aberto dos dois lados era Long | Com o quadril à mostra, a saia é Mini, ou Micro se a dobra do glúteo aparece |
| Maiô de frente larga e fio atrás era G-string | Desempata a frente: com 35% da pelve coberta, é Thong. Entre 22% e 45%, avisa |
| Blusa de rede ficava vazia | Pouco tecido, mas o mesmo tanto em todo o busto: os furos são descontados |
| Blusa justa sem Tight | Limites um pouco mais largos na barriga e no colo |

O quadril separa bem as saias: as 17 abertas dos dois lados têm até 44% dele coberto, e as inteiras, 71% ou mais. A regra da rede nasceu de uma peça só.

**Não resolvido:** jaleco com saia e meia que vira calça, nas roupas do jogo. Essas malhas ainda não foram estudadas.

## Medidas

Nas 1.133 roupas de estudo que Jack já aprovou. Separei as que ele decidiu uma a uma das aprovadas em página, em que é fácil deixar passar.

| | 5.3 | 5.4 |
|---|---:|---:|
| Uma a uma (225), F1 | 72,6% | **81,5%** |
| Uma a uma, exatas | 59 | **107** |
| Em página (908), F1 | 97,4% | 96,2% |
| Wardrobe 10 e 11 (607), exatas | 461 | **495** |
| Desenvolvimento (102), F1 | 91,0% | 90,2% |
| Desenvolvimento, exatas | 79 | 76 |

**Como ler:**

- São as roupas que ensinaram as regras. Isto mostra que os erros apontados foram corrigidos, e não quanto a versão acerta em roupa nova.
- As uma a uma são, em boa parte, as que estavam erradas. Por isso partem de um número baixo.
- A queda nas outras vem quase toda de Tight a mais. Uma parte é esquecimento: das 51 blusas em que a 5.4 diz Tight e Jack não marcou, 18 têm a mesma peça marcada Tight em outra roupa.

## Aviso de contradição

O programa passa a reconhecer a mesma peça em roupas diferentes pelos triângulos e pela posição na textura, que não mudam quando o BodySlide veste a peça em outro corpo (`GarmentPieces`, `Contradictions`).

- **Tight:** compara quem tem a mesma peça principal, mesmo com cinto ou jaqueta por cima.
- **Tipo:** compara só quem tem exatamente as mesmas peças, com área e altura parecidas.
- **Transparência:** fica de fora, porque a mesma malha existe opaca e transparente.
- O aviso fica com quem está em desvantagem. No empate do Tight, com quem está sem.
- "Está certo assim" guarda a marcação e cala o aviso até ela mudar.

## Prova

Registrada em `prova-do-proximo-gerador.md`: as 253 roupas do próprio jogo.
