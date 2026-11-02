using Microsoft.CodeAnalysis;

namespace TypedPath.SourceGen;

public static class Diagnostics
{
    private const string Category = "TypedPath";
    private const string HelpLink = "https://github.com/nickpinecone/typed-path#diagnostics";

    public static readonly DiagnosticDescriptor NotPartial = new(
        id: "TP001",
        title: "TypedPath class must be partial",
        messageFormat: "Class '{0}' annotated with [TypedPath] must be declared 'partial'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The TypedPath generator adds members to the annotated class, which requires it to be partial.",
        helpLinkUri: HelpLink);

    public static readonly DiagnosticDescriptor InvalidWrap = new(
        id: "TP002",
        title: "TypedPath Wrap method has an invalid signature",
        messageFormat: "'{0}.Wrap' must be a static method that returns string and takes a single string parameter",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A Wrap method was found but it cannot be used by the generator. Declare it as 'static string Wrap(string path)' or remove it.",
        helpLinkUri: HelpLink);

    public static readonly DiagnosticDescriptor PathNotFound = new(
        id: "TP003",
        title: "TypedPath attribute path matched no files",
        messageFormat: "[TypedPath(\"{0}\")] on '{1}' matched no AdditionalFiles; no members were generated",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "The path passed to [TypedPath] must name a folder that contains at least one file registered as an AdditionalFile.",
        helpLinkUri: HelpLink);

    public static readonly DiagnosticDescriptor MemberRenamed = new(
        id: "TP004",
        title: "TypedPath member name was disambiguated",
        messageFormat: "Member name '{0}' collides in '{1}'; generated as '{2}'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Two files or folders would generate the same member name. Rename one of them to control the generated API.",
        helpLinkUri: HelpLink);

    public static readonly DiagnosticDescriptor NoAdditionalFiles = new(
        id: "TP005",
        title: "No AdditionalFiles were found",
        messageFormat: "No AdditionalFiles found; [TypedPath] on '{0}' generated nothing",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Add the target folder to the project as 'AdditionalFiles' so the generator can see the files.",
        helpLinkUri: HelpLink);

    public static readonly DiagnosticDescriptor IdentifierSanitized = new(
        id: "TP006",
        title: "TypedPath name is not a valid C# identifier",
        messageFormat: "'{0}' is not a valid identifier; generated as '{1}'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "Folder and file names must produce valid C# identifiers. Invalid characters are removed and a leading digit is prefixed with '_'.",
        helpLinkUri: HelpLink);

    public static readonly DiagnosticDescriptor MissingWrap = new(
        id: "TP007",
        title: "TypedPath class does not implement Wrap",
        messageFormat: "'{0}' implements ITypedPath but provides no accessible 'static string Wrap(string path)'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "ITypedPath marks a class as customised. Implement an accessible 'static string Wrap(string path)', or remove the interface and let the generator emit constants.",
        helpLinkUri: HelpLink);

    public static readonly DiagnosticDescriptor GenericClass = new(
        id: "TP008",
        title: "TypedPath class cannot be generic",
        messageFormat: "'{0}' is generic; [TypedPath] is only supported on non-generic classes",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Members generated for a generic class would live on a separate, non-generic type, so generic classes are rejected.",
        helpLinkUri: HelpLink);

    public static readonly DiagnosticDescriptor UnsupportedDeclaration = new(
        id: "TP009",
        title: "TypedPath declaration is not supported",
        messageFormat: "'{0}' cannot be used with [TypedPath]: {1}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Only top-level, non-generic, non-file-local classes are supported.",
        helpLinkUri: HelpLink);
}
