# Código da aplicação

`Anatomy.*` é o motor, independente do SAKR. `Sakr.*` interpreta as medidas.

## Motor anatômico

Mede uma roupa sobre um corpo e descreve o que encontrou. Não conhece SAKR, RobCo nem Fallout 4, e não abre arquivos: recebe malhas e materiais prontos.

| Projeto | Conteúdo |
|---|---|
| `Anatomy.Contracts` | Malhas, materiais, regiões e relatório |
| `Anatomy.Geometry` | BVH, raios, ponto mais próximo e amostragem |
| `Anatomy.Bodies` | Regiões e alturas do CBBE, detecção de corpo embutido na roupa |
| `Anatomy.Engine` | `AnatomyAnalyzer` (motor novo), `Phase3Probe` (cópia fiel da medição antiga, só para comparação) |

Só usa a biblioteca padrão do .NET 10.

```csharp
var body = new PreparedBody(bodyModel);                 // uma vez por corpo
var report = AnatomyAnalyzer.Analyze(body, garment).Report;
```

## Classificação

`Sakr.Classification` recebe o relatório e devolve sugestões com evidências e dúvidas. Também calcula a nota que o SAKR daria, conferida contra o script original em 60.000 combinações.

Versão atual: 5.5. Ver `docs/avaliacoes/classificador-5.5.md`.

## Diferenças em relação à Phase3

- **Folga só em pele coberta.** Antes, metade das distâncias vinha de pele nua.
- **Roupa dentro da pele é um estado próprio** (`Embedded`). Antes contava como pele descoberta.
- **Mínimo de amostras por região.** A lateral do busto passa de 6 para 200 pontos no lote, sem distorcer os totais.
- **Opacidade em intervalo.** Material desconhecido dá mínimo e máximo diferentes, nunca zero.
- **Face de costas só aparece em material de dois lados**, como no jogo.
- **Forma sem nomes:** `FabricBetweenThighs` e `CrotchClosed` separam peças de perna dividida das abertas por baixo.

## Regras

- Valor não medido é `null` ou `NaN`, com motivo em `Warnings`. Nunca zero.
- Mudou o resultado de uma medida: mude `AnatomyAnalyzer.Version`.
- `Phase3Probe` não recebe melhorias.

## Testes

```powershell
dotnet run -c Release --project tests/Anatomy.Tests
dotnet run -c Release --project tests/Sakr.Tests
node tools/phase3-para-pacote.cjs <pasta da Phase3> handoff\local\pacote
dotnet run -c Release --project tests/Anatomy.Parity -- handoff\local\pacote
```

A paridade exige diferença zero ou quase zero contra as medidas ponto a ponto da Phase3. O pacote contém geometria de mods e fica em `handoff/`, fora do Git.

## Pendente

- Corpos com salto: meias com pé inclinado aparecem com até 14% de roupa por dentro no corpo plano. O relatório avisa.

## Aplicação

As roupas vêm de uma `IGarmentSource`, e a tela não sabe qual:

- `GarmentLibrary` lê um pacote de geometria preparado pelo `Sakr.Cli`.
- `Sakr.Mods.ModGarments` lê direto dos mods ligados num perfil do Mod Organizer 2, uma roupa por vez e sem copiar nada para o disco. `ModCatalog` lista antes o que o perfil tem.

As duas devolvem a mesma roupa, e `GarmentFingerprint` comprova isso: resume o que o motor lê, sem nome, cor, pele nem origem. As decisões antigas guardavam outra impressão, a dos arquivos do pacote. `FingerprintMemo` traduz uma na outra, então nada que já foi aprovado precisa de nova conferência.

A medição roda no `QuietScheduler`, com prioridade baixa e metade do processador. O 3D tem relógio próprio, porque o do WPF cai para 10 quadros por segundo quando a tela se atualiza durante a análise (medido na T15: 10 contra 292).

`GarmentPieces` reconhece a mesma peça em roupas diferentes, pela malha, e `Contradictions` aponta onde ela está marcada de dois jeitos. O que a pessoa aceita como certo fica em `contradicoes.json`, junto das decisões.

A conferência em lote (`BatchWindow`) mostra fotos de roupas com a mesma sugestão. `ReviewBatch` decide o que é "sem dúvida" e monta as páginas, e `PhotoStudio` fotografa fora da tela. Uma página aprovada é uma ação só no caderno de decisões, com origem `lote`.


