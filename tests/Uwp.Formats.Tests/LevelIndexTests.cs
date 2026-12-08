#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Uwp.Formats.Bundle;
using Uwp.Runtime.Player;
using UE = UnityEngine;

namespace Uwp.Formats.Tests;

/// <summary>
/// Web player level model (#85): mainData holds the global managers and bootstrap objects, levelN is build index N,
/// and build index 0 is mainData merged with level0 when levelN files exist. Single-scene bundles (no levelN) use
/// mainData as build index 0.
/// </summary>
public sealed class LevelIndexTests
{
    private static SceneLoader Synthetic(params (string Name, string Root)[] files)
    {
        var entries = new List<(string name, byte[] data)>();
        foreach ((string name, string root) in files)
        {
            entries.Add((name, ResourcesFixture.SceneFile(root)));
        }

        return new SceneLoader(entries, alc: null, new StubHydrator(), log: null);
    }

    private static string[] RootNames(LoadedScene scene) => scene.RootObjects.Select(g => g.name).ToArray();

    [Fact]
    public void SingleScene_MainDataOnly_IsBuildIndexZeroAndCountIsOne()
    {
        SceneLoader loader = Synthetic(("mainData", "OnlyScene"));

        Assert.Equal(1, loader.LevelCount);
        LoadedScene scene = loader.LoadLevel(0);
        Assert.Equal("mainData", scene.FileName);
        Assert.Equal(new[] { "OnlyScene" }, RootNames(scene));
    }

    [Fact]
    public void MultiScene_Index0IsMainDataGlobalsPlusLevel0_AndLevelNIsOnlyLevelN()
    {
        SceneLoader loader = Synthetic(("mainData", "Globals"), ("level0", "Scene0"), ("level1", "Scene1"), ("level2", "Scene2"));

        Assert.Equal(3, loader.LevelCount);

        LoadedScene zero = loader.LoadLevel(0);
        Assert.Equal("level0", zero.FileName);
        Assert.Equal(new[] { "Globals", "Scene0" }, RootNames(zero));

        LoadedScene one = loader.LoadLevel(1);
        Assert.Equal("level1", one.FileName);
        Assert.Equal(new[] { "Scene1" }, RootNames(one));

        LoadedScene two = loader.LoadLevel(2);
        Assert.Equal("level2", two.FileName);
        Assert.Equal(new[] { "Scene2" }, RootNames(two));
    }

    [Fact]
    public void LevelCount_IsHighestLevelNPlusOne_EvenWhenLevelFilesAreNotContiguous()
    {
        SceneLoader loader = Synthetic(("mainData", "Globals"), ("level0", "Scene0"), ("level5", "Scene5"));

        Assert.Equal(6, loader.LevelCount);
        Assert.Equal(new[] { "Scene5" }, RootNames(loader.LoadLevel(5)));

        // A missing index loads an empty scene and a warning, never another file's content.
        LoadedScene missing = loader.LoadLevel(3);
        Assert.Empty(missing.RootObjects);
        Assert.Contains(missing.Warnings, w => w.Contains("'level3'", StringComparison.Ordinal));
    }

    [Fact]
    public void LevelFilesWithoutLevel0_Index0IsMainDataAlone()
    {
        SceneLoader loader = Synthetic(("mainData", "Globals"), ("level1", "Scene1"));

        Assert.Equal(2, loader.LevelCount);
        LoadedScene zero = loader.LoadLevel(0);
        Assert.Equal("mainData", zero.FileName);
        Assert.Equal(new[] { "Globals" }, RootNames(zero));
    }

    [Fact]
    public void NoMainDataAndNoLevelFiles_HasNoLevels()
    {
        SceneLoader loader = Synthetic(("sharedassets0.assets", "Shared"));

        Assert.Equal(0, loader.LevelCount);
    }

    [Fact]
    public void LevelOnlyBundle_WithoutMainData_Index0IsLevel0()
    {
        SceneLoader loader = Synthetic(("level0", "Scene0"), ("level1", "Scene1"));

        Assert.Equal(2, loader.LevelCount);
        LoadedScene zero = loader.LoadLevel(0);
        Assert.Equal("level0", zero.FileName);
        Assert.Equal(new[] { "Scene0" }, RootNames(zero));
    }

    [Theory]
    [InlineData("level0", 0)]
    [InlineData("level9", 9)]
    [InlineData("level12", 12)]
    [InlineData("Level3", 3)]
    [InlineData("levelx", -1)]
    [InlineData("level", -1)]
    [InlineData("level01", -1)]
    [InlineData("level+1", -1)]
    [InlineData("mainData", -1)]
    [InlineData("sharedassets0.assets", -1)]
    public void TryParseLevelFileIndex_AcceptsOnlyCanonicalLevelNames(string name, int expected)
    {
        bool ok = SceneLoader.TryParseLevelFileIndex(name, out int index);

        Assert.Equal(expected >= 0, ok);
        if (ok)
        {
            Assert.Equal(expected, index);
        }
    }

    [SkippableFact]
    public void RealMultiScene_PaperMoon_Level0IsLoadedAndCountMatchesLevelFiles()
    {
        string path = TestBundles.Require("blurst.com__paper-moon__paper-moon.unity3d");
        using BundleFile bundle = BundleReader.Open(path);
        var loader = new SceneLoader(bundle, alc: null, new StubHydrator(), log: null);

        // mainData + level0..level9 (header levelCount 11 counts mainData too).
        Assert.Equal(10, loader.LevelCount);
        LoadedScene zero = loader.LoadLevel(0);
        Assert.Equal("level0", zero.FileName);
        Assert.Contains(zero.RootObjects, g => g.name == "Scene Login");
        Assert.Contains(zero.RootObjects, g => g.name == "Scene Logos" || g.name == "Logo-Partner");
    }

    [SkippableFact]
    public void RealMultiScene_AngryBots_Index1IsLevel1()
    {
        string path = TestBundles.Require("angry-bots.unity3d");
        using BundleFile bundle = BundleReader.Open(path);
        var loader = new SceneLoader(bundle, alc: null, new StubHydrator(), log: null);

        Assert.Equal(3, loader.LevelCount);
        LoadedScene one = loader.LoadLevel(1);
        Assert.Equal("level1", one.FileName);
        Assert.DoesNotContain(one.RootObjects, g => g.name == "DemoControl");
    }

    [SkippableFact]
    public void RealSingleScene_Slender_IndexZeroIsMainDataOnly()
    {
        string path = TestBundles.Require("slender-eight-pages.unity3d");
        using BundleFile bundle = BundleReader.Open(path);
        var loader = new SceneLoader(bundle, alc: null, new StubHydrator(), log: null);

        Assert.Equal(1, loader.LevelCount);
        Assert.Equal("mainData", loader.LoadLevel(0).FileName);
    }

    [SkippableFact]
    public void RealMultiScene_Lego_Index0IncludesMainDataAndLevel0()
    {
        string path = TestBundles.Require("lego-star-wars-yoda-chronicles.unity3d");
        using BundleFile bundle = BundleReader.Open(path);
        var loader = new SceneLoader(bundle, alc: null, new StubHydrator(), log: null);

        Assert.Equal(25, loader.LevelCount);
        LoadedScene zero = loader.LoadLevel(0);
        Assert.Equal("level0", zero.FileName);
        Assert.Contains(zero.RootObjects, g => g.name == "ScriptCoreController"); // mainData
        Assert.Contains(zero.RootObjects, g => g.name == "Game Loader"); // level0
    }
}
