using System.Reflection;
using System.Text.RegularExpressions;
using Anatomy.Bodies;
using Anatomy.Contracts;
using Anatomy.Engine;
using Anatomy.Geometry;

/// O motor precisa continuar reutilizável fora deste projeto.
public sealed class ArchitectureTests
{
    private static readonly Assembly[] Engine = [typeof(Vec3).Assembly, typeof(Bvh).Assembly, typeof(CbbeRegions).Assembly, typeof(AnatomyAnalyzer).Assembly];

    public void EngineOnlyDependsOnItselfAndTheRuntime()
    {
        foreach (var assembly in Engine)
            foreach (var reference in assembly.GetReferencedAssemblies())
                Check.True(reference.Name!.StartsWith("System") || reference.Name.StartsWith("Anatomy."), $"{assembly.GetName().Name} depende de {reference.Name}");
    }

    public void EngineHasNoGameOrKeywordVocabulary()
    {
        var forbidden = new Regex("sakr|robco|keyword|formid|esp$|thong|bikini|skimpy", RegexOptions.IgnoreCase);
        foreach (var type in Engine.SelectMany(a => a.GetExportedTypes()))
            foreach (string name in type.GetMembers().Select(m => m.Name).Append(type.Name))
                Check.True(!forbidden.IsMatch(name), $"vocabulário de aplicação no motor: {type.Name}.{name}");
    }
}
