using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Uwp.Formats.Bundle;
using Uwp.Runtime.Hosting;
using Xunit;

namespace Lang.Stubs.Tests;

/// <summary>Loader resolution for Boo.Lang and UnityScript.Lang: stub when the bundle has no copy, bundle copy otherwise.</summary>
public class ResolutionTests
{
    // The exact names the games reference, as the runtime sees them in MemberRefs.
    private const string BooRequest = "Boo.Lang, Version=2.0.0.0, Culture=neutral, PublicKeyToken=32c39770e9a21a67";
    private const string UnityScriptRequest = "UnityScript.Lang, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null";

    [Fact]
    public void BooLang_WithoutBundleCopy_BindsStub()
    {
        var alc = new GameAssemblyLoadContext(Array.Empty<(string Name, byte[] Data)>());

        Assembly asm = alc.LoadFromAssemblyName(new AssemblyName(BooRequest));

        Assert.Same(LangStubs.BooLang, asm);
        Assert.Contains(alc.ResolutionLog, r => r.Decision == AssemblyResolutionDecision.StubAlias && r.Requested.StartsWith("Boo.Lang,", StringComparison.Ordinal));
    }

    [Fact]
    public void UnityScriptLang_WithoutBundleCopy_BindsStub()
    {
        var alc = new GameAssemblyLoadContext(Array.Empty<(string Name, byte[] Data)>());

        Assembly asm = alc.LoadFromAssemblyName(new AssemblyName(UnityScriptRequest));

        Assert.Same(LangStubs.UnityScriptLang, asm);
        Assert.Contains(alc.ResolutionLog, r => r.Decision == AssemblyResolutionDecision.StubAlias && r.Requested.StartsWith("UnityScript.Lang,", StringComparison.Ordinal));
    }

    [Fact]
    public void BundleCopy_WinsOverStub()
    {
        // The bundle ships its own Boo.Lang (here the stub's bytes stand in for a real copy): that copy is loaded, not the stub.
        byte[] image = File.ReadAllBytes(LangStubs.BooLang.Location);
        var alc = new GameAssemblyLoadContext(new[] { ("Managed/Boo.Lang.dll", image) });

        Assembly asm = alc.LoadFromAssemblyName(new AssemblyName(BooRequest));

        Assert.NotSame(LangStubs.BooLang, asm);
        Assert.Equal("Boo.Lang", asm.GetName().Name);
        Assert.Contains(alc.ResolutionLog, r => r.Decision == AssemblyResolutionDecision.BundleLoaded);
        Assert.DoesNotContain(alc.ResolutionLog, r => r.Decision == AssemblyResolutionDecision.StubAlias);
    }

    [Fact]
    public void UnknownName_StillNotFound()
    {
        // The stub mapping is limited to the two runtime libraries; nothing else changes.
        var alc = new GameAssemblyLoadContext(Array.Empty<(string Name, byte[] Data)>());

        Assert.Throws<FileNotFoundException>(() => alc.LoadFromAssemblyName(new AssemblyName("Boo.Lang.Extras")));
        Assert.Contains(alc.ResolutionLog, r => r.Decision == AssemblyResolutionDecision.NotFound && r.Requested.StartsWith("Boo.Lang.Extras,", StringComparison.Ordinal));
    }

    [SkippableTheory]
    [InlineData("blurst.com__paper-moon__paper-moon.unity3d")]
    [InlineData("a.dolimg.com__franchise__tron___unity__tron.unity3d")]
    public void RealBundle_NeedsNoFileNotFoundForScriptRuntimes(string bundle)
    {
        string path = TestBundles.Require(bundle);

        var entries = new List<(string Name, byte[] Data)>();
        using (BundleFile file = BundleReader.Open(path))
        {
            foreach (BundleEntry entry in file.Entries.Where(e => e.Path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
            {
                byte[] data = GameAssemblyLoadContext.IsDeniedEntryPath(entry.Path) ? Array.Empty<byte>() : entry.ReadAllBytes();
                entries.Add((entry.Path, data));
            }
        }

        var alc = new GameAssemblyLoadContext(entries);
        var scriptRuntimeFailures = new List<Exception>();
        foreach (Assembly asm in alc.GameAssemblies)
        {
            try
            {
                _ = asm.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                scriptRuntimeFailures.AddRange(ex.LoaderExceptions.Where(e => e is not null && IsScriptRuntimeFailure(e)));
            }
            catch (TypeLoadException ex) when (IsScriptRuntimeFailure(ex))
            {
                scriptRuntimeFailures.Add(ex);
            }
        }

        Assert.Empty(scriptRuntimeFailures);
        Assert.DoesNotContain(alc.ResolutionLog, r =>
            r.Decision == AssemblyResolutionDecision.NotFound &&
            (r.Requested.StartsWith("Boo.Lang,", StringComparison.Ordinal) || r.Requested.StartsWith("UnityScript.Lang,", StringComparison.Ordinal)));
        Assert.Contains(alc.ResolutionLog, r => r.Decision == AssemblyResolutionDecision.StubAlias && r.Requested.StartsWith("Boo.Lang,", StringComparison.Ordinal));
    }

    /// <summary>True for a load failure that names a script runtime or is a missing-file error. Missing shim members are not counted here.</summary>
    private static bool IsScriptRuntimeFailure(Exception ex) =>
        ex is FileNotFoundException ||
        ex.Message.Contains("Boo.Lang", StringComparison.Ordinal) ||
        ex.Message.Contains("UnityScript.Lang", StringComparison.Ordinal);
}
