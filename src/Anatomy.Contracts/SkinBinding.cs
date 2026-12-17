namespace Anatomy.Contracts;

/// <summary>Influência dos ossos: quatro por vértice, com índices na lista de nomes.</summary>
public sealed class SkinBinding
{
    public const int Influences = 4;
    public IReadOnlyList<string> Bones { get; }
    private readonly ushort[] _indices;
    private readonly float[] _weights;

    public SkinBinding(IReadOnlyList<string> bones, ushort[] indices, float[] weights)
    {
        if (indices.Length != weights.Length || indices.Length % Influences != 0)
            throw new ArgumentException("Cada vértice precisa de quatro índices e quatro pesos.");
        for (int i = 0; i < indices.Length; i++)
            if (indices[i] >= bones.Count || !float.IsFinite(weights[i]))
                throw new ArgumentException($"Influência inválida no vértice {i / Influences}.");
        (Bones, _indices, _weights) = (bones, indices, weights);
    }

    public int VertexCount => _indices.Length / Influences;

    /// <summary>Osso de maior peso. Em empate vale o primeiro.</summary>
    public string Dominant(int vertex)
    {
        int best = Influences * vertex;
        for (int i = best + 1; i < Influences * vertex + Influences; i++)
            if (_weights[i] > _weights[best]) best = i;
        return Bones[_indices[best]];
    }
}
