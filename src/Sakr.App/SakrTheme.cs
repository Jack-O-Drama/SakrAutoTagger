using System.Windows;
using Sakr.Review;

namespace Sakr.App;

/// <summary>A cor de destaque do programa é a do SAKR em uso: amarelo no original, azul no Redux.</summary>
internal static class SakrTheme
{
    public static void Apply(SakrVersion version) =>
        Application.Current.Resources["Chosen"] = Application.Current.FindResource(version == SakrVersion.Redux ? "ReduxColor" : "OriginalColor");

    /// <summary>Guarda a escolha e troca a cor das janelas abertas.</summary>
    public static void Choose(SakrVersion version)
    {
        (Settings.Load() with { Sakr = version }).Save();
        Apply(version);
    }
}
