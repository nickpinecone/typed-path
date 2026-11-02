using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Microsoft.CodeAnalysis.Text;

namespace TypedPath.SourceGen.Tests;

internal static class GeneratorTest
{
    /// <summary>Project directory reported to the generator through the analyzer config.</summary>
    public const string ProjectDirectory = "/repo/project";

    private static readonly string GeneratedPathPrefix = Path.Combine(
        typeof(PathGenerator).Assembly.GetName().Name!,
        typeof(PathGenerator).FullName!);

    /// <summary>
    /// Path the test framework assigns to a generated document:
    /// <c>{assembly}/{generator type}/{hint name}</c>.
    /// </summary>
    public static string GeneratedFilePath(string hintName) => Path.Combine(GeneratedPathPrefix, hintName);

    /// <summary>
    /// Creates a <see cref="CSharpSourceGeneratorTest{TSourceGenerator,TVerifier}"/> that already
    /// expects the two post-initialization sources every run produces and reports
    /// <see cref="ProjectDirectory"/> to the generator.
    /// </summary>
    public static CSharpSourceGeneratorTest<PathGenerator, DefaultVerifier> Create(
        string source,
        params (string Path, string Content)[] additionalFiles) =>
        Create(source, ProjectDirectory, additionalFiles);

    public static CSharpSourceGeneratorTest<PathGenerator, DefaultVerifier> Create(
        string source,
        string? projectDirectory,
        params (string Path, string Content)[] additionalFiles)
    {
        var test = new CSharpSourceGeneratorTest<PathGenerator, DefaultVerifier>
        {
            TestCode = source,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };

        test.TestState.GeneratedSources.Add((GeneratedFilePath("TypedPathAttribute.g.cs"), SourceText.From(Expected.Attribute.Replace("\r\n", "\n"), Encoding.UTF8)));
        test.TestState.GeneratedSources.Add((GeneratedFilePath("TypedPathInterface.g.cs"), SourceText.From(Expected.Interface.Replace("\r\n", "\n"), Encoding.UTF8)));

        // The compiler normalizes AdditionalFiles to absolute paths; mirror that here.
        if (projectDirectory is not null)
        {
            test.TestState.AnalyzerConfigFiles.Add((
                "/.globalconfig",
                $"is_global = true{Environment.NewLine}build_property.ProjectDir = {projectDirectory}"));
        }

        foreach (var file in additionalFiles)
        {
            test.TestState.AdditionalFiles.Add((ToAbsolutePath(file.Path, projectDirectory), file.Content));
        }

        return test;
    }

    /// <summary>
    /// Same as <see cref="Create(string, ValueTuple{string, string}[])"/> but compiles against
    /// netstandard2.0 reference assemblies, guarding that the generated code stays usable on the
    /// oldest supported target framework.
    /// </summary>
    public static CSharpSourceGeneratorTest<PathGenerator, DefaultVerifier> CreateForNetStandard20(
        string source,
        params (string Path, string Content)[] additionalFiles)
    {
        var test = Create(source, additionalFiles);
        test.ReferenceAssemblies = ReferenceAssemblies.NetStandard.NetStandard20;
        return test;
    }

    public static void ExpectClass(
        this CSharpSourceGeneratorTest<PathGenerator, DefaultVerifier> test,
        string hintName,
        string content)
    {
        test.TestState.GeneratedSources.Add((GeneratedFilePath(hintName), SourceText.From(content.Replace("\r\n", "\n"), Encoding.UTF8)));
    }

    /// <summary>Mirrors the generator's stable hint-name hash so tests can assert it.</summary>
    public static string StableHintHash(string identity)
    {
        var hash = 2166136261u;

        foreach (var character in identity)
        {
            hash ^= character;
            hash *= 16777619u;
        }

        return hash.ToString("x8", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Builds an expected diagnostic positioned at the class identifier in
    /// <paramref name="source"/>.
    /// </summary>
    public static DiagnosticResult Diagnostic(
        string id,
        DiagnosticSeverity severity,
        string source,
        string className = "Assets",
        string keyword = "class")
    {
        var index = source.IndexOf(keyword + " " + className, StringComparison.Ordinal) + keyword.Length + 1;
        return At(id, severity, source, index, className.Length);
    }

    private static DiagnosticResult At(string id, DiagnosticSeverity severity, string source, int index, int length)
    {
        var line = source.Take(index).Count(character => character == '\n') + 1;
        var lineStart = source.LastIndexOf('\n', Math.Max(index - 1, 0)) + 1;
        var column = index - lineStart + 1;

        return new DiagnosticResult(id, severity)
            .WithSpan("/0/Test0.cs", line, column, line, column + length);
    }

    private static string ToAbsolutePath(string path, string? projectDirectory)
    {
        if (projectDirectory is null ||
            path.StartsWith('/') ||
            (path.Length > 1 && path[1] == ':'))
        {
            return path;
        }

        return projectDirectory + "/" + path;
    }
}

internal static class Expected
{
    public static string Attribute => $$"""
        // <auto-generated />
        #pragma warning disable CS1591
        namespace TypedPath
        {
            [global::System.CodeDom.Compiler.GeneratedCode("TypedPath", "{{GeneratorInfo.Version}}")]
            [global::System.AttributeUsage(global::System.AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
            public sealed class TypedPathAttribute : global::System.Attribute
            {
                public string Path { get; }

                public bool OriginalFilename { get; }

                public TypedPathAttribute(string path, bool originalFilename = false)
                {
                    Path = path;
                    OriginalFilename = originalFilename;
                }
            }
        }

        """;

    public static string Interface => $$"""
        // <auto-generated />
        #pragma warning disable CS1591
        namespace TypedPath
        {
            [global::System.CodeDom.Compiler.GeneratedCode("TypedPath", "{{GeneratorInfo.Version}}")]
            public interface ITypedPath
            {
            }
        }

        """;
}
