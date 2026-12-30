using FrendsTaskAnalyzers.Analyzers.MigrationAnalyzer;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace FrendsTaskAnalyzers.Tests.MigrationAnalyzer;

public static class TestCases
{
    private const string TaskMethod = "Party.Echo.Execute.Echo.Execute";
    private const string PatternMismatch = "The string value is not a match for the indicated regular expression";
    private const string NotAllowed = "All values fail against the false schema";

    public static TheoryData<TestCase> Data()
    {
        return
        [
            // Case 1: Valid migration.json, task version is not a breaking change
            Case(1, Helpers.CreateMigrationJson("1.0.0"), "1.1.0"),
            // Case 2: migration.json is not included in the project
            new TestCase
            {
                Aid = 2,
                MetadataJson = Helpers.CreateMetadataJson(TaskMethod),
                Code = Helpers.TaskCode,
                ExpectedDiagnostics = [new DiagnosticResult(MigrationRules.MigrationMissing)]
            },
            // Case 3: migration.json is included without Pack and PackagePath
            Packing(3, null, null, NotPacked()),
            // Case 4: migration.json is not a valid JSON
            Case(4, "[\n  {\n    \"Task\" \"Party.Echo.Execute\"\n  }\n]", null,
                Invalid(3, 12,
                    "'\"' is invalid after a property name. Expected a ':'. LineNumber: 2 | BytePositionInLine: 11.")),
            // Case 5: Root element is not an array
            Case(5, "{}", null,
                Invalid("Value is \"object\" but should be \"array\"")),
            // Case 6: Empty root array is allowed
            Case(6, "[]", null),
            // Case 7: Missing required properties
            Case(7, """[{ "Migrations": [{ "Version": "1.0.0" }] }]""", null,
                Invalid("/0: Required properties [\"Task\"] are not present"),
                Invalid("/0/Migrations/0: Required properties [\"Migration\"] are not present")),
            // Case 8: Invalid property values
            Case(8,
                """
                [
                  { "Task": "Party..Echo", "Migrations": [] },
                  { "Task": "Party.Echo.Execute", "Migrations": [{ "Version": "1.0", "Description": 1, "Migration": {} }] }
                ]
                """, null,
                Invalid($"/0/Task: {PatternMismatch}"),
                Invalid("/0/Migrations: Value should have at least 1 items"),
                Invalid($"/1/Migrations/0/Version: {PatternMismatch}"),
                Invalid("/1/Migrations/0/Description: Value is \"integer\" but should be \"string\""),
                Invalid("/1/Migrations/0/Migration: Value is \"object\" but should be \"array\"")),
            // Case 9: Comments, trailing commas and all migration operations are allowed
            Case(9,
                """
                [
                  // Task migrations
                  {
                    "Task": "Party.Echo.Execute",
                    "Migrations": [
                      { "Version": "1.0.0", "Migration": [] },
                      {
                        "Version": "2.0.0-beta.1+build.5",
                        "Description": "Restructure",
                        "Migration": [
                          { "Type": "Copy", "Source": "Input.Text", "Target": "Input.Message" },
                          { "Type": "Set", "Target": "Options.Timeout", "Value": 30 },
                          { "Type": "Set", "Target": "Options.Name", "Value": null },
                          { "Type": "Map", "Source": "Options.Mode", "Target": "Options.Kind", "Maps": { "A": "B" } },
                          { "Type": "RegexMap", "Source": "Input.Url", "Target": "Input.Uri", "Maps": { "^http:(.*)$": "https:$1" } },
                          {
                            "Type": "ArrayMigration",
                            "Source": "Input.Items",
                            "Target": "Input.Entries",
                            "Maps": [{ "Type": "Set", "Target": "Enabled", "Value": true }],
                          },
                        ],
                      },
                    ],
                  },
                ]
                """, null),
            // Case 10: Breaking change with matching migration
            Case(10, Helpers.CreateMigrationJson("1.0.0", "2.0.0"), "2.0.0"),
            // Case 11: Breaking change without matching migration
            Case(11, Helpers.CreateMigrationJson("1.0.0", "1.1.0"), "2.0.0",
                BreakingChange("2.0.0", "Party.Echo.Execute")),
            // Case 12: Pre-release suffix of the task version is ignored
            Case(12, Helpers.CreateMigrationJson("1.0.0"), "3.0.0-beta",
                BreakingChange("3.0.0", "Party.Echo.Execute")),
            // Case 13: Initial version 1.0.0 must have a migration
            Case(13, """[{ "Task": "Party.Echo.Execute", "Migrations": [{ "Version": "0.1.0", "Description": "", "Migration": [] }] }]""",
                "1.0.0",
                BreakingChange("1.0.0", "Party.Echo.Execute")),
            // Case 14: Every task in migration.json is checked
            Case(14,
                """
                [
                  { "Task": "Party.Echo.Execute", "Migrations": [{ "Version": "2.0.0", "Description": "", "Migration": [] }] },
                  { "Task": "Party.Echo.Execute2", "Migrations": [{ "Version": "1.0.0", "Description": "", "Migration": [] }] }
                ]
                """,
                "2.0.0",
                BreakingChange("2.0.0", "Party.Echo.Execute2")),
            // Case 15: Breaking change check is skipped when the task version is not available
            Case(15, Helpers.CreateMigrationJson("1.0.0"), null),
            // Case 16: Breaking change check is skipped when the task version is not a semantic version
            Case(16, Helpers.CreateMigrationJson("1.0.0"), "2.0"),
            // Case 17: migration.json is not packed
            Packing(17, "false", "/", NotPacked()),
            // Case 18: migration.json is not packed to the package root
            Packing(18, "true", "content", NotPacked()),
            // Case 19: Task methods are not configured
            new TestCase
            {
                Aid = 19,
                MetadataJson = Helpers.CreateMetadataJson(""),
                Code = Helpers.TaskCode,
                ExpectedDiagnostics = []
            },
            // Case 20: Unknown properties are not allowed
            Case(20,
                """
                [{
                  "Task": "Party.Echo.Execute",
                  "Notes": "",
                  "Migrations": [{ "Version": "1.0.0", "Migration": [], "Author": "" }]
                }]
                """, null,
                Invalid($"/0/Notes: {NotAllowed}"),
                Invalid($"/0/Migrations/0/Author: {NotAllowed}")),
            // Case 21: Invalid migration operations are reported for the operation selected by its Type
            Case(21,
                """
                [{
                  "Task": "Party.Echo.Execute",
                  "Migrations": [{
                    "Version": "1.0.0",
                    "Migration": [
                      { "Type": "Copy", "Source": "Input.Text" },
                      { "Type": "Set", "Target": "Input.Text", "Value": {} },
                      { "Type": "Map", "Source": "A", "Target": "B", "Maps": {} },
                      { "Type": "RegexMap", "Source": "A", "Target": "B", "Maps": { "a": 1 } },
                      { "Type": "ArrayMigration", "Source": "1A", "Target": "B", "Maps": [] },
                      { "Type": "ArrayMigration", "Source": "A", "Target": "B", "Maps": [{ "Type": "Copy", "Source": "A", "Target": "B", "Value": 1 }] }
                    ]
                  }]
                }]
                """, null,
                Invalid("/0/Migrations/0/Migration/0: Required properties [\"Target\"] are not present"),
                Invalid("/0/Migrations/0/Migration/1/Value: Value is \"object\" but should be \"boolean, string, number, null\""),
                Invalid("/0/Migrations/0/Migration/2/Maps: Value should have at least 1 properties"),
                Invalid("/0/Migrations/0/Migration/3/Maps/a: Value is \"integer\" but should be \"string\""),
                Invalid($"/0/Migrations/0/Migration/4/Source: {PatternMismatch}"),
                Invalid("/0/Migrations/0/Migration/4/Maps: Value should have at least 1 items"),
                Invalid($"/0/Migrations/0/Migration/5/Maps/0/Value: {NotAllowed}")),
            // Case 22: Migration operation without a known or any Type, or not an object
            Case(22,
                """
                [{
                  "Task": "Party.Echo.Execute",
                  "Migrations": [{ "Version": "1.0.0", "Migration": [{ "Type": "Rename", "Source": "A", "Target": "B" }, "Copy", { "Source": "A" }] }]
                }]
                """, null,
                Invalid("/0/Migrations/0/Migration/0/Type: Value should match one of the values specified by the enum"),
                Invalid("/0/Migrations/0/Migration/1: Value is \"string\" but should be \"object\""),
                Invalid("/0/Migrations/0/Migration/2: Required properties [\"Type\"] are not present")),
            // Case 23: Pack and PackagePath values are case and separator insensitive
            Packing(23, "True", "\\"),
            // Case 24: Content after the root element is not allowed, comments are
            Case(24, "[] // comment\n[]", null,
                Invalid(2, 1,
                    "'[' is invalid after a single JSON value. Expected end of data. LineNumber: 1 | BytePositionInLine: 0.")),
            // Case 25: UTF-8 byte positions are converted to UTF-16 columns
            Case(25, """[ { "Task": "😀" "Migrations": [] }]""", null,
                Invalid(1, 18,
                    "'\"' is invalid after a value. Expected either ',', '}', or ']'. LineNumber: 0 | BytePositionInLine: 19.")),
            // Case 26: Evaluation failures are reported as invalid migration files
            Case(26,
                """[{ "Task": "Party.Echo.Execute", "Task": "Party.Echo.Execute", "Migrations": [{ "Version": "1.0.0", "Migration": [] }] }]""",
                null,
                Invalid("The migration document could not be evaluated."))
        ];
    }

