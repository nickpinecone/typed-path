using System.Reflection;

namespace TypedPath.SourceGen;

internal static class GeneratorInfo
{
    public const string Name = "TypedPath";

    public static string Version { get; } = typeof(GeneratorInfo).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(attribute => attribute.Key == "TypedPath.Version")?.Value
        ?? "0.0.0";
}
