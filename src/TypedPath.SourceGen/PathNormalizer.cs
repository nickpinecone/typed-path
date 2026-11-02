using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace TypedPath.SourceGen;

internal static class PathNormalizer
{
    /// <summary>
    /// Paths are compared case-sensitively on Unix-like systems, where <c>/repo/app</c> and
    /// <c>/repo/App</c> are different directories.
    /// </summary>
    private static readonly bool IsWindows = Path.DirectorySeparatorChar == '\\';

    /// <summary>Windows and macOS volumes are case-insensitive by default; Linux is not.</summary>
    private static readonly bool IsCaseInsensitive =
        IsWindows || RuntimeInformation.IsOSPlatform(OSPlatform.OSX);

    /// <summary>Comparison used for path identity.</summary>
    public static readonly StringComparison PathComparison =
        IsCaseInsensitive ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Comparer form of <see cref="PathComparison"/>.</summary>
    public static readonly StringComparer PathComparer =
        IsCaseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>
    /// Normalizes separators for compiler-supplied paths. On Unix a backslash is a legal file-name
    /// character, so it is only rewritten on Windows.
    /// </summary>
    public static string ToSlashes(string path) => IsWindows ? path.Replace('\\', '/') : path;

    /// <summary>
    /// Normalizes a user-supplied attribute path: either separator is accepted, duplicate
    /// separators / <c>.</c> / <c>..</c> are resolved, and surrounding whitespace is trimmed.
    /// </summary>
    public static string NormalizeAttributePath(string path) => Normalize(path.Replace('\\', '/').Trim());

    /// <summary>
    /// Locates <paramref name="attributePath"/> inside <paramref name="filePath"/> and splits the
    /// file path there.
    /// <para>
    /// When <paramref name="projectDirectory"/> is available (the normal case in MSBuild builds),
    /// the file must live inside the project and the emitted value is project-relative. Otherwise
    /// the path is matched heuristically, which is only used by hosts that do not expose
    /// <c>build_property.ProjectDir</c>.
    /// </para>
    /// </summary>
    /// <param name="relativePath">Project-relative path starting at the attribute segment.</param>
    /// <param name="segments">Path segments below the attribute segment.</param>
    public static bool TryGetPath(
        string filePath,
        string attributePath,
        string? projectDirectory,
        out string relativePath,
        out string[] segments)
    {
        relativePath = string.Empty;
        segments = Array.Empty<string>();

        var file = Normalize(ToSlashes(filePath));
        var prefix = NormalizeAttributePath(attributePath);
        if (prefix.Length == 0)
        {
            return false;
        }

        if (projectDirectory is { } directory && !string.IsNullOrWhiteSpace(directory))
        {
            var project = Normalize(ToSlashes(directory.Trim()));
            if (project.Length > 0)
            {
                return TryGetProjectRelativePath(file, prefix, project, out relativePath, out segments);
            }
        }

        return TryGetHeuristicPath(file, prefix, out relativePath, out segments);
    }

    private static string Normalize(string path)
    {
        var stack = new List<string>();

        foreach (var segment in path.Split('/'))
        {
            if (segment.Length == 0 || segment == ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (stack.Count == 0)
                {
                    return string.Empty;
                }

                stack.RemoveAt(stack.Count - 1);
                continue;
            }

            stack.Add(segment);
        }

        return string.Join("/", stack);
    }

    private static bool TryGetProjectRelativePath(
        string file,
        string prefix,
        string project,
        out string relativePath,
        out string[] segments)
    {
        relativePath = string.Empty;
        segments = Array.Empty<string>();

        // A file outside the project cannot be expressed project-relative.
        if (!file.StartsWith(project + "/", PathComparison))
        {
            return false;
        }

        var projectRelative = file.Substring(project.Length + 1);
        if (!projectRelative.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var rest = projectRelative.Substring(prefix.Length + 1);
        if (rest.Length == 0)
        {
            return false;
        }

        relativePath = projectRelative;
        segments = rest.Split('/');
        return true;
    }

    private static bool TryGetHeuristicPath(
        string file,
        string prefix,
        out string relativePath,
        out string[] segments)
    {
        relativePath = string.Empty;
        segments = Array.Empty<string>();

        int restStart;

        if (file.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase))
        {
            relativePath = file;
            restStart = prefix.Length + 1;
        }
        else
        {
            var index = file.LastIndexOf("/" + prefix + "/", StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return false;
            }

            relativePath = file.Substring(index + 1);
            restStart = index + 1 + prefix.Length + 1;
        }

        if (restStart >= file.Length)
        {
            relativePath = string.Empty;
            return false;
        }

        segments = file.Substring(restStart).Split('/');
        return true;
    }
}
