# Classificador 5.1

Data: 16/12/2026. Classificador `sakr-5.1`, motor `anatomy-0.3`.

**Congelado antes da prova.** SHA-256 `ecb3205c7097f7cd272b739b26a2db378464798ec1e503024ff96e95a10e3d07`, calculado como no 5.0, sobre os mesmos 19 arquivos de `src/`. A prova está em `prova-do-proximo-gerador.md` e ainda não foi medida.

## De onde veio

Claude olhou as folhas da T17 de 630 peças de quatro mods que o 5.0 nunca tinha visto: Wardrobe 10, Wardrobe 11, Mysterious Stranger e DX Vault Girl Shorts. Os erros eram de poucos tipos. As malhas vieram pela T18 (`Sakr.Bundle`).

## O que mudou

Motor: **visão do chão** (`OpenBelowFront`, `OpenBelowBack`), ideia de Jack. No meio das pernas, entra no vão atrás do tecido de fora e desce. Numa saia o caminho está livre, mesmo com calcinha ou short por dentro. Num short, calça ou calcinha, o gancho fecha.

Classificador:

| Antes | Agora |
|---|---|
| Saia com calcinha por baixo virava hot pants | Saia |
| Saia com meia opaca e vestido com fenda viravam calça | Saia, com a meia quando há |
| Maiô com bota alta ou coldre virava calça | Calcinha e meia longa |
| Joelheira e tiras viravam meia | Nada. Bota que passa do joelho conta como meia longa, regra de Jack |
| Maiô cavado recebia CropTop | Só recebe com mais de 2 unidades de barriga à mostra |
| Jaqueta aberta com o busto de fora ganhava decote ou ficava sem resposta | Nada |
| Mochila, cachecol e arreio viravam sutiã | Nada |
| Camiseta cortada embaixo do busto virava biquíni | Top |
| Biquíni de fio ficava sem resposta | Calcinha |

Nenhuma regra usa nome de roupa, autor ou mod.

## Medidas

| Conjunto | 5.0 | 5.1 |
|---|---:|---:|
| 102 de desenvolvimento, F1 | 91,2% | 91,0% |
| Exatas | 79 | 79 |
| Bases certas | 91 | 91 |
| 630 novas: peças sem resposta | 37 | 3 |
| 630 novas: peças com keywords diferentes do 5.0 | - | 95 |

A única diferença nas 102 é a Kova, que agora recebe meia longa pelas botas. O rótulo dela é anterior à regra de Jack.

As 95 peças que mudaram foram conferidas por Claude nas fotos. **Isso não é medida de acerto:** as regras foram escritas olhando essas mesmas peças. O acerto em roupa nova só sai da prova.

## O que ainda erra

- Calcinha com liga ou placas de armadura ainda pode virar hot pants (Lingerie Panties, Bodysuit Armor Panties).
- Camada quase invisível por cima de lingerie conta como saia.
- Tiras, joelheira e bota juntas podem parecer uma bota alta.
- Bolero com biquíni fica sem sutiã.
- Peças em que o busto aparece por um recorte continuam com decote.
- Camisa comprida sobre short pode virar saia (Good Morning, Pack Scavenger).

## Reprodução

Os `.zip` da T18 ficam em `handoff`, fora do Git. A reserva do 5.0 não foi medida de novo.
