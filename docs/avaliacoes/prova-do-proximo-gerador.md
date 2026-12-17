# Prova do próximo gerador

A reserva da versão 5.0 já foi usada. Em 16/12/2026, antes de qualquer imagem de mods novos ser gravada para análise, estes mods do perfil `Cloned CS TEST` foram separados:

| Plugin | Roupas | Por quê |
|---|---:|---|
| `VtawWardrobe9.esp` | 392 | Muitas peças variadas, de autor conhecido |
| `[FB] Modern Triggermen.esp` | 17 | Autor que o gerador nunca viu |
| `Minutemen Operator Armor Mashup.esp` | 4 | Autor que o gerador nunca viu |
| `VtawNellCombatSuit.esp` e `.esl` | 14 | Conjunto que o gerador nunca viu |

Regras:

- Claude não vê imagens, medidas nem sugestões dessas roupas enquanto escreve regras.
- A resposta certa é a de Jack, dada na tela do programa.
- A próxima versão é medida nelas uma vez só, depois de congelada.
- Se uma delas for usada para criar uma regra, deixa de ser prova, e isso é escrito aqui.

A versão a medir é a 5.1, congelada em 16/12/2026 com SHA-256 `ecb3205c7097f7cd272b739b26a2db378464798ec1e503024ff96e95a10e3d07`, antes de Jack conferir qualquer uma destas roupas.

Limite conhecido: Jack confere vendo a sugestão da 5.1, então a resposta pode pender para ela. Na comparação com a 5.0 isso favorece a 5.1, e o resultado será lido com esse desconto.

## Resultado da 5.1 · 16/12/2026

**Prova consumida.** Medida uma vez com `tests/Sakr.Proof`. O código tinha o SHA-256 congelado, e a conta foi escrita antes de abrir as respostas. Cópia de `decisoes.jsonl`: `1d55cd58ba6b78a73cc6085fea252dc42c0b1d4ee4732bf17850c93b088fd605`.

Jack aprovou as 427 roupas. Três não tinham sugestão da 5.0 guardada e ficaram fora da comparação.

| 424 roupas | Precisão | Recall | F1 | Bases certas | Exatas | Erro de nota |
|---|---:|---:|---:|---:|---:|---:|
| 5.0 | 86,1% | 92,2% | 89,0% | 350 (83%) | 340 (80%) | 2,7 |
| **5.1** | **89,8%** | **93,2%** | **91,5%** | **367 (87%)** | **364 (86%)** | **2,1** |

Só nas 306 em que Jack ou um dos geradores marcou alguma coisa, as exatas vão de 222 (73%) para 246 (80%).

### Como ler

- **O número é otimista.** Jack conferiu vendo a sugestão, e aprovar é mais fácil que corrigir. O sinal mais claro é a calça justa: 48 de 50 aceitas aqui, contra nenhuma de 11 na reserva da 5.0, que ele rotulou sem ver sugestão.
- A vantagem sobre a 5.0 também pende para a 5.1, que era a versão na tela.
- **Não diz nada sobre autores novos.** As 21 peças de Triggermen e Minutemen ficaram sem keyword nenhuma. A prova é, na prática, só de roupas da Vtaw, que também está no desenvolvimento.
- Claude deu opinião em cinco peças a pedido de Jack: Top 8 V4, Naughty Panty Wet, Dark Nurse Bikini Panty, Top 9 V3 e um macacão aberto. Comentou também o Secretary Blazer.

### Erros que se repetem

- Saia com meia opaca ainda vira calça comprida: cerca de 8 conjuntos.
- Peça com o seio à mostra ainda ganha top: cerca de 15, o erro mais comum.
- Sutiã, calcinha ou hot pants ficam sem marcar em conjuntos com várias camadas.
- Meia de furinhos sumiu na 5.1: 2 peças que a 5.0 acertava.
- Fluido transparente virou calcinha.

Daqui em diante estas roupas podem ser usadas para melhorar as regras. A próxima versão precisa de outra prova, de preferência de outros autores e com parte das respostas dada sem ver a sugestão.

