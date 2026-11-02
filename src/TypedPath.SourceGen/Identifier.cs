using System.Text;
using Microsoft.CodeAnalysis.CSharp;

namespace TypedPath.SourceGen;

internal static class Identifier
{
    /// <summary>
    /// True when <paramref name="raw"/> can be used verbatim as a C# identifier.
    /// </summary>
    public static bool IsUsable(string raw) =>
        raw.Length > 0 &&
        SyntaxFacts.IsValidIdentifier(raw) &&
        SyntaxFacts.GetKeywordKind(raw) == SyntaxKind.None;

    /// <summary>
    /// Folder names are PascalCased so the generated API is consistent with file names
    /// (<c>Assets/subfolder/logo.svg</c> → <c>Assets.SubFolder.Logo</c>).
    /// </summary>
    public static string ForType(string raw) => Pascalize(raw);

    /// <summary>
    /// Field names are PascalCased unless <paramref name="originalFilename"/> keeps the raw name.
    /// </summary>
    public static string ForField(string raw, bool originalFilename) =>
        originalFilename && IsUsable(raw) ? raw : Pascalize(raw);

    private static string Pascalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        var boundary = true;

        for (var index = 0; index < text.Length; ++index)
        {
            var c = text[index];

            if (char.IsLetterOrDigit(c))
            {
                if (boundary)
                {
                    builder.Append(char.ToUpperInvariant(c));
                    boundary = false;
                }
                else
                {
                    builder.Append(index >= text.Length - 1 || !char.IsUpper(c) || !char.IsLower(text[index + 1])
                        ? char.ToLowerInvariant(c)
                        : c);
                }
            }
            else
            {
                boundary = true;
            }

            if (index < text.Length - 1 && char.IsLower(text[index]) && char.IsUpper(text[index + 1]))
            {
                boundary = true;
            }
        }

        if (builder.Length == 0)
        {
            return "_";
        }

        if (char.IsDigit(builder[0]))
        {
            builder.Insert(0, '_');
        }

        return builder.ToString();
    }
}
