using Anatomy.Contracts;

namespace Anatomy.Geometry;

/// <param name="U">Coordenada baricêntrica do segundo vértice.</param>
/// <param name="V">Coordenada baricêntrica do terceiro vértice.</param>
public readonly record struct RayHit(int Triangle, double Distance, double U, double V);
public readonly record struct NearestHit(int Triangle, double Distance, Vec3 Point);

/// <summary>
/// Árvore de volumes sobre um conjunto de malhas. Imutável depois de criada, pode ser consultada em paralelo.
/// A interseção usa as mesmas tolerâncias da Phase3.
/// </summary>
public sealed class Bvh
{
    private const int LeafSize = 4;
    private const double ParallelEpsilon = 1e-10;
    private const double MinimumArea = 1e-9;

    private struct Node
    {
        public Vec3 Min, Max;
        /// Folha: início em _order. Interno: índice do primeiro filho (o segundo é o seguinte).
        public int Start;
        public int Count;
    }

    private readonly Vec3[] _a, _ab, _ac, _normal;
    private readonly int[] _mesh, _face, _order;
    private readonly Node[] _nodes;
    private int _used;

    public int TriangleCount => _a.Length;
    public bool IsEmpty => _a.Length == 0;
    public Vec3 Min => _nodes[0].Min;
    public Vec3 Max => _nodes[0].Max;

    public Bvh(IReadOnlyList<TriangleMesh> meshes)
    {
        int capacity = meshes.Sum(mesh => mesh.TriangleCount);
        var a = new List<Vec3>(capacity);
        var ab = new List<Vec3>(capacity);
        var ac = new List<Vec3>(capacity);
        var normal = new List<Vec3>(capacity);
        var mesh = new List<int>(capacity);
        var face = new List<int>(capacity);
        for (int m = 0; m < meshes.Count; m++)
        {
            var source = meshes[m];
            for (int f = 0; f < source.TriangleCount; f++)
            {
                var p = source.Vertex(source.Triangles[3 * f]);
                var e = source.Vertex(source.Triangles[3 * f + 1]) - p;
                var g = source.Vertex(source.Triangles[3 * f + 2]) - p;
                var n = Vec3.Cross(e, g);
                if (n.Length / 2 <= MinimumArea) continue;
                a.Add(p); ab.Add(e); ac.Add(g); normal.Add(n.Normalized()); mesh.Add(m); face.Add(f);
            }
        }
        (_a, _ab, _ac, _normal, _mesh, _face) = ([.. a], [.. ab], [.. ac], [.. normal], [.. mesh], [.. face]);
        _order = [.. Enumerable.Range(0, _a.Length)];
        _nodes = new Node[Math.Max(1, 2 * _a.Length)];
        _used = 1;
        if (_a.Length > 0) Build(0, 0, _a.Length);
    }

    /// <summary>Índice da malha de origem na lista usada para criar a árvore.</summary>
    public int MeshOf(int triangle) => _mesh[triangle];
    public int FaceOf(int triangle) => _face[triangle];
    public Vec3 NormalOf(int triangle) => _normal[triangle];

    private Vec3 Centroid(int t) => _a[t] + (_ab[t] + _ac[t]) * (1.0 / 3);

    private void Build(int index, int start, int count)
    {
        Vec3 min = new(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity), max = -min;
        Vec3 low = min, high = max;
        for (int i = start; i < start + count; i++)
        {
            int t = _order[i];
            Vec3 p = _a[t], q = p + _ab[t], r = p + _ac[t];
            min = Lower(min, Lower(p, Lower(q, r)));
            max = Upper(max, Upper(p, Upper(q, r)));
            var c = Centroid(t);
            low = Lower(low, c);
            high = Upper(high, c);
        }
        // Folga de arredondamento: a + (b - a) pode diferir de b no último bit.
        double slack = 1e-9 * (1 + Math.Max(Max3(Abs(min)), Max3(Abs(max))));
        ref var node = ref _nodes[index];
        node.Min = min - new Vec3(slack, slack, slack);
        node.Max = max + new Vec3(slack, slack, slack);
        if (count <= LeafSize) { node.Start = start; node.Count = count; return; }

        var size = high - low;
        int axis = size.X >= size.Y && size.X >= size.Z ? 0 : size.Y >= size.Z ? 1 : 2;
        double cut = (Axis(low, axis) + Axis(high, axis)) / 2;
        int left = start, right = start + count - 1;
        while (left <= right)
        {
            if (Axis(Centroid(_order[left]), axis) < cut) left++;
            else { (_order[left], _order[right]) = (_order[right], _order[left]); right--; }
        }
        int half = left - start;
        // Divisão muito desigual: ordena e corta na mediana, o que limita a profundidade.
        if (Math.Min(half, count - half) < Math.Max(1, count / 16))
        {
            Array.Sort(_order, start, count, Comparer<int>.Create((x, y) =>
                Axis(Centroid(x), axis).CompareTo(Axis(Centroid(y), axis)) is var order and not 0 ? order : x.CompareTo(y)));
            half = count / 2;
        }
        int child = _used;
        _used += 2;
        node.Start = child;
        node.Count = 0;
        Build(child, start, half);
        Build(child + 1, start + half, count - half);
    }

