#nullable enable

using System;
using System.IO;

namespace Uwp.Cli;

/// <summary>
/// Validates untrusted relative entry paths (for example, from an archive) so that extracted
/// content can never escape the intended output directory.
/// </summary>
public static class PathSanitizer
{
    /// <summary>
    /// Resolves an untrusted relative entry path against an output directory.
    /// </summary>
    /// <param name="outputDirectory">The directory that all output must stay within.</param>
    /// <param name="entryPath">The untrusted relative entry path.</param>
    /// <returns>The full, normalized target path located inside <paramref name="outputDirectory"/>.</returns>
    /// <exception cref="InvalidDataException">
    /// The entry path is empty, contains null bytes, is rooted or UNC, contains a ".." segment,
    /// has no non-empty segments, or resolves outside <paramref name="outputDirectory"/>.
    /// </exception>
    public static string ResolveSafeOutputPath(string outputDirectory, string entryPath)
    {
        if (string.IsNullOrWhiteSpace(entryPath))
            throw new InvalidDataException("Entry path is null, empty, or whitespace.");

        if (entryPath.IndexOf('\0') >= 0)
            throw new InvalidDataException($"Entry path contains a null byte: '{entryPath}'.");

        if (entryPath[0] == '/' || entryPath[0] == '\\' || Path.IsPathRooted(entryPath)
            || (entryPath.Length >= 2 && char.IsLetter(entryPath[0]) && entryPath[1] == ':'))
            throw new InvalidDataException($"Entry path must be relative, not rooted, UNC, or drive-qualified: '{entryPath}'.");

        string[] segments = entryPath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);

        if (segments.Length == 0)
            throw new InvalidDataException($"Entry path has no non-empty segments: '{entryPath}'.");

        foreach (string segment in segments)
        {
            if (segment == "..")
                throw new InvalidDataException($"Entry path contains a '..' segment: '{entryPath}'.");
        }

        string fullOutput = Path.GetFullPath(outputDirectory);

        string combined = fullOutput;
        foreach (string segment in segments)
            combined = Path.Combine(combined, segment);

        string fullTarget = Path.GetFullPath(combined);

        string fullRoot = fullOutput.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string requiredPrefix = fullRoot + Path.DirectorySeparatorChar;
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        if (!fullTarget.StartsWith(requiredPrefix, comparison))
            throw new InvalidDataException($"Entry path resolves outside the output directory: '{entryPath}'.");

        return fullTarget;
    }
}
