using System.Windows.Markup;

namespace Sakr.App;

/// <summary>Texto de uma janela nas duas línguas: <c>{local:L 'português', 'English'}</c>.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class LExtension(string portuguese, string english) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider services) => Words.Language.L(portuguese, english);
}