## Prova da 5.4: roupas do próprio jogo

Escolhida em 17/12/2026, com a 5.4 já congelada em `915db2afa18901f5a70fad92131366dbaf6d721f6d4c219b8577c5fe7f6f495d` e antes de Claude ter as malhas.

- **Roupas:** as 253 do `Fallout4.esm` que Jack aprovou em 17/12/2026. O autor é novo para o gerador.
- **Conta:** as mesmas medidas da prova da 5.1, comparando a 5.3 e a 5.4 com a resposta de Jack.
- **Uma vez só.** Depois disso, as roupas podem ser usadas para melhorar as regras.

Limites conhecidos, anotados antes de medir:

- Jack respondeu vendo a sugestão da 5.3, e isso favorece a 5.3.
- Claude já viu fotos de cerca de 100 formas e sabe quais 43 sugestões Jack mudou. Nenhuma regra da 5.4 foi escrita por causa delas, mas não é uma prova às cegas.

### Resultado da 5.4 · 17/12/2026

**Prova consumida.** Medida uma vez, com o código no SHA-256 congelado. As 253 foram reconhecidas como as mesmas que Jack viu. Cópia de `decisoes.jsonl`: `566dc15c16c2d91d4953d1ada703b12fc2c5739d6886e5445f986a08606ef992`.

| 253 roupas | Precisão | Recall | F1 | Bases certas | Exatas | Erro de nota |
|---|---:|---:|---:|---:|---:|---:|
| **5.3** | **84,4%** | 94,0% | **88,9%** | 207 (82%) | **207 (82%)** | **3,8** |
| 5.4 | 83,0% | 94,0% | 88,1% | 207 (82%) | 197 (78%) | 4,2 |

**A 5.4 não melhorou nas roupas do jogo.** Ela mudou a sugestão de 10, e nas 10 ficou pior que a resposta de Jack: sempre um Tight a mais, quatro em calça (Bomber Jacket, Fatigues e dois Utility Coveralls) e seis em top.

### Como ler

- 206 das 253 foram aprovadas em lote, aceitando a sugestão da 5.3. Isso favorece a 5.3. Nas 47 conferidas uma a uma, as duas empatam: F1 30,2 e 30,0.
- Mesmo com esse desconto, não há sinal de que o ganho da 5.4 no Wardrobe 10 e no 11 passe para outro autor. A regra nova de Tight da calça é a primeira suspeita.
- As 47 uma a uma são justamente as que a sugestão errava, por isso o número é tão baixo. Não é a qualidade do gerador em geral.

### Erros que se repetem

- Nove conjuntos com calça comprida viram saia longa, e outros nove viram mini com meia.
- Jaleco com saia e meia vira calça: 3.
- Armadura completa vira top comum: 6.

Daqui em diante estas roupas podem ser usadas para melhorar as regras. A próxima versão precisa de outra prova.

## Prova da 5.5: roupas dos DLCs

Escolhida em 17/12/2026, com a 5.5 já congelada em `ba2c087fcf76a318b3b8bb41f3f60164ba5a2bca6d4088031e9ed0b58aa7f88b`. Jack não conferiu nenhuma, e Claude não viu medidas nem sugestões delas.

- **Roupas:** as de `DLCRobot.esm`, `DLCCoast.esm` e `DLCNukaWorld.esm` que o programa conseguir abrir.
- **Conta:** as mesmas medidas das provas anteriores, comparando a 5.3, a 5.4 e a 5.5 com a resposta de Jack.
- **Uma a uma:** Jack confere sem aprovar em página, porque a aprovação em lote favorece a versão que está na tela.
- **Uma vez só.**

Limites conhecidos, anotados antes de medir:

- As malhas são do mesmo estúdio das roupas do jogo, que já ensinaram a 5.5. É um teste de roupa nova, e não de autor novo.
- Jack vai ver a sugestão da 5.5 enquanto responde, e isso favorece a 5.5.
