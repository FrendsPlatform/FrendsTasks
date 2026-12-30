using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using FrendsTaskAnalyzers.Extensions;
using FrendsTaskAnalyzers.Models;
using Json.Schema;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace FrendsTaskAnalyzers.Analyzers.MigrationAnalyzer;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class MigrationAnalyzer : BaseAnalyzer
{
    private const string SchemaResourceName = "FrendsTaskAnalyzers.MigrationSchema.json";

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    private static readonly EvaluationOptions EvaluationOptions = new() { OutputFormat = OutputFormat.Hierarchical };

    private static readonly Lazy<JsonSchema> Schema = new(LoadSchema);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [MigrationRules.MigrationMissing, MigrationRules.MigrationInvalid, MigrationRules.BreakingChangeMigrationMissing];

#pragma warning disable RS1013 //other analyzers register more actions within this override method
    protected override void RegisterActions(CompilationStartAnalysisContext context)
    {
        if (!AssignTaskMethods(context)) return;
        context.RegisterCompilationEndAction(AnalyzeCompilationEnd);
    }
#pragma warning restore RS1013

    private static void AnalyzeCompilationEnd(CompilationAnalysisContext context)
    {
        var migrationFile = context.Options.GetMigrationFile(out var isPacked);
        var text = migrationFile?.GetText(context.CancellationToken) ?? SourceText.From(string.Empty);
        var fileStart = migrationFile is null ? Location.None : CreateLocation(migrationFile.Path, text, 0, 0);

        if (migrationFile is null || !isPacked)
        {
            context.ReportDiagnostic(Diagnostic.Create(MigrationRules.MigrationMissing, fileStart));
            return;
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(text.ToString(), documentOptions: DocumentOptions);
        }
        catch (JsonException e)
        {
            var line = text.Lines[(int)Math.Min(Math.Max(e.LineNumber ?? 0, 0), text.Lines.Count - 1)];
            var column = GetUtf16Column(line.ToString(), e.BytePositionInLine ?? 0);
            var location = CreateLocation(migrationFile.Path, text, e.LineNumber ?? 0, column);
            context.ReportDiagnostic(Diagnostic.Create(MigrationRules.MigrationInvalid, location, e.Message));
            return;
        }

        List<(string Pointer, string Message)> errors;
        try
        {
            errors = GetErrors(Schema.Value.Evaluate(root, EvaluationOptions)).ToList();
        }
        catch (Exception)
        {
            context.ReportDiagnostic(Diagnostic.Create(MigrationRules.MigrationInvalid, fileStart,
                "The migration document could not be evaluated."));
            return;
        }

        if (errors.Count == 0)
        {
            AnalyzeBreakingChange(context, root!, fileStart);
            return;
        }

        foreach (var error in errors)
        {
            var message = error.Pointer.Length == 0 ? error.Message : $"{error.Pointer}: {error.Message}";
            context.ReportDiagnostic(Diagnostic.Create(MigrationRules.MigrationInvalid, fileStart, message));
        }
    }

    private static long GetUtf16Column(string line, long utf8ByteColumn)
    {
        var byteColumn = Math.Max(utf8ByteColumn, 0);
        long bytes = 0;
        var column = 0;
        while (column < line.Length)
        {
            var character = line[column];
            var characterCount = char.IsHighSurrogate(character)
                                 && column + 1 < line.Length
                                 && char.IsLowSurrogate(line[column + 1]) ? 2 : 1;
            var byteCount = characterCount == 2 ? 4
                : character <= 0x7F ? 1
                : character <= 0x7FF ? 2
                : 3;

            if (bytes + byteCount > byteColumn) return column;

            bytes += byteCount;
            column += characterCount;
        }

        return column;
    }

    private static IEnumerable<(string Pointer, string Message)> GetErrors(EvaluationResults result)
    {
        if (result.IsValid) return [];

        var errors = (result.Errors ?? new Dictionary<string, string>())
            .Select(e => (result.InstanceLocation.ToString(), e.Value));
        return result.HasDetails ? errors.Concat(result.Details.SelectMany(GetErrors)) : errors;
    }

    private static void AnalyzeBreakingChange(CompilationAnalysisContext context, JsonNode root, Location location)
    {
        if (context.Options.GetTaskVersion() is not { IsBreaking: true } taskVersion) return;

        foreach (var task in root.AsArray().OfType<JsonNode>())
        {
            var hasMigration = task["Migrations"]!.AsArray().OfType<JsonNode>()
                .Any(m => TaskVersion.TryParse(m["Version"]!.GetValue<string>(), out var version)
                          && version.Equals(taskVersion));
            if (hasMigration) continue;

            context.ReportDiagnostic(Diagnostic.Create(MigrationRules.BreakingChangeMigrationMissing, location,
                taskVersion.ToString(), task["Task"]!.GetValue<string>()));
        }
    }

    /// <summary>
    /// Creates a location from a 0-based line and column, clamped to the text.
    /// </summary>
    private static Location CreateLocation(string path, SourceText text, long line, long column)
    {
        var textLine = text.Lines[(int)Math.Min(Math.Max(line, 0), text.Lines.Count - 1)];
        var offset = textLine.Start + (int)Math.Min(Math.Max(column, 0), textLine.End - textLine.Start);
        var position = text.Lines.GetLinePosition(offset);
        return Location.Create(path, new TextSpan(offset, 0), new LinePositionSpan(position, position));
    }

    private static JsonSchema LoadSchema()
    {
        using var stream = typeof(MigrationAnalyzer).Assembly.GetManifestResourceStream(SchemaResourceName)
                           ?? throw new InvalidOperationException($"Missing embedded resource {SchemaResourceName}");
        using var reader = new StreamReader(stream);
        return JsonSchema.FromText(reader.ReadToEnd());
    }
}
