using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TypedPath.SourceGen;

internal sealed class PathEntry
{
    public PathEntry(string relativePath, string[] segments)
    {
        RelativePath = relativePath;
        Segments = segments;
    }

    /// <summary>Project-relative path starting at the attribute segment, with forward slashes.</summary>
    public string RelativePath { get; }

    /// <summary>Path segments below the attribute segment.</summary>
    public string[] Segments { get; }
}

internal sealed class MemberNode
{
    public MemberNode(string name) => Name = name;

    public string Name { get; }

    public bool IsRoot { get; set; }

    /// <summary>Set for files; null for folders.</summary>
    public string? Value { get; set; }

    public SortedDictionary<string, MemberNode> Children { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Maps a requested (sanitized) folder name to the node that represents it, so a folder
    /// that had to be renamed is still reached by the next file below it.
    /// </summary>
    public Dictionary<string, MemberNode> Aliases { get; } = new(StringComparer.Ordinal);

    /// <summary>Raw names already reported as sanitized, so TP006 is not repeated per file.</summary>
    public HashSet<string> ReportedNames { get; } = new(StringComparer.Ordinal);
}

internal static class MemberTree
{
    /// <summary>
    /// Members every class inherits from <see cref="object"/>. Emitting a member with one of
    /// these names hides the inherited member (CS0108), which is an error under
    /// TreatWarningsAsErrors, so they are renamed like any other collision.
    /// </summary>
    private static readonly HashSet<string> ObjectMemberNames = new(StringComparer.Ordinal)
    {
        "Equals",
        "Finalize",
        "GetHashCode",
        "GetType",
        "MemberwiseClone",
        "ReferenceEquals",
        "ToString",
    };

    public static MemberNode Build(
        string rootName,
        IReadOnlyList<PathEntry> entries,
        bool originalFilename,
        bool useWrap,
        IReadOnlyCollection<string> reservedMemberNames,
        Location location,
        Action<Diagnostic> report)
    {
        var root = new MemberNode(rootName) { IsRoot = true };
        var reserved = new HashSet<string>(reservedMemberNames, StringComparer.Ordinal);

        // Deepest paths first, so a folder is always registered before a same-named file.
        var ordered = entries
            .OrderByDescending(entry => entry.Segments.Length)
            .ThenBy(entry => entry.RelativePath, StringComparer.Ordinal);

        foreach (var entry in ordered)
        {
            var parent = root;

            for (var index = 0; index < entry.Segments.Length; index++)
            {
                var segment = entry.Segments[index];
                var isLeaf = index == entry.Segments.Length - 1;
                var rawName = isLeaf ? FileStem(segment) : segment;
                var desired = isLeaf
                    ? Identifier.ForField(rawName, originalFilename)
                    : Identifier.ForType(rawName);

                if (!Identifier.IsUsable(rawName) &&
                    desired != rawName &&
                    parent.ReportedNames.Add((isLeaf ? "file:" : "dir:") + rawName))
                {
                    report(Diagnostic.Create(Diagnostics.IdentifierSanitized, location, rawName, desired));
                }

                // A folder already represented by this name (possibly renamed) is reused, which
                // also merges folders whose names sanitize to the same identifier.
                if (!isLeaf && parent.Aliases.TryGetValue(desired, out var alias))
                {
                    parent = alias;
                    continue;
                }

                var final = desired;

                if (parent.Children.TryGetValue(desired, out var existing) &&
                    (isLeaf || existing.Value is not null))
                {
                    final = Rename(parent, desired, useWrap, reserved, location, report);
                }
                else if (existing is null && IsReserved(desired, parent, useWrap, reserved))
                {
                    final = Rename(parent, desired, useWrap, reserved, location, report);
                }
                else if (existing is not null)
                {
                    // A folder with the same generated name: merge into it.
                    parent = existing;
                    continue;
                }

                var node = new MemberNode(final);
                if (isLeaf)
                {
                    node.Value = entry.RelativePath;
                }

                parent.Children.Add(final, node);

                if (!isLeaf)
                {
                    parent.Aliases[desired] = node;
                }

                parent = node;
            }
        }

        return root;
    }

    /// <summary>
    /// Names that cannot be emitted: a member may not share the name of its enclosing type
    /// (CS0542), collide with the user's members or the Wrap method (CS0102), or hide an
    /// inherited object member (CS0108).
    /// </summary>
    private static bool IsReserved(
        string name,
        MemberNode parent,
        bool useWrap,
        HashSet<string> reservedMemberNames)
    {
        if (name == parent.Name)
        {
            return true;
        }

        if (useWrap && name == "Wrap")
        {
            return true;
        }

        if (ObjectMemberNames.Contains(name))
        {
            return true;
        }

        return parent.IsRoot && reservedMemberNames.Contains(name);
    }

    private static string Rename(
        MemberNode parent,
        string desired,
        bool useWrap,
        HashSet<string> reservedMemberNames,
        Location location,
        Action<Diagnostic> report)
    {
        var unique = MakeUnique(parent, desired, useWrap, reservedMemberNames);
        report(Diagnostic.Create(Diagnostics.MemberRenamed, location, desired, parent.Name, unique));
        return unique;
    }

    private static string MakeUnique(
        MemberNode parent,
        string desired,
        bool useWrap,
        HashSet<string> reservedMemberNames)
    {
        var suffix = 2;
        string candidate;

        do
        {
            candidate = desired + "_" + suffix;
            suffix++;
        }
        while (parent.Children.ContainsKey(candidate) ||
               IsReserved(candidate, parent, useWrap, reservedMemberNames));

        return candidate;
    }

    /// <summary>
    /// File stem without its extension. Dotfiles keep their leading dot
    /// (<c>.gitignore</c> becomes <c>Gitignore</c>, not <c>_</c>).
    /// </summary>
    private static string FileStem(string fileName)
    {
        var dot = fileName.LastIndexOf('.');
        return dot <= 0 ? fileName : fileName.Substring(0, dot);
    }

    public static void Render(StringBuilder builder, MemberNode node, int depth, bool useWrap)
    {
        var indent = Indent(depth);
        var declaration = useWrap ? "public static readonly string " : "public const string ";

        foreach (var child in node.Children.Values.Where(child => child.Value is not null))
        {
            builder.Append(indent)
                .Append(declaration)
                .Append(child.Name)
                .Append(" = ")
                .Append(useWrap ? "Wrap(" : string.Empty)
                .Append(SymbolDisplay.FormatLiteral(child.Value!, quote: true))
                .Append(useWrap ? ")" : string.Empty)
                .Append(";\n");
        }

        foreach (var child in node.Children.Values.Where(child => child.Value is null))
        {
            builder.Append(indent).Append("public static partial class ").Append(child.Name).Append('\n');
            builder.Append(indent).Append("{\n");
            Render(builder, child, depth + 1, useWrap);
            builder.Append(indent).Append("}\n");
        }
    }

    public static string Indent(int depth) => new(' ', depth * 4);
}
