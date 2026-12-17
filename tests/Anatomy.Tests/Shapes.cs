using Anatomy.Contracts;

static class Shapes
{
    /// <summary>Quadrado de lado 2·half no plano Z, com a face para +Z.</summary>
    public static TriangleMesh Plane(double z, double half = 5, double centerX = 0, bool flip = false, string name = "plano")
    {
        float a = (float)(centerX - half), b = (float)(centerX + half), h = (float)half, zz = (float)z;
        return new(name, [a, -h, zz, b, -h, zz, b, h, zz, a, h, zz], flip ? [0, 2, 1, 0, 3, 2] : [0, 1, 2, 0, 2, 3], [0, 0, 1, 0, 1, 1, 0, 1]);
    }

    /// <summary>Tubo vertical aberto, com as faces para fora.</summary>
    public static TriangleMesh Tube(double radius, double bottom, double top, double centerX = 0, string name = "tubo", int sides = 48, int rows = 12)
    {
        var positions = new List<float>();
        var triangles = new List<int>();
        for (int r = 0; r <= rows; r++)
            for (int s = 0; s < sides; s++)
            {
                double angle = 2 * Math.PI * s / sides;
                positions.AddRange([(float)(centerX + radius * Math.Cos(angle)), (float)(radius * Math.Sin(angle)), (float)(bottom + (top - bottom) * r / rows)]);
                if (r == rows) continue;
                int a = r * sides + s, b = r * sides + (s + 1) % sides;
                triangles.AddRange([a, b, b + sides, a, b + sides, a + sides]);
            }
        return new(name, [.. positions], [.. triangles]);
    }

    public static TriangleMesh Merge(string name, params TriangleMesh[] meshes)
    {
        var positions = new List<float>();
        var triangles = new List<int>();
        foreach (var mesh in meshes)
        {
            int offset = positions.Count / 3;
            positions.AddRange(mesh.Positions);
            triangles.AddRange(mesh.Triangles.Select(i => i + offset));
        }
        return new(name, [.. positions], [.. triangles]);
    }

    public static BodyModel Body(TriangleMesh mesh, Func<Vec3, BodyRegion> region) =>
        new("teste", mesh, [.. Enumerable.Range(0, mesh.VertexCount).Select(i => region(mesh.Vertex(i)))]);

    /// <summary>Duas pernas separadas por um vão de 4 unidades.</summary>
    public static BodyModel Legs() => Body(Merge("pernas", Tube(3, 40, 70, -5), Tube(3, 40, 70, 5)), _ => BodyRegion.ThighFront);

    public static BodyModel Skin() => Body(Plane(0), _ => BodyRegion.BustFront);

    public static GarmentModel Garment(params TriangleMesh[] meshes) =>
        new("roupa", [.. meshes.Select(mesh => new GarmentPart(mesh, SurfaceMaterial.Opaque, PartRole.Fabric))]);

    public static SurfaceMaterial Sheer(byte alpha, bool? twoSided = true) =>
        new() { AlphaBlend = true, AlphaMap = new(1, 1, [alpha]), TwoSided = twoSided };
}
