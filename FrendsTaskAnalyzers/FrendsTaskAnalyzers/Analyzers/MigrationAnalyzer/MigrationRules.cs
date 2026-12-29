using Microsoft.CodeAnalysis;

namespace FrendsTaskAnalyzers.Analyzers.MigrationAnalyzer;

public static class MigrationRules
{
    private const string Category = "Migration";

    public static readonly DiagnosticDescriptor MigrationMissing =
        new("FT0022",
            "Missing migration.json",
            "Task project must include migration.json as <Content Include=\"migration.json\" Pack=\"true\" PackagePath=\"/\" />",
            Category,
            DiagnosticSeverity.Error, true,
            customTags: [WellKnownDiagnosticTags.CompilationEnd]);

    public static readonly DiagnosticDescriptor MigrationInvalid =
        new("FT0023",
            "Invalid migration.json",
            "migration.json is invalid: {0}",
            Category,
            DiagnosticSeverity.Error, true,
            customTags: [WellKnownDiagnosticTags.CompilationEnd]);

    public static readonly DiagnosticDescriptor BreakingChangeMigrationMissing =
        new("FT0024",
            "Missing migration for breaking change",
            "Task version '{0}' is a breaking change, but migration.json has no migration with version '{0}' for task '{1}'",
            Category,
            DiagnosticSeverity.Error, true,
            customTags: [WellKnownDiagnosticTags.CompilationEnd]);
}