| Projeto | Conteúdo | Depende de |
|---|---|---|
| `Sakr.Classification` | Keywords e nota do SAKR, regras que transformam medidas em sugestões | `Anatomy.Contracts` |
| `Sakr.Project` | Leitura do pacote, análise em segundo plano, resultados guardados, textos das keywords | motor e classificador |
| `Sakr.Scene` | Câmera e cena 3D, sem conhecer Direct3D | `Sakr.Project` |
| `Sakr.Rendering` | Desenho em Direct3D 11 (Vortice) numa janela do Windows | `Sakr.Scene` |
| `Sakr.Words` | Os dois idiomas: escolha do texto e tradução das frases do motor | nada |
| `Sakr.Review` | Escolha de keywords, nota no SAKR Redux, histórico de decisões e importação da rotulagem | `Sakr.Classification` |
| `Sakr.Export` | Patch do RobCo: conferência contra os mods, texto do INI e gravação | `Sakr.Review` |
| `Sakr.App` | Janela WPF | `Sakr.Rendering` e `Sakr.Export` |

A pasta aberta é só lida. O programa escreve em `%LOCALAPPDATA%\SAKR Auto Tagger`: `analises.json`, `preferencias.json`, `erros.log` e `decisoes.jsonl`.

**`decisoes.jsonl` é trabalho humano e não pode ser apagado.** É um histórico que só cresce: uma linha por decisão, desfazer ou refazer. Cada roupa é identificada por plugin e ID local, então a decisão vale em outro pacote e com outra ordem de mods. Guarda também a impressão digital do que a pessoa viu: se a roupa mudar, ela volta como "Conferir de novo". Os outros três arquivos podem ser apagados sem perda.

A arquitetura previa SQLite. O arquivo de texto dá as mesmas garantias para este uso, sem biblioteca nova, e pode ser lido sem o programa.

```
SakrAutoTagger [pasta do pacote]
SakrAutoTagger --teste <saída> <pasta do pacote> [--mods <pasta de mods>] <código da roupa>...
```

### Idiomas

Cada texto traz o português e o inglês no lugar em que é usado: `L("...", "...")` no código e `{local:L '...', '...'}` nas janelas. O motor e o classificador só falam português, e `Language.Engine` traduz as frases deles na hora de mostrar. Os testes acusam frase do motor ou texto de janela sem tradução. O que fica gravado não muda com o idioma.

### Corpos de referência

As medidas são feitas sobre três formas do CBBE. `ReferenceBodies`, em `Sakr.Mods`, monta as três a partir de `Tools/BodySlide/ShapeData/CBBE` da própria pessoa: a malha sem slider, o preset CBBE Curvy na malha reduzida e a forma em que a ASA foi feita. No código ficam só os números dos sliders. Com o CBBE conhecido, o resultado é igual ao dos corpos da calibração: em 1.461 roupas, nenhuma sugestão mudou. O corpo do 3BBB saiu, porque é a mesma forma do CBBE sem slider.

Os corpos ficam em `%LOCALAPPDATA%\SAKR Auto Tagger\referencia` e só são montados se faltarem.

### Patch do RobCo

Só roupa aprovada entra. Cada uma é conferida contra os mods ligados no Mod Organizer 2, que o programa apenas lê: o plugin existe, o ID é de uma roupa criada por ele e ainda não há patch do SAKR para ela.

O SAKR original e o Redux usam o mesmo nome de arquivo, mas 35 das 40 keywords têm outro código. `SakrEdition` guarda as duas tabelas e lê os códigos do ESM instalado pelo EditorID, então uma versão nova que mude os códigos de novo continua servindo. Cada INI diz para qual SAKR foi feito. Um patch da outra versão não conta como patch da roupa, e o programa pede para desligá-lo. Se o ESM instalado não tiver as 40 keywords, o resultado sai como rascunho.

A gravação cria sempre uma pasta nova, com a estrutura que o Mod Organizer 2 instala, e relê cada arquivo para comparar com o que foi mostrado. Recusa destinos dentro do jogo, dos mods ou do `overwrite`. Nada é instalado.

O formato é o dos INIs do udSAKR: `filterByArmors=Plugin|ID:keywordsToAdd=...`. Testado no jogo com o SAKR original. Com o Redux, ainda não.

O `--teste` abre a janela, passa pelas roupas pedidas, clica na revisão como uma pessoa faria e grava imagens e `teste.json`, com quadros por segundo, travadas e memória. Usa uma pasta de dados própria dentro da saída e nunca toca nas decisões de verdade.

`chaves.csv`, com nome, mod e autor, é lido da pasta do pacote ou da pasta acima dela. Sem ele, a lista mostra os códigos.
