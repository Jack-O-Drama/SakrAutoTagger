# SAKR Auto Tagger

A Windows program that looks at the **3D shape** of female outfits from Fallout 4 mods, suggests SAKR (Skimpy Armor Keyword Resource) keywords for them and makes the RobCo Patcher patch. It works with the **original SAKR** and with **SAKR Redux**.

*[Leia em português](README.pt-BR.md)*

## What it does

1. Reads the outfits straight from your Mod Organizer 2 profile. It never changes a mod.
2. Measures each outfit on a body: what it covers, how tight it is, how far down it goes and whether it is see-through.
3. Suggests keywords with the reason for each one, and tells you when it is only guessing.
4. Shows the outfit in 3D so you can check, correct and approve it.
5. Warns you when the same piece is tagged in two ways in different outfits.
6. Makes a folder ready to install as a mod. Only what you approved goes in.

It runs on your computer, without internet or any AI service. It uses Direct3D 11 and does not need an NVIDIA card.

## How to use

You need **Windows 10 or 11 (64-bit)**, **Mod Organizer 2**, **CBBE with its BodySlide files**, **RobCo Patcher** and one of the two **SAKR**.

1. Download the zip from the [Releases page](https://github.com/Jack-O-Drama/SakrAutoTagger/releases) and extract it to any folder outside the game and the mods.
2. Open `SakrAutoTagger.exe` directly, not through Mod Organizer. Nothing else needs to be installed. Windows may say it does not know the program, because it is not signed.
3. Choose your SAKR, then your profile and the mods you want to tag.
4. Check each outfit, correct what is wrong and approve it.
5. Click **Make patch** and save it to a new folder. Install that folder in Mod Organizer as a new mod.

To undo a patch, disable that mod. Your tags are kept in `%LOCALAPPDATA%\SAKR Auto Tagger`. Keep a copy of `decisoes.jsonl` from there: it holds all your work.

## Original SAKR or Redux

Both use the same file name, but the keyword codes changed from one to the other. A patch made for one adds the wrong keywords in the other, and the game gives no warning. So the program asks which one you use, takes its color (yellow for the original, blue for Redux), checks it against what is enabled in Mod Organizer and warns you when they don't match. Your tags work for both: to switch, just make the patch again.

| Version | Author | Checked |
|---|---|---|
| Original SAKR | twistedtrebla | 1.1.2 |
| [SAKR Redux](https://github.com/NoAbleEngles/SAKR) | Evi1Panda | 1.1.0 |

## Status

This is a test version, made for **Fallout 4 OG 1.10.163**. The program speaks English and Portuguese.

**Why CBBE:** the program measures outfits on that body, and the first time it runs it builds what it needs from your own copy. CBBE may be disabled in Mod Organizer. No body is included in this repository, because they belong to another author.

It only works with **Mod Organizer 2**. Outfits made for Fusion Girl or other bodies open, but the suggestions were not tested on them.

The suggestions make mistakes. The evaluations, with the limits of each one, are in [`docs/avaliacoes`](docs/avaliacoes) (in Portuguese).

## Building

You need Windows and the .NET SDK 10.

```powershell
dotnet build SakrAutoTagger.slnx -c Release
dotnet run -c Release --project tests/Anatomy.Tests
dotnet run -c Release --project tests/Sakr.Tests
```

The code is explained in [`src/README.md`](src/README.md) (in Portuguese).

## License

[GPL-3.0](LICENSE). It uses [Mutagen](https://github.com/Mutagen-Modding/Mutagen), [NiflySharp](https://www.nuget.org/packages/nifly) and Vortice.Windows, among other libraries. All of them, with their licenses, are in [`THIRD-PARTY-NOTICES.txt`](THIRD-PARTY-NOTICES.txt).

No mesh, texture, picture or mod plugin is part of this repository. SAKR, RobCo Patcher, CBBE and the mods mentioned belong to their authors.

Made by Jack-O-Drama, with help from Claude.
