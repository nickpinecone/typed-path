using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace TypedPath.SourceGen;

[Generator]
public sealed class PathGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        context.RegisterPostInitializationOutput(static ctx =>
        {
            ctx.AddSource("TypedPathAttribute.g.cs", SourceText.From(SourceHelper.Attribute, Encoding.UTF8));
            ctx.AddSource("TypedPathInterface.g.cs", SourceText.From(SourceHelper.Interface, Encoding.UTF8));
        });

        var files = context.AdditionalTextsProvider
            .Select(static (file, _) => file.Path)
            .Collect();

        // The compiler passes absolute AdditionalFiles paths, so the project directory is the only
        // reliable way to produce project-relative values. It is forwarded by the packaged .props
        // file; hosts that do not expose it fall back to heuristic matching.
        var projectDirectory = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            options.GlobalOptions.TryGetValue("build_property.ProjectDir", out var directory) &&
            !string.IsNullOrWhiteSpace(directory)
                ? directory.Trim()
                : null);

        var candidates = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                "TypedPath.TypedPathAttribute",
                predicate: static (syntax, _) => syntax is TypeDeclarationSyntax,
                transform: static (ctx, _) => Candidate.Create(ctx))
            .Where(static candidate => candidate is not null)
            .Select(static (candidate, _) => candidate!);

        // Collect so duplicate declarations of the same class (for example [TypedPath] on two
        // partial parts) cannot produce the same hint name twice and abort every source output.
        context.RegisterSourceOutput(
            candidates.Collect().Combine(files).Combine(projectDirectory),
            static (ctx, input) =>
            {
                var (candidates, files) = input.Left;
                var projectDirectory = input.Right;

                var distinct = candidates
                    .GroupBy(static candidate => candidate.Identity, StringComparer.Ordinal)
                    .Select(static group => group.First())
                    .ToList();

                var hintNames = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var candidate in distinct)
                {
                    hintNames[candidate.Identity] = HintName(candidate);
                }

                // Roslyn compares hint names case-insensitively. Colliding names get a stable
                // suffix, otherwise AddSource throws and every generated source is lost. Only
                // candidates that actually emit a source take part.
                var emittable = new HashSet<string>(
                    distinct.Where(static candidate => candidate.UnsupportedReason is null && candidate.IsPartial && !candidate.IsGeneric)
                        .Select(static candidate => candidate.Identity),
                    StringComparer.Ordinal);

                var suffixed = new HashSet<string>(StringComparer.Ordinal);
                foreach (var group in hintNames
                             .Where(pair => emittable.Contains(pair.Key))
                             .GroupBy(static pair => pair.Value, StringComparer.OrdinalIgnoreCase)
                             .Where(static group => group.Count() > 1))
                {
                    foreach (var pair in group.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Skip(1))
                    {
                        suffixed.Add(pair.Key);
                    }
                }

                foreach (var candidate in distinct)
                {
                    var hintName = hintNames[candidate.Identity];
                    if (suffixed.Contains(candidate.Identity))
                    {
                        hintName = AppendHash(hintName, candidate.Identity);
                    }

                    Execute(candidate, files, projectDirectory, hintName, ctx);
                }
            });
    }

    private static void Execute(
        Candidate candidate,
        ImmutableArray<string> files,
        string? projectDirectory,
        string hintName,
        SourceProductionContext context)
    {
        var location = candidate.Location.ToLocation();

        if (candidate.UnsupportedReason is { } reason)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Diagnostics.UnsupportedDeclaration,
                location,
                candidate.ClassName,
                reason));
            return;
        }

        if (!candidate.IsPartial)
        {
            context.ReportDiagnostic(Diagnostic.Create(Diagnostics.NotPartial, location, candidate.ClassName));
            return;
        }

        if (candidate.IsGeneric)
        {
            context.ReportDiagnostic(Diagnostic.Create(Diagnostics.GenericClass, location, candidate.ClassName));
            return;
        }

        if (candidate.MalformedWrap)
        {
            context.ReportDiagnostic(Diagnostic.Create(Diagnostics.InvalidWrap, location, candidate.ClassName));
        }
        else if (!candidate.HasWrap && candidate.ImplementsTypedPath)
        {
            context.ReportDiagnostic(Diagnostic.Create(Diagnostics.MissingWrap, location, candidate.ClassName));
        }

        if (files.IsDefaultOrEmpty)
        {
            context.ReportDiagnostic(Diagnostic.Create(Diagnostics.NoAdditionalFiles, location, candidate.ClassName));
            return;
        }

        var entries = new List<PathEntry>();
        var seen = new HashSet<string>(PathNormalizer.PathComparer);

        foreach (var file in files)
        {
            if (!PathNormalizer.TryGetPath(file, candidate.AttributePath, projectDirectory, out var relativePath, out var segments) ||
                !seen.Add(relativePath))
            {
                continue;
            }

            entries.Add(new PathEntry(relativePath, segments));
        }

        if (entries.Count == 0)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Diagnostics.PathNotFound,
                location,
                candidate.AttributePath,
                candidate.ClassName));
            return;
        }

        var root = MemberTree.Build(
            candidate.ClassName,
            entries,
            candidate.OriginalFilename,
            candidate.HasWrap,
            candidate.ReservedMemberNames,
            location,
            context.ReportDiagnostic);

        context.AddSource(
            hintName,
            SourceText.From(SourceHelper.GenerateTyped(candidate, root), Encoding.UTF8));
    }

    private static string HintName(Candidate candidate)
    {
        var name = string.IsNullOrEmpty(candidate.NamespaceName)
            ? $"TypedPath.{candidate.ClassName}"
            : $"TypedPath.{candidate.NamespaceName}.{candidate.ClassName}";

        return SanitizeHintPart(name) + ".g.cs";
    }

    private static string AppendHash(string hintName, string identity)
    {
        const string suffix = ".g.cs";
        var stem = hintName.EndsWith(suffix, StringComparison.Ordinal)
            ? hintName.Substring(0, hintName.Length - suffix.Length)
            : hintName;

        return stem + "." + StableHash(identity) + suffix;
    }

    /// <summary>Deterministic FNV-1a hash; stable across processes, unlike string.GetHashCode.</summary>
    private static string StableHash(string value)
    {
        var hash = 2166136261u;

        foreach (var character in value)
        {
            hash ^= character;
            hash *= 16777619u;
        }

        return hash.ToString("x8", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Encodes every character that is not valid in a hint name as <c>_uXXXX_</c>. The encoding
    /// is injective (underscores are encoded too), so two different classes can never produce the
    /// same hint name — a collision would make AddSource throw and lose every generated source.
    /// </summary>
    private static string SanitizeHintPart(string value)
    {
        var builder = new StringBuilder(value.Length);

        foreach (var character in value)
        {
            if (character is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '.' or '-')
            {
                builder.Append(character);
            }
            else
            {
                builder.Append("_u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture)).Append('_');
            }
        }

        return builder.ToString();
    }
}
