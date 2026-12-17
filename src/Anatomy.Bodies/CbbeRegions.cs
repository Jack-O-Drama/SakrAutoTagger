using Anatomy.Contracts;

namespace Anatomy.Bodies;

/// <summary>
/// Regiões do corpo CBBE de referência em pose de repouso, com os limites da Phase3. Os limites são alturas e posições
/// daquele corpo: não usar em corpo de outra forma sem conferir.
/// </summary>
public static class CbbeRegions
{
    /// <summary>Alturas do CBBE de referência: joelho, alto da coxa, dobra do glúteo e barriga.</summary>
    public static BodyLandmarks Landmarks { get; } = new((38, 44), (60, 64), (66, 70), (76, 92));

    public static BodyModel Label(string id, TriangleMesh mesh, SkinBinding skin)
    {
        if (skin.VertexCount != mesh.VertexCount) throw new ArgumentException("Pesos incompatíveis com a malha.", nameof(skin));
        return new(id, mesh, [.. Enumerable.Range(0, mesh.VertexCount).Select(i => Region(mesh.Vertex(i), skin.Dominant(i)))], Landmarks);
    }

    // A ordem das condições faz parte da definição.
    public static BodyRegion Region(Vec3 p, string bone)
    {
        bool Has(params ReadOnlySpan<string> names)
        {
            foreach (string name in names) if (bone.Contains(name, StringComparison.Ordinal)) return true;
            return false;
        }
        double side = Math.Abs(p.X), y = p.Y, z = p.Z;
        if (Has("Toe", "Foot")) return z < 8 ? BodyRegion.Foot : BodyRegion.Ankle;
        if (Has("ForeArm", "Hand")) return BodyRegion.Forearm;
        if (Has("Arm", "Collarbone")) return side < 18 && z < 101 ? BodyRegion.Armpit : z > 102 ? BodyRegion.Shoulder : BodyRegion.UpperArm;
        if (Has("Calf", "Thigh") && z < 67)
            return z < 12 ? BodyRegion.Ankle : z < 34 ? BodyRegion.Calf : z < 43 ? BodyRegion.Knee
                : side > 12 ? BodyRegion.ThighSide : y > 0 ? BodyRegion.ThighFront : BodyRegion.ThighBack;
        if (Has("Butt", "Pelvis_Rear") || z < 79 && y < -3) return BodyRegion.Glute;
        if (z < 78) return side > 9 ? BodyRegion.Hip : BodyRegion.Pelvis;
        if (Has("Neck")) return BodyRegion.Neck;
        if (Has("Rear") || y < -2) return z >= 90 ? BodyRegion.UpperBack : BodyRegion.LowerBack;
        if (z < 83) return BodyRegion.Waist;
        if (z < 92) return z < 87 ? BodyRegion.LowerAbdomen : BodyRegion.UpperAbdomen;
        if (side > 13 && z < 102) return BodyRegion.Armpit;
        if (z > 105) return side > 9 ? BodyRegion.Shoulder : BodyRegion.Cleavage;
        return side < 2.5 ? BodyRegion.BustCenter : side > 10 ? BodyRegion.BustSide : z < 96 ? BodyRegion.BustUnder : BodyRegion.BustFront;
    }
}
