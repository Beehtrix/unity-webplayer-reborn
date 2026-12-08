#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Uwp.Formats.Bundle;
using Uwp.Formats.Managed;

namespace Uwp.Cli;

/// <summary>
/// Implements <c>uwp api-audit &lt;bundle.unity3d&gt; [--json] [--markdown &lt;path&gt;]</c>.
/// </summary>
public static class ApiAuditCommand
{
    public const string Usage = "uwp api-audit <bundle.unity3d> [--json] [--markdown <path>]";

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        string? bundlePath = null;
        string? markdownPath = null;
        bool json = false;

        for (int i = 1; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg == "--json")
            {
                json = true;
            }
            else if (arg == "--markdown")
            {
                if (i + 1 >= args.Length)
                {
                    stderr.WriteLine("Error: missing value for --markdown.");
                    stderr.WriteLine($"Usage: {Usage}");
                    return 1;
                }

                markdownPath = args[++i];
            }
            else if (arg.StartsWith('-'))
            {
                stderr.WriteLine($"Error: unknown option '{arg}'.");
                stderr.WriteLine($"Usage: {Usage}");
                return 1;
            }
            else if (bundlePath is null)
            {
                bundlePath = arg;
            }
            else
            {
                stderr.WriteLine($"Error: unexpected argument '{arg}'.");
                stderr.WriteLine($"Usage: {Usage}");
                return 1;
            }
        }

        if (bundlePath is null)
        {
            stderr.WriteLine("Error: api-audit requires a <bundle.unity3d> argument.");
            stderr.WriteLine($"Usage: {Usage}");
            return 1;
        }

        var dlls = new List<(string name, byte[] data)>();
        using (BundleFile bundle = BundleReader.Open(bundlePath))
        {
            foreach (BundleEntry entry in bundle.Entries)
            {
                if (entry.Path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                {
                    dlls.Add((entry.Path, entry.ReadAllBytes()));
                }
            }
        }

        ApiAuditReport report = ApiAuditor.Audit(dlls);
        string bundleName = Path.GetFileName(bundlePath);

        if (json)
        {
            var options = new JsonSerializerOptions { WriteIndented = true };
            stdout.WriteLine(JsonSerializer.Serialize(report, options));
        }
        else
        {
            WriteText(stdout, bundleName, report);
        }

        if (markdownPath is not null)
        {
            AppendMarkdownSection(markdownPath, bundleName, report);
            stderr.WriteLine($"Appended API coverage section to {markdownPath}");
        }

        return 0;
    }

    private static void WriteText(TextWriter writer, string bundleName, ApiAuditReport report)
    {
        writer.WriteLine($"API audit: {bundleName}");
        writer.WriteLine($"Audited assemblies: {report.AuditedAssemblies.Count}");
        foreach (string name in report.AuditedAssemblies)
        {
            writer.WriteLine($"  {name}");
        }

        if (report.SkippedAssemblies.Count > 0)
        {
            writer.WriteLine($"Skipped entries: {report.SkippedAssemblies.Count}");
            foreach (string skipped in report.SkippedAssemblies)
            {
                writer.WriteLine($"  {skipped}");
            }
        }

        if (report.AuditedAssemblies.Count == 0)
        {
            writer.WriteLine("No managed .dll entries found in this bundle.");
            return;
        }

        writer.WriteLine();
        writer.WriteLine($"UnityEngine types ({report.UnityEngineTypes.Count}):");
        foreach (ApiTypeUsage type in report.UnityEngineTypes)
        {
            writer.WriteLine($"  {type.FullName}  [{type.Assembly}]");
            foreach (ApiMemberUsage member in type.Members)
            {
                string label = member.Kind == "method"
                    ? $"{member.Name}/{member.Arity}"
                    : member.Name;
                writer.WriteLine($"    {member.Kind,-6} {label}  used by: {string.Join(", ", member.UsedBy)}");
            }
        }

        writer.WriteLine();
        writer.WriteLine($"MonoBehaviour-derived game types ({report.MonoBehaviourTypes.Count}):");
        foreach (string type in report.MonoBehaviourTypes)
        {
            writer.WriteLine($"  {type}");
        }

        writer.WriteLine();
        writer.WriteLine($"Referenced assemblies ({report.ReferencedAssemblies.Count}):");
        foreach (AssemblyReferenceInfo asm in report.ReferencedAssemblies)
        {
            writer.WriteLine($"  {asm.Name} {asm.Version}  used by: {string.Join(", ", asm.UsedBy)}");
        }
    }

    private static void AppendMarkdownSection(string markdownPath, string bundleName, ApiAuditReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine();
        sb.AppendLine($"## {EscapeCell(bundleName)} ({DateTime.UtcNow:yyyy-MM-dd})");
        sb.AppendLine();
        sb.AppendLine($"Generated by `uwp api-audit`. Audited assemblies: {report.AuditedAssemblies.Count}.");
        sb.AppendLine();
        sb.AppendLine("| Type | Member | Used by bundles | Shim status |");
        sb.AppendLine("|------|--------|-----------------|-------------|");

        foreach (ApiTypeUsage type in report.UnityEngineTypes)
        {
            if (type.Members.Count == 0)
            {
                sb.AppendLine($"| {EscapeCell(type.FullName)} | _(type only)_ | {EscapeCell(bundleName)} | unreviewed |");
                continue;
            }

            foreach (ApiMemberUsage member in type.Members)
            {
                string label = member.Kind == "method"
                    ? $"{member.Name}/{member.Arity}"
                    : member.Name;
                string users = string.Join(", ", member.UsedBy.Select(u => $"{bundleName}:{u}"));
                sb.AppendLine($"| {EscapeCell(type.FullName)} | {EscapeCell(label)} | {EscapeCell(users)} | unreviewed |");
            }
        }

        string? directory = Path.GetDirectoryName(Path.GetFullPath(markdownPath));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.AppendAllText(markdownPath, sb.ToString());
    }

    private static string EscapeCell(string value) => value.Replace("|", "\\|");
}
