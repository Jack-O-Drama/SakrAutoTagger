using System.Numerics;

namespace Sakr.Scene;

/// <param name="Right">Direita da tela, no espaço do jogo.</param>
/// <param name="Forward">Para dentro da tela.</param>
/// <param name="Scale">Unidades do jogo para coordenadas de recorte.</param>
public readonly record struct CameraFrame(Vector3 Right, Vector3 Up, Vector3 Forward, Vector3 Center, Vector2 Scale, Vector2 Shift);

/// <summary>Gira em volta da roupa, sem perspectiva: assim o comprimento de uma barra não muda com a distância.</summary>
public sealed class OrbitCamera
{
    private const double MinimumZoom = .5, MaximumZoom = 14;

    /// <summary>Graus. Zero é de frente, e 180 é de costas.</summary>
    public double Yaw { get; private set; }
    /// <summary>Graus. Positivo olha de baixo.</summary>
    public double Pitch { get; private set; }
    public double Zoom { get; private set; } = 1;
    private Vector2 _pan;
    private Vector3 _center = new(0, 0, 70);
    private double _height = 165;

    public void Look(double yaw, double pitch) => (Yaw, Pitch) = (yaw % 360, Math.Clamp(pitch, -89, 89));

    public void Turn(double pixelsX, double pixelsY) => Look(Yaw - pixelsX * .45, Pitch - pixelsY * .45);

    public void Pan(double pixelsX, double pixelsY) => _pan += new Vector2((float)pixelsX, (float)pixelsY);

    /// <summary>Aproxima mantendo parado o ponto que está sob o cursor, medido a partir do centro da tela.</summary>
    public void ZoomAt(double factor, double fromCenterX, double fromCenterY)
    {
        double zoom = Math.Clamp(Zoom * factor, MinimumZoom, MaximumZoom), ratio = zoom / Zoom;
        var point = new Vector2((float)fromCenterX, (float)fromCenterY);
        _pan = point - (point - _pan) * (float)ratio;
        Zoom = zoom;
    }

    /// <summary>Enquadra uma caixa e desfaz aproximação e deslocamento. A direção do olhar não muda.</summary>
    public void Fit(Vector3 minimum, Vector3 maximum, bool keepAxis)
    {
        var size = maximum - minimum;
        _center = (minimum + maximum) / 2;
        // Com o corpo à mostra, gira em volta da coluna, e não do meio de uma mochila.
        if (keepAxis) (_center.X, _center.Y) = (0, 0);
        _height = Math.Max(Math.Max(size.Z, keepAxis ? 0 : new Vector2(size.X, size.Y).Length()), 12) * 1.18;
        Zoom = 1;
        _pan = default;
    }

    public CameraFrame Frame(int width, int height)
    {
        double yaw = Yaw * Math.PI / 180, pitch = Pitch * Math.PI / 180;
        float c = (float)Math.Cos(yaw), s = (float)Math.Sin(yaw), p = (float)Math.Sin(pitch), q = (float)Math.Cos(pitch);
        float up = (float)(2 * Zoom / _height);
        return new(new(-c, -s, 0), new(-s * p, c * p, q), new(s * q, -c * q, p), _center, new(up * height / width, up),
            new(_pan.X * 2 / width, -_pan.Y * 2 / height));
    }
}
