using System;
using System.Text.RegularExpressions;

namespace FrendsTaskAnalyzers.Models;

public readonly struct TaskVersion(int major, int minor, int patch) : IEquatable<TaskVersion>
{
    private static readonly Regex VersionRegex = new(
        @"^\s*(?<major>\d+)\.(?<minor>\d+)\.(?<patch>\d+)(?![\d.])",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
        TimeSpan.FromSeconds(1));

    private int Major { get; } = major;
    private int Minor { get; } = minor;
    private int Patch { get; } = patch;

    /// <summary>
    /// Major version bumps (x.0.0) mark breaking changes.
    /// </summary>
    public bool IsBreaking => Major > 0 && Minor == 0 && Patch == 0;

    /// <summary>
    /// Parses a version such as "1.2.3" or "1.2.3-beta".
    /// Pre-release and build suffixes are ignored.
    /// </summary>
    public static bool TryParse(string? text, out TaskVersion version)
    {
        version = default;
        if (text is null) return false;

        var match = VersionRegex.Match(text);
        if (!match.Success
            || !int.TryParse(match.Groups["major"].Value, out var major)
            || !int.TryParse(match.Groups["minor"].Value, out var minor)
            || !int.TryParse(match.Groups["patch"].Value, out var patch))
            return false;

        version = new TaskVersion(major, minor, patch);
        return true;
    }

    public bool Equals(TaskVersion other) => Major == other.Major && Minor == other.Minor && Patch == other.Patch;

    public override bool Equals(object? obj) => obj is TaskVersion other && Equals(other);

    public override int GetHashCode() => unchecked((((Major * 397) ^ Minor) * 397) ^ Patch);

    public override string ToString() => $"{Major}.{Minor}.{Patch}";
}
