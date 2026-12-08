#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using Uwp.Formats.Bundle;

namespace Uwp.Cli;

/// <summary>
/// Extracts the readable entries of a Unity bundle to disk.
/// </summary>
public static class BundleExtractor
{
    /// <summary>
    /// Extracts every entry in <paramref name="bundle"/> into <paramref name="outputDirectory"/>.
    /// All entry paths are validated before anything is written, so a single malicious path
    /// results in no files being written.
    /// </summary>
    /// <param name="bundle">The parsed bundle whose entries should be extracted.</param>
    /// <param name="outputDirectory">The directory to extract into.</param>
    /// <param name="log">Optional writer that receives one line per extracted entry.</param>
    /// <returns>The number of entries extracted.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="bundle"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="outputDirectory"/> is null, empty, or whitespace.</exception>
    /// <exception cref="InvalidDataException">An entry path is unsafe and would escape <paramref name="outputDirectory"/>.</exception>
    public static int ExtractAll(BundleFile bundle, string outputDirectory, TextWriter? log = null)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);

        // First pass: validate and resolve every target path before writing anything.
        var plan = new List<(BundleEntry Entry, string TargetPath)>(bundle.Entries.Count);
        foreach (BundleEntry entry in bundle.Entries)
        {
            string targetPath = PathSanitizer.ResolveSafeOutputPath(outputDirectory, entry.Path);
            plan.Add((entry, targetPath));
        }

        // Second pass: write the validated entries.
        foreach ((BundleEntry entry, string targetPath) in plan)
        {
            string? parent = Path.GetDirectoryName(targetPath);
            Directory.CreateDirectory(parent!);

            using (Stream source = entry.OpenStream())
            using (FileStream destination = File.Create(targetPath))
            {
                source.CopyTo(destination);
            }

            log?.WriteLine($"Extracted {entry.Path} ({entry.Size} bytes)");
        }

        return plan.Count;
    }
}
