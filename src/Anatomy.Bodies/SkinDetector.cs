using Anatomy.Contracts;
using Anatomy.Geometry;

namespace Anatomy.Bodies;

/// <summary>Reconhece corpo embutido numa roupa pela coincidência com a superfície de referência, sem usar nomes.</summary>
public sealed class SkinDetector(TriangleMesh body)
{
    private readonly Bvh _tree = new([body]);

    /// <summary>Fração dos vértices sobre a superfície do corpo. Roupa colada costuma ficar a 0,1 unidade ou mais.</summary>
    public double Agreement(TriangleMesh mesh, double tolerance = .02)
    {
        if (mesh.VertexCount == 0) return 0;
        int step = Math.Max(1, mesh.VertexCount / 2000), tested = 0, on = 0;
        for (int i = 0; i < mesh.VertexCount; i += step)
        {
            tested++;
            if (_tree.Nearest(mesh.Vertex(i), tolerance) is not null) on++;
        }
        return (double)on / tested;
    }
}
