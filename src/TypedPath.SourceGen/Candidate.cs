using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace TypedPath.SourceGen;

internal sealed class Candidate : IEquatable<Candidate>
{
    private Candidate(
        string className,
        string identity,
        string typeIdentifier,
        string accessibilityKeyword,
        string namespaceName,
        string attributePath,
        bool originalFilename,
        bool isPartial,
        bool isGeneric,
        string? unsupportedReason,
        bool hasWrap,
        bool malformedWrap,
        bool implementsTypedPath,
        string[] reservedMemberNames,
        LocationInfo location)
    {
        ClassName = className;
        Identity = identity;
        TypeIdentifier = typeIdentifier;
        AccessibilityKeyword = accessibilityKeyword;
        NamespaceName = namespaceName;
        AttributePath = attributePath;
        OriginalFilename = originalFilename;
        IsPartial = isPartial;
        IsGeneric = isGeneric;
        UnsupportedReason = unsupportedReason;
        HasWrap = hasWrap;
        MalformedWrap = malformedWrap;
        ImplementsTypedPath = implementsTypedPath;
        ReservedMemberNames = reservedMemberNames;
        Location = location;
    }

    public string ClassName { get; }

    /// <summary>
    /// Fully qualified identity, including containing types, arity and (for file-local types)
    /// the declaring file. Used to keep distinct symbols apart when deduplicating candidates.
    /// </summary>
    public string Identity { get; }

    /// <summary>Class name escaped for emission, so a class named <c>@class</c> works.</summary>
    public string TypeIdentifier { get; }

    /// <summary>Accessibility of the user's declaration, so the generated part matches it.</summary>
    public string AccessibilityKeyword { get; }

    public string NamespaceName { get; }

    public string AttributePath { get; }

    public bool OriginalFilename { get; }

    public bool IsPartial { get; }

    public bool IsGeneric { get; }

    /// <summary>Set when the declaration shape cannot be supported; reported as TP009.</summary>
    public string? UnsupportedReason { get; }

    /// <summary>A usable 'public static string Wrap(string)' was found on the class or a base class.</summary>
    public bool HasWrap { get; }

    /// <summary>The class itself declares a Wrap member that cannot be used by the generator.</summary>
    public bool MalformedWrap { get; }

    public bool ImplementsTypedPath { get; }

    /// <summary>Member names declared by the user, which generated members must not collide with.</summary>
    public string[] ReservedMemberNames { get; }

    public LocationInfo Location { get; }

    public static Candidate? Create(GeneratorAttributeSyntaxContext context)
    {
        if (context.TargetSymbol is not INamedTypeSymbol symbol ||
            context.TargetNode is not TypeDeclarationSyntax declaration)
        {
            return null;
        }

        var attribute = context.Attributes.FirstOrDefault();
        if (attribute is null)
        {
            return null;
        }

        var attributePath = attribute.ConstructorArguments.Length > 0
            ? attribute.ConstructorArguments[0].Value as string
            : null;

        if (string.IsNullOrWhiteSpace(attributePath))
        {
            attributePath = symbol.Name;
        }

        var originalFilename = attribute.ConstructorArguments.Length > 1 &&
                               attribute.ConstructorArguments[1].Value is true;

        var compilation = context.SemanticModel.Compilation;
        var (hasWrap, malformedWrap) = FindWrap(symbol, compilation);
        var reservedMemberNames = CollectReservedMemberNames(symbol, compilation);

        return new Candidate(
            className: symbol.Name,
            identity: BuildIdentity(symbol),
            typeIdentifier: EscapeIdentifier(symbol.Name),
            accessibilityKeyword: symbol.DeclaredAccessibility == Accessibility.Internal ? "internal" : "public",
            namespaceName: symbol.ContainingNamespace.IsGlobalNamespace
                ? string.Empty
                : symbol.ContainingNamespace.ToDisplayString(),
            attributePath: attributePath!,
            originalFilename: originalFilename,
            isPartial: HasPartialModifier(declaration),
            isGeneric: symbol.TypeParameters.Length > 0,
            unsupportedReason: GetUnsupportedReason(declaration),
            hasWrap: hasWrap,
            malformedWrap: malformedWrap,
            implementsTypedPath: symbol.AllInterfaces.Any(i => i.ToDisplayString() == "TypedPath.ITypedPath"),
            reservedMemberNames: reservedMemberNames,
            location: LocationInfo.From(declaration.Identifier.GetLocation()));
    }

