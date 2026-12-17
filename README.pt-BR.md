# SAKR Auto Tagger

Programa para Windows que analisa a **forma 3D** das roupas femininas de mods de Fallout 4, sugere as keywords do SAKR (Skimpy Armor Keyword Resource) e gera o patch para o RobCo Patcher. Serve para o **SAKR original** e para o **SAKR Redux**.

*[Read this in English](README.md)*

## O que faz

1. Lê as roupas direto do perfil do Mod Organizer 2. Não altera nenhum mod.
2. Mede cada roupa sobre um corpo: o que cobre, o quanto é justa, até onde desce, se é transparente.
3. Sugere as keywords, com o motivo de cada uma, e diz quando é só palpite.
4. Mostra a roupa em 3D, para você conferir, corrigir e aprovar.
5. Avisa quando a mesma peça está marcada de dois jeitos em roupas diferentes.
6. Gera uma pasta pronta para instalar como mod. Só entra o que você aprovou.

Funciona no seu computador, sem internet e sem IA externa. Usa Direct3D 11 e não exige placa NVIDIA.

## Como usar

Você precisa do **Windows 10 ou 11 (64 bits)**, do **Mod Organizer 2**, do **CBBE com os arquivos do BodySlide**, do **RobCo Patcher** e de um dos dois **SAKR**.

1. Baixe o zip na [página de Releases](https://github.com/Jack-O-Drama/SakrAutoTagger/releases) e extraia em qualquer pasta fora do jogo e dos mods.
2. Abra o `SakrAutoTagger.exe` direto, e não pelo Mod Organizer. Não precisa instalar mais nada. O Windows pode dizer que não conhece o programa, porque ele não é assinado.
3. Escolha o seu SAKR, depois o perfil e os mods que quer marcar.
4. Confira cada roupa, corrija o que estiver errado e aprove.
5. Clique em **Gerar patch** e grave numa pasta nova. Instale essa pasta no Mod Organizer como um mod novo.

Para desfazer um patch, desligue esse mod. Suas marcações ficam em `%LOCALAPPDATA%\SAKR Auto Tagger`. Guarde uma cópia do `decisoes.jsonl` de lá: é onde está todo o seu trabalho.

## SAKR original ou Redux

Os dois usam o mesmo nome de arquivo, mas os códigos das keywords mudaram de um para o outro. Um patch feito para um marca coisas erradas no outro, sem nenhum aviso do jogo. Por isso o programa pergunta qual você usa, fica com a cor dele (amarelo no original, azul no Redux), confere com o que está ligado no Mod Organizer e avisa quando não bate. As suas marcações servem para os dois: para trocar, é só gerar o patch de novo.

| Versão | Autoria | Conferida |
|---|---|---|
| SAKR original | twistedtrebla | 1.1.2 |
| [SAKR Redux](https://github.com/NoAbleEngles/SAKR) | Evi1Panda | 1.1.0 |

## Estado

Esta é uma versão de teste, feita para o **Fallout 4 OG 1.10.163**. O programa fala português e inglês.

**Por que o CBBE:** o programa mede as roupas sobre o corpo dele e, na primeira vez, monta sozinho o que precisa a partir da sua cópia. O CBBE pode estar desligado no Mod Organizer. Nenhum corpo vem neste repositório, porque são de outro autor.

Só funciona com o **Mod Organizer 2**. Roupas feitas para o Fusion Girl ou outro corpo abrem, mas as sugestões não foram testadas nelas.

As sugestões erram. As avaliações, com os limites de cada uma, estão em [`docs/avaliacoes`](docs/avaliacoes).

## Compilar

Precisa do Windows e do .NET SDK 10.

```powershell
dotnet build SakrAutoTagger.slnx -c Release
dotnet run -c Release --project tests/Anatomy.Tests
dotnet run -c Release --project tests/Sakr.Tests
```

O código está explicado em [`src/README.md`](src/README.md).

## Licença

[GPL-3.0](LICENSE). Usa [Mutagen](https://github.com/Mutagen-Modding/Mutagen), [NiflySharp](https://www.nuget.org/packages/nifly) e Vortice.Windows, entre outras bibliotecas. Todas, com as licenças, estão em [`THIRD-PARTY-NOTICES.txt`](THIRD-PARTY-NOTICES.txt).

Nenhuma malha, textura, foto ou plugin de mod faz parte deste repositório. SAKR, RobCo Patcher, CBBE e os mods citados são dos seus autores.

Feito por Jack-O-Drama, com ajuda do Claude.
