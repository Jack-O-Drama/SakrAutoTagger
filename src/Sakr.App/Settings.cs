using System.IO;
using System.Text.Json;

namespace Sakr.App;

/// <summary>O que o programa lembra entre uma abertura e outra. Fica na pasta do usuário, nunca junto dos mods.</summary>
/// <param name="ModsFolder">Pasta "mods" do Mod Organizer 2, só para leitura.</param>
/// <param name="Organizer">Pasta do Mod Organizer 2 de onde as roupas foram abertas.</param>
/// <param name="Profile">Perfil escolhido nele.</param>
/// <param name="Plugins">Mods escolhidos naquele perfil.</param>
/// <param name="OpensMods">A última abertura foi do Mod Organizer, e não de uma pasta de roupas.</param>
/// <param name="English">Idioma escolhido. Nulo segue o do Windows.</param>
/// <param name="Sakr">Para qual SAKR gerar o patch. Nulo até a pessoa escolher.</param>
internal sealed record Settings(string? LastFolder, string? ModsFolder = null, string? Organizer = null, string? Profile = null, string[]? Plugins = null, bool OpensMods = false, Sakr.Review.SakrVersion? Sakr = null, bool? English = null)
{
    /// <summary>O autoteste troca por uma pasta dele, para nunca encostar nas decisões de verdade.</summary>
    public static string Home { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SAKR Auto Tagger");
    private static string FilePath => Path.Combine(Home, "preferencias.json");

    public static Settings Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Settings>(File.ReadAllBytes(FilePath)) ?? new(LastFolder: null); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return new(LastFolder: null);
    }

    public void Save()
    {
        // Troca o arquivo de uma vez: outra janela do programa nunca lê uma metade e volta tudo ao começo.
        try
        {
            Directory.CreateDirectory(Home);
            string half = $"{FilePath}.{Environment.ProcessId}";
            File.WriteAllBytes(half, JsonSerializer.SerializeToUtf8Bytes(this));
            File.Move(half, FilePath, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