    /// <summary>Primeira interseção até <paramref name="reach"/>, ou nulo.</summary>
    public RayHit? Raycast(Vec3 origin, Vec3 direction, double reach)
    {
        if (IsEmpty) return null;
        RayHit? best = null;
        Vec3 inverse = new(1 / direction.X, 1 / direction.Y, 1 / direction.Z);
        Span<int> stack = stackalloc int[256];
        int depth = 0;
        if (!Enters(0, origin, direction, inverse, reach, out _)) return null;
        stack[depth++] = 0;
        while (depth > 0)
        {
            int index = stack[--depth];
            if (best is not null && !Enters(index, origin, direction, inverse, reach, out _)) continue;
            ref readonly var node = ref _nodes[index];
            if (node.Count > 0)
            {
                for (int i = node.Start; i < node.Start + node.Count; i++)
                    if (Intersect(_order[i], origin, direction, reach) is { } hit
                        && (best is not { } current || hit.Distance < current.Distance
                            || hit.Distance == current.Distance && hit.Triangle < current.Triangle))
                    {
                        best = hit;
                        reach = hit.Distance;
                    }
                continue;
            }
            bool a = Enters(node.Start, origin, direction, inverse, reach, out double nearA);
            bool b = Enters(node.Start + 1, origin, direction, inverse, reach, out double nearB);
            if (a && b)
            {
                bool first = nearA <= nearB;
                stack[depth++] = first ? node.Start + 1 : node.Start;
                stack[depth++] = first ? node.Start : node.Start + 1;
            }
            else if (a) stack[depth++] = node.Start;
            else if (b) stack[depth++] = node.Start + 1;
        }
        return best;
    }

    /// <summary>Todas as interseções, da mais próxima à mais distante.</summary>
    public void RaycastAll(Vec3 origin, Vec3 direction, double reach, List<RayHit> hits)
    {
        hits.Clear();
        if (IsEmpty) return;
        Vec3 inverse = new(1 / direction.X, 1 / direction.Y, 1 / direction.Z);
        Span<int> stack = stackalloc int[256];
        int depth = 0;
        stack[depth++] = 0;
        while (depth > 0)
        {
            int index = stack[--depth];
            if (!Enters(index, origin, direction, inverse, reach, out _)) continue;
            ref readonly var node = ref _nodes[index];
            if (node.Count == 0) { stack[depth++] = node.Start; stack[depth++] = node.Start + 1; continue; }
            for (int i = node.Start; i < node.Start + node.Count; i++)
                if (Intersect(_order[i], origin, direction, reach) is { } hit) hits.Add(hit);
        }
        hits.Sort((x, y) => x.Distance.CompareTo(y.Distance) is var order and not 0 ? order : x.Triangle.CompareTo(y.Triangle));
    }

    /// <summary>Ponto da superfície mais próximo até <paramref name="reach"/>, ou nulo.</summary>
    public NearestHit? Nearest(Vec3 point, double reach = double.PositiveInfinity)
    {
        if (IsEmpty) return null;
        NearestHit? best = null;
        double limit = reach * reach;
        Span<int> stack = stackalloc int[256];
        int depth = 0;
        stack[depth++] = 0;
        while (depth > 0)
        {
            int index = stack[--depth];
            if (DistanceSquared(index, point) > limit) continue;
            ref readonly var node = ref _nodes[index];
            if (node.Count > 0)
            {
                for (int i = node.Start; i < node.Start + node.Count; i++)
                {
                    int t = _order[i];
                    var q = ClosestPoint(t, point);
                    var d = q - point;
                    double squared = Vec3.Dot(d, d);
                    if (squared > limit || squared == limit && (best is null || t > best.Value.Triangle)) continue;
                    best = new(t, Math.Sqrt(squared), q);
                    limit = squared;
                }
                continue;
            }
            bool first = DistanceSquared(node.Start, point) <= DistanceSquared(node.Start + 1, point);
            stack[depth++] = first ? node.Start + 1 : node.Start;
            stack[depth++] = first ? node.Start : node.Start + 1;
        }
        return best;
    }

