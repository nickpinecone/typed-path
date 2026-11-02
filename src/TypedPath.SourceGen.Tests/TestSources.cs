namespace TypedPath.SourceGen.Tests;

internal static class TestSources
{
    /// <summary>A partial class with a valid Wrap implementation.</summary>
    public static string WithWrap(string attribute, string className = "Assets") => $$"""
        using TypedPath;

        namespace TestNs;

        [TypedPath({{attribute}})]
        public partial class {{className}}
        {
            public static string Wrap(string path) => path;
        }
        """;

    /// <summary>A partial class with no Wrap and no ITypedPath: literals must be emitted.</summary>
    public static string WithoutWrap(string attribute, string className = "Assets") => $$"""
        using TypedPath;

        namespace TestNs;

        [TypedPath({{attribute}})]
        public partial class {{className}}
        {
        }
        """;
}