    private static string? GetUnsupportedReason(TypeDeclarationSyntax declaration)
    {
        if (declaration is RecordDeclarationSyntax)
        {
            return "records are not supported";
        }

        if (declaration is not ClassDeclarationSyntax)
        {
            return "only classes are supported";
        }

        if (declaration.Parent is TypeDeclarationSyntax)
        {
            return "nested classes are not supported";
        }

        if (declaration.Modifiers.Any(SyntaxKind.FileKeyword))
        {
            return "file-local classes are not supported";
        }

        return null;
    }

    private static string EscapeIdentifier(string name) =>
        SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ? "@" + name : name;

    /// <summary>
    /// Resolves the Wrap method the generated code would bind: a Wrap declared on the class itself
    /// always wins (even when invalid), otherwise an accessible inherited implementation is used.
    /// </summary>
    private static (bool HasWrap, bool Malformed) FindWrap(INamedTypeSymbol symbol, Compilation compilation)
    {
        var declared = symbol.GetMembers("Wrap");
        if (declared.Length > 0)
        {
            var methods = declared.OfType<IMethodSymbol>().ToList();
            if (methods.Count == 0)
            {
                // A field/property/delegate named Wrap hides inherited methods; the generated
                // code must not call Wrap, and this is not a Wrap signature mistake.
                return (false, false);
            }

            var valid = methods.Any(method => HasWrapSignature(method) && compilation.IsSymbolAccessibleWithin(method, symbol));
            return (valid, !valid);
        }

        for (var current = symbol.BaseType; current is not null; current = current.BaseType)
        {
            // C# skips inaccessible members during lookup, so a private Wrap in a nearer type
            // does not hide an accessible one further up the chain.
            var accessible = current.GetMembers("Wrap")
                .OfType<IMethodSymbol>()
                .Where(method => compilation.IsSymbolAccessibleWithin(method, symbol))
                .ToList();

            if (accessible.Count == 0)
            {
                continue;
            }

            return (accessible.Any(HasWrapSignature), false);
        }

        return (false, false);
    }

    /// <summary>
    /// Names that generated members must not use: members declared by the class itself plus
    /// accessible inherited members, which would otherwise be hidden (CS0108/CS0114).
    /// <see cref="object"/>'s members are handled by the generator for every level.
    /// </summary>
    private static string[] CollectReservedMemberNames(INamedTypeSymbol symbol, Compilation compilation)
    {
        var names = new List<string>();

        for (var current = symbol;
             current is not null && current.SpecialType != SpecialType.System_Object;
             current = current.BaseType)
        {
            foreach (var member in current.GetMembers())
            {
                if (member.Name.Length == 0 ||
                    member.Name[0] == '.' ||
                    !compilation.IsSymbolAccessibleWithin(member, symbol))
                {
                    continue;
                }

                names.Add(member.Name);
            }
        }

        return names
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
    }

    private static bool HasWrapSignature(IMethodSymbol method) =>
        method.IsStatic &&
        !method.IsGenericMethod &&
        method.ReturnType.SpecialType == SpecialType.System_String &&
        method.Parameters.Length == 1 &&
        method.Parameters[0].RefKind == RefKind.None &&
        method.Parameters[0].Type.SpecialType == SpecialType.System_String;

    private static string BuildIdentity(INamedTypeSymbol symbol)
    {
        var identity = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

        if (symbol.IsFileLocal)
        {
            identity += "@" + (symbol.Locations.FirstOrDefault()?.SourceTree?.FilePath ?? string.Empty);
        }

        return identity;
    }

    private static bool HasPartialModifier(TypeDeclarationSyntax declaration) =>
        declaration.Modifiers.Any(SyntaxKind.PartialKeyword);