    private static TestCase Case(int aid, string migrationJson, string? version,
        params DiagnosticResult[] expectedDiagnostics) => new()
        {
            Aid = aid,
            MetadataJson = Helpers.CreateMetadataJson(TaskMethod),
            AdditionalFiles = [(Helpers.MigrationPath, migrationJson)],
            AnalyzerConfigFiles = [Helpers.GlobalConfig(version)],
            Code = Helpers.TaskCode,
            ExpectedDiagnostics = expectedDiagnostics
        };

    private static TestCase Packing(int aid, string? pack, string? packagePath,
        params DiagnosticResult[] expectedDiagnostics) => new()
        {
            Aid = aid,
            MetadataJson = Helpers.CreateMetadataJson(TaskMethod),
            AdditionalFiles = [(Helpers.MigrationPath, Helpers.CreateMigrationJson("1.0.0"))],
            AnalyzerConfigFiles = [Helpers.GlobalConfig(pack: pack, packagePath: packagePath)],
            Code = Helpers.TaskCode,
            ExpectedDiagnostics = expectedDiagnostics
        };

    private static DiagnosticResult NotPacked() =>
        new DiagnosticResult(MigrationRules.MigrationMissing).WithLocation(Helpers.MigrationPath, 1, 1);

    private static DiagnosticResult Invalid(string error) => Invalid(1, 1, error);

    private static DiagnosticResult Invalid(int line, int column, string error) =>
        new DiagnosticResult(MigrationRules.MigrationInvalid).WithLocation(Helpers.MigrationPath, line, column)
            .WithArguments(error);

    private static DiagnosticResult BreakingChange(string version, string task) =>
        new DiagnosticResult(MigrationRules.BreakingChangeMigrationMissing)
            .WithLocation(Helpers.MigrationPath, 1, 1)
            .WithArguments(version, task);
}
