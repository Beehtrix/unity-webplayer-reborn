using System;
using System.IO;
using Xunit;

namespace Lang.Stubs.Tests;

/// <summary>Locates a sample bundle under the repository's testdata/ directory; real-bundle tests skip when it is absent.</summary>
internal static class TestBundles
{
    public static string Require(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "testdata", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new SkipException($"Missing real bundle: testdata/{name}");
    }
}
