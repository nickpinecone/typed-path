; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
TP001 | TypedPath | Error | TypedPath class must be partial
TP002 | TypedPath | Error | TypedPath Wrap method has an invalid signature
TP003 | TypedPath | Warning | TypedPath attribute path matched no files
TP004 | TypedPath | Warning | TypedPath member name was disambiguated
TP005 | TypedPath | Warning | No AdditionalFiles were found
TP006 | TypedPath | Info | TypedPath name is not a valid C# identifier
TP007 | TypedPath | Error | TypedPath class does not implement Wrap
TP008 | TypedPath | Error | TypedPath class cannot be generic
TP009 | TypedPath | Error | TypedPath declaration is not supported
