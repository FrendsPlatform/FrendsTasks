using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using FrendsTaskAnalyzers.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace FrendsTaskAnalyzers.Extensions;

public static class AnalyzerOptionsExtensions
{
    private const string TaskMetadataFileName = "FrendsTaskMetadata.json";
    private const string MigrationFileName = "migration.json";

    private const string RootNamespaceKey = "build_property.rootnamespace";
    private const string VersionKey = "build_property.version";
    private const string PackKey = "build_metadata.AdditionalFiles.Pack";
    private const string PackagePathKey = "build_metadata.AdditionalFiles.PackagePath";
    private const string KeyPrefix = "frends_task_analyzers";
    private const string TaskMethodsKey = $"{KeyPrefix}.task_methods";

    public static IImmutableList<TaskMethod>? GetTaskMethods(
        this AnalyzerOptions options,
        SyntaxTree tree,
        CancellationToken cancellationToken)
    {
        options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue(RootNamespaceKey, out var rootNamespace);

        if (TaskMethodsFromConfig(options, rootNamespace, tree) is { } configTaskMethods)
            return configTaskMethods;

        if (TaskMethodsFromJsonFile(options, rootNamespace, cancellationToken) is { } jsonTaskMethods)
            return jsonTaskMethods;

        return null;
    }

    /// <summary>
    /// Task version from the project Version property, exposed to analyzers by FrendsTaskAnalyzers.targets.
    /// </summary>
    public static TaskVersion? GetTaskVersion(this AnalyzerOptions options) =>
        options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue(VersionKey, out var value)
        && TaskVersion.TryParse(value, out var version)
            ? version
            : null;

    /// <summary>
    /// Returns the migration.json additional file packed to the package root,
    /// or any migration.json additional file when none is packed correctly.
    /// </summary>
    public static AdditionalText? GetMigrationFile(this AnalyzerOptions options, out bool isPacked)
    {
        var files = options.AdditionalFiles
            .Where(f => string.Equals(Path.GetFileName(f.Path), MigrationFileName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var packed = files.FirstOrDefault(options.IsPackedToRoot);
        isPacked = packed is not null;
        return packed ?? files.FirstOrDefault();
    }

    private static bool IsPackedToRoot(this AnalyzerOptions options, AdditionalText file)
    {
        var config = options.AnalyzerConfigOptionsProvider.GetOptions(file);
        return config.TryGetValue(PackKey, out var pack)
               && string.Equals(pack.Trim(), "true", StringComparison.OrdinalIgnoreCase)
               && config.TryGetValue(PackagePathKey, out var packagePath)
               && packagePath.Trim() is "/" or "\\";
    }

    private static IImmutableList<TaskMethod>? TaskMethodsFromJsonFile(
        AnalyzerOptions options,
        string? rootNamespace,
        CancellationToken cancellationToken)
    {
        var text = options.AdditionalFiles
            .FirstOrDefault(f => Path.GetFileName(f.Path) == TaskMetadataFileName)
            ?.GetText(cancellationToken);
        if (text == null) return null;

        using var document = JsonDocument.Parse(text.ToString());
        var root = document.RootElement;


        if (!root.TryGetProperty("Tasks", out var tasks) || tasks.ValueKind != JsonValueKind.Array)
            return null;

        var taskMethods = tasks.EnumerateArray()
            .Select(t => t.TryGetProperty("TaskMethod", out var taskMethod) ? taskMethod.GetString() : null);

        return ParseTaskMethods(taskMethods, rootNamespace);
    }

    private static IImmutableList<TaskMethod>? TaskMethodsFromConfig(
        AnalyzerOptions options,
        string? rootNamespace,
        SyntaxTree tree)
    {
        var config = options.AnalyzerConfigOptionsProvider.GetOptions(tree);

        if (!config.TryGetValue(TaskMethodsKey, out var taskMethods) || string.IsNullOrWhiteSpace(taskMethods))
            return null;

        return ParseTaskMethods(taskMethods.Split(';'), rootNamespace);
    }

    private static IImmutableList<TaskMethod> ParseTaskMethods(
        IEnumerable<string?> taskMethods,
        string? rootNamespace) => taskMethods
        .Select(taskMethod =>
            !string.IsNullOrWhiteSpace(taskMethod) ? TaskMethod.Parse(taskMethod!, rootNamespace) : null)
        .Where(t => t != null)
        .ToImmutableList()!;
}
