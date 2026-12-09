using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Uwp.Formats.Bundle;
using Uwp.Runtime.Player;
using UE = UnityEngine;

namespace Uwp.Formats.Tests;

/// <summary>
/// Global managers at boot (#116). mainData's InputManager must apply whichever level a run boots at, and a boot
/// must load only the requested level's scene, never mainData's objects. The synthetic cases use the
/// boot-managers bundle from <see cref="ResourcesFixture.BuildManagerBootEntries"/>; the real-bundle case skips
/// when BOXGAME is absent.
/// </summary>
[Collection("PlayerLoop")]
public class LevelBootManagersTests
{
    private const string AxisFromMainData = "CameraToggle";

    private static SceneLoader SyntheticLoader() =>
        new SceneLoader(ResourcesFixture.BuildManagerBootEntries(), alc: null, new StubHydrator(), log: null);

    /// <summary>
    /// Input keeps its axis table private, so reading it is the only way to observe what a loader applied.
    /// Restores the default axes first so a passing check cannot come from leftover state of another test.
    /// </summary>
    private static bool AxisDefined(string name)
    {
        object? table = typeof(UE.Input).GetField("_axes", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null);
        return ((IDictionary)table!).Contains(name);
    }

    private static void ResetAxes()
    {
        UE.Input.ResetAxesToDefaults();
        UE.Input.ClearState();
    }

    [Fact]
    public void BootAtLevel1_AppliesMainDataInputAxes_AndLoadsOnlyThatLevel()
    {
        ResetAxes();
        Assert.False(AxisDefined(AxisFromMainData), "precondition: the axis must not come from the defaults");

        SceneLoader loader = SyntheticLoader();
        var loop = new PlayerLoop(new PlayerOptions());
        loop.Boot(loader, 1);

        Assert.True(AxisDefined(AxisFromMainData), "boot at level 1 must apply mainData's InputManager");
        PlayerReport report = loop.Report();
        Assert.Equal("level0", report.CurrentLevelName);
        Assert.Equal(1, report.SceneRootObjects);
    }

    [Fact]
    public void Level0_StillAppliesMainDataAxes_AndLoadsMainDataScene()
    {
        ResetAxes();
        Assert.False(AxisDefined(AxisFromMainData), "precondition: the axis must not come from the defaults");

        SceneLoader loader = SyntheticLoader();
        LoadedScene scene = loader.LoadLevel(0);

        Assert.True(AxisDefined(AxisFromMainData));
        Assert.Equal("mainData", scene.FileName);
        Assert.Single(scene.RootObjects, g => g.name == "MainRoot");
        Assert.Empty(scene.Warnings);
    }

    [Theory]
    [InlineData(1, "Level1Root")]
    [InlineData(2, "Level2Root")]
    public void LevelFileWithoutManagers_StillGetsMainDataAxes(int level, string expectedRoot)
    {
        ResetAxes();
        Assert.False(AxisDefined(AxisFromMainData), "precondition: the axis must not come from the defaults");

        SceneLoader loader = SyntheticLoader();
        Assert.Equal(3, loader.LevelCount);
        string levelFile = "level" + (level - 1);
        Assert.DoesNotContain(
            loader.Files.Single(f => f.Name == levelFile).Objects,
            o => o.ClassId == 13);

        LoadedScene scene = loader.LoadLevel(level);

        Assert.True(AxisDefined(AxisFromMainData), $"boot at level {level} must apply mainData's InputManager");
        Assert.Equal(levelFile, scene.FileName);
        Assert.Single(scene.RootObjects, g => g.name == expectedRoot);
        Assert.DoesNotContain(scene.RootObjects, g => g.name == "MainRoot");
        Assert.Empty(scene.Warnings);
    }

    [Fact]
    public void LaterLevelLoads_DoNotReapplyManagers()
    {
        // Unity loads managers once per run. The first load applies them; a later level load leaves the axis table
        // as the game left it.
        ResetAxes();
        SceneLoader loader = SyntheticLoader();
        loader.LoadLevel(1);
        Assert.True(AxisDefined(AxisFromMainData));

        UE.Input.ResetAxesToDefaults();
        loader.LoadLevel(2);
        Assert.False(AxisDefined(AxisFromMainData));
    }

    [SkippableFact]
    public void Boxgame_BootAtLevel1_AppliesMainDataInputAxes()
    {
        // Issue #116 evidence: BOXGAME at --level 1 logged "Input: axis 'CameraToggle' is not set up".
        string path = TestBundles.Require("www.kongregate.com__boxgame.unity3d");

        ResetAxes();
        using BundleFile bundle = BundleReader.Open(path);
        var loader = new SceneLoader(bundle, alc: null, new MonoBehaviourHydrator(), log: null);
        var loop = new PlayerLoop(new PlayerOptions());
        loop.Boot(loader, 1);

        Assert.True(AxisDefined(AxisFromMainData), "boot at level 1 must apply mainData's InputManager");
    }
}
