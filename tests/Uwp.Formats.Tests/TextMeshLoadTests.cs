#nullable enable

using System.Collections.Generic;
using Uwp.Formats.Bundle;
using Uwp.Runtime.Player;
using Xunit;

namespace Uwp.Formats.Tests;

/// <summary>Issue #99: built-in class 102 (TextMesh) is created by the scene loader instead of skipped.</summary>
public class TextMeshLoadTests
{
    [SkippableFact]
    public void BoxGame_GameplayLevel_LoadsTextMeshWithoutSkipWarning()
    {
        string path = TestBundles.Require("www.kongregate.com__boxgame.unity3d");

        var messages = new List<string>();
        using BundleFile bundle = BundleReader.Open(path);
        var loader = new SceneLoader(bundle, alc: null, new StubHydrator(), log: messages.Add);
        loader.LoadLevel(1);

        Assert.DoesNotContain(messages, m => m.Contains("class 102", System.StringComparison.Ordinal));
    }
}
