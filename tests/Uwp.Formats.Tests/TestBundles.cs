using System;
using System.IO;

namespace Uwp.Formats.Tests;

internal static class TestBundles
{
    public static string? Find(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "testdata", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    public static string Require(string name)
    {
        string? path = Find(name);
        if (path is null)
        {
            throw new SkipException($"Missing real bundle: testdata/{name}");
        }

        return path;
    }
}