    /// <summary>Interseção com um triângulo, sem a árvore. Exposta para os testes por força bruta.</summary>
    public RayHit? Intersect(int t, Vec3 origin, Vec3 direction, double reach)
    {
        var h = Vec3.Cross(direction, _ac[t]);
        double determinant = Vec3.Dot(_ab[t], h);
        if (Math.Abs(determinant) < ParallelEpsilon) return null;
        var s = origin - _a[t];
        double u = Vec3.Dot(s, h) / determinant;
        if (u < 0 || u > 1) return null;
        var q = Vec3.Cross(s, _ab[t]);
        double v = Vec3.Dot(direction, q) / determinant;
        if (v < 0 || u + v > 1) return null;
        double distance = Vec3.Dot(_ac[t], q) / determinant;
        return distance >= 0 && distance <= reach ? new(t, distance, u, v) : null;
    }

    /// <summary>Ponto mais próximo num triângulo (Ericson, Real-Time Collision Detection, 5.1.5).</summary>
    public Vec3 ClosestPoint(int t, Vec3 p)
    {
        Vec3 a = _a[t], ab = _ab[t], ac = _ac[t], ap = p - a;
        double d1 = Vec3.Dot(ab, ap), d2 = Vec3.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0) return a;
        var bp = ap - ab;
        double d3 = Vec3.Dot(ab, bp), d4 = Vec3.Dot(ac, bp);
        if (d3 >= 0 && d4 <= d3) return a + ab;
        double vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
        var cp = ap - ac;
        double d5 = Vec3.Dot(ab, cp), d6 = Vec3.Dot(ac, cp);
        if (d6 >= 0 && d5 <= d6) return a + ac;
        double vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
        double va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
            return a + ab + (ac - ab) * ((d4 - d3) / (d4 - d3 + (d5 - d6)));
        double scale = 1 / (va + vb + vc);
        return a + ab * (vb * scale) + ac * (vc * scale);
    }

    private bool Enters(int index, Vec3 o, Vec3 d, Vec3 inverse, double reach, out double near)
    {
        ref readonly var node = ref _nodes[index];
        near = 0;
        double far = reach;
        return Slab(o.X, d.X, inverse.X, node.Min.X, node.Max.X, ref near, ref far)
            && Slab(o.Y, d.Y, inverse.Y, node.Min.Y, node.Max.Y, ref near, ref far)
            && Slab(o.Z, d.Z, inverse.Z, node.Min.Z, node.Max.Z, ref near, ref far);
    }

    private static bool Slab(double o, double d, double inverse, double min, double max, ref double near, ref double far)
    {
        if (Math.Abs(d) < 1e-12) return o >= min && o <= max;
        double a = (min - o) * inverse, b = (max - o) * inverse;
        if (a > b) (a, b) = (b, a);
        if (a > near) near = a;
        if (b < far) far = b;
        return near <= far;
    }

    private double DistanceSquared(int index, Vec3 p)
    {
        ref readonly var node = ref _nodes[index];
        double x = Math.Max(Math.Max(node.Min.X - p.X, p.X - node.Max.X), 0);
        double y = Math.Max(Math.Max(node.Min.Y - p.Y, p.Y - node.Max.Y), 0);
        double z = Math.Max(Math.Max(node.Min.Z - p.Z, p.Z - node.Max.Z), 0);
        return x * x + y * y + z * z;
    }

    private static double Axis(Vec3 v, int axis) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;
    private static Vec3 Lower(Vec3 a, Vec3 b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));
    private static Vec3 Upper(Vec3 a, Vec3 b) => new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));
    private static Vec3 Abs(Vec3 a) => new(Math.Abs(a.X), Math.Abs(a.Y), Math.Abs(a.Z));
    private static double Max3(Vec3 a) => Math.Max(a.X, Math.Max(a.Y, a.Z));
}