    public bool Equals(Candidate? other)
    {
        if (other is null)
        {
            return false;
        }

        return ClassName == other.ClassName &&
               Identity == other.Identity &&
               TypeIdentifier == other.TypeIdentifier &&
               AccessibilityKeyword == other.AccessibilityKeyword &&
               NamespaceName == other.NamespaceName &&
               AttributePath == other.AttributePath &&
               OriginalFilename == other.OriginalFilename &&
               IsPartial == other.IsPartial &&
               IsGeneric == other.IsGeneric &&
               UnsupportedReason == other.UnsupportedReason &&
               HasWrap == other.HasWrap &&
               MalformedWrap == other.MalformedWrap &&
               ImplementsTypedPath == other.ImplementsTypedPath &&
               ReservedMemberNames.SequenceEqual(other.ReservedMemberNames, StringComparer.Ordinal) &&
               Location.Equals(other.Location);
    }

    public override bool Equals(object? obj) => Equals(obj as Candidate);

    public override int GetHashCode()
    {
        unchecked
        {
            var hash = 17;
            hash = (hash * 31) + ClassName.GetHashCode();
            hash = (hash * 31) + Identity.GetHashCode();
            hash = (hash * 31) + TypeIdentifier.GetHashCode();
            hash = (hash * 31) + AccessibilityKeyword.GetHashCode();
            hash = (hash * 31) + NamespaceName.GetHashCode();
            hash = (hash * 31) + AttributePath.GetHashCode();
            hash = (hash * 31) + OriginalFilename.GetHashCode();
            hash = (hash * 31) + IsPartial.GetHashCode();
            hash = (hash * 31) + IsGeneric.GetHashCode();
            hash = (hash * 31) + (UnsupportedReason?.GetHashCode() ?? 0);
            hash = (hash * 31) + HasWrap.GetHashCode();
            hash = (hash * 31) + MalformedWrap.GetHashCode();
            hash = (hash * 31) + ImplementsTypedPath.GetHashCode();
            hash = (hash * 31) + ReservedMemberNames.Length;
            hash = (hash * 31) + Location.GetHashCode();
            return hash;
        }
    }
}

/// <summary>
/// Value-equatable snapshot of a source location, so the incremental pipeline can cache
/// candidates without retaining symbols or syntax trees.
/// </summary>
internal readonly struct LocationInfo : IEquatable<LocationInfo>
{
    private readonly string? _filePath;
    private readonly int _start;
    private readonly int _length;
    private readonly int _startLine;
    private readonly int _startCharacter;
    private readonly int _endLine;
    private readonly int _endCharacter;

    private LocationInfo(
        string filePath,
        int start,
        int length,
        int startLine,
        int startCharacter,
        int endLine,
        int endCharacter)
    {
        _filePath = filePath;
        _start = start;
        _length = length;
        _startLine = startLine;
        _startCharacter = startCharacter;
        _endLine = endLine;
        _endCharacter = endCharacter;
    }

    public static LocationInfo From(Location? location)
    {
        if (location?.SourceTree is null || string.IsNullOrEmpty(location.SourceTree.FilePath))
        {
            return default;
        }

        var lineSpan = location.GetLineSpan();

        return new LocationInfo(
            location.SourceTree.FilePath,
            location.SourceSpan.Start,
            location.SourceSpan.Length,
            lineSpan.StartLinePosition.Line,
            lineSpan.StartLinePosition.Character,
            lineSpan.EndLinePosition.Line,
            lineSpan.EndLinePosition.Character);
    }

    public Location ToLocation() =>
        _filePath is null
            ? Location.None
            : Location.Create(
                _filePath,
                new TextSpan(_start, _length),
                new LinePositionSpan(
                    new LinePosition(_startLine, _startCharacter),
                    new LinePosition(_endLine, _endCharacter)));

    public bool Equals(LocationInfo other) =>
        _filePath == other._filePath &&
        _start == other._start &&
        _length == other._length &&
        _startLine == other._startLine &&
        _startCharacter == other._startCharacter &&
        _endLine == other._endLine &&
        _endCharacter == other._endCharacter;

    public override bool Equals(object? obj) => obj is LocationInfo other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            var hash = 17;
            hash = (hash * 31) + (_filePath?.GetHashCode() ?? 0);
            hash = (hash * 31) + _start;
            hash = (hash * 31) + _length;
            hash = (hash * 31) + _startLine;
            hash = (hash * 31) + _startCharacter;
            hash = (hash * 31) + _endLine;
            hash = (hash * 31) + _endCharacter;
            return hash;
        }
    }
}
