using System.Reflection;

// Executor mínimo, sem pacotes: todo método público de classe terminada em "Tests" é um teste.
// Uso: dotnet run --project tests/Anatomy.Tests [filtro]
int passed = 0;
var failures = new List<string>();
foreach (var type in Assembly.GetExecutingAssembly().GetTypes().Where(t => t.Name.EndsWith("Tests")).OrderBy(t => t.Name))
    foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
    {
        string name = $"{type.Name}.{method.Name}";
        if (args.Length > 0 && !name.Contains(args[0], StringComparison.OrdinalIgnoreCase)) continue;
        try { method.Invoke(Activator.CreateInstance(type), null); passed++; }
        catch (TargetInvocationException e) { failures.Add($"FALHA {name}: {e.InnerException!.Message}"); }
    }
foreach (string failure in failures) Console.Error.WriteLine(failure);
Console.WriteLine($"{passed} testes passaram, {failures.Count} falharam");
return failures.Count == 0 && passed > 0 ? 0 : 1;

static class Check
{
    public static void True(bool condition, string message) { if (!condition) throw new Exception(message); }
    public static void Near(double expected, double? actual, double tolerance, string what) =>
        True(actual is { } value && Math.Abs(value - expected) <= tolerance, $"{what}: esperado {expected} ± {tolerance}, veio {actual?.ToString() ?? "nulo"}");
    public static void Equal<T>(T expected, T actual, string what) =>
        True(EqualityComparer<T>.Default.Equals(expected, actual), $"{what}: esperado {expected}, veio {actual}");
    public static void Throws<T>(Action action, string what) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception($"{what}: deveria lançar {typeof(T).Name}");
    }
}
