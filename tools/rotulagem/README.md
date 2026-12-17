# Tela de rotulagem

Abra `index.html` no Chrome ou no Edge, com duplo clique. Não usa internet nem instalação, e nenhum arquivo do pacote é alterado.

- **Entrada:** a pasta do pacote no formato da T3 ou da T6, com `corpos/`.
- **Saída:** `rotulos-<pacote>-<feitas>de<total>.json`, com marcações, dúvidas, observação, tempo e corpo usado por peça.
- **Cega:** não mostra nome, medida, família, divisão nem sugestão. A ordem é fixa e embaralhada.
- **Repetição:** 10% das peças voltam no fim, com a chave terminada em `#2`. Servem para medir a concordância de Jack com ele mesmo, e não contam como peça nova.
- **Corpo:** peças listadas em `slot33.json` substituem o corpo no jogo, então só a pele da própria roupa aparece. Nas demais, usa o corpo que menos atravessa a roupa, recuado de 0,6 a 3 unidades conforme a peça. É só exibição. O motor não usa esta escolha.
- **Fora:** as peças de `fora.json` não entram na fila.
- **Definições:** resumidas dos textos do MCM do SAKR 1.1.2.
