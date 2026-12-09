using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Lang.Stubs.Tests;

/// <summary>Behaviour of the UnityScript.Lang members the games call.</summary>
public class UnityScriptStubTests
{
    private static UnityScript.Lang.Array ArrayOf(params object[] items)
    {
        var array = new UnityScript.Lang.Array();
        foreach (object item in items)
        {
            array.Add(item);
        }

        return array;
    }

    private static IEnumerable<object> Elements(IEnumerable source) => source.Cast<object>();

    // ---- Array ---------------------------------------------------------------------------------

    [Fact]
    public void Array_AddAndLength()
    {
        var a = ArrayOf(1, 2);
        Assert.Equal(2, a.length);
        a.Add(3);
        Assert.Equal(3, a.length);
    }

    [Fact]
    public void Array_PushReturnsNewLength_LowercasePushIsTheSameOperation()
    {
        var a = new UnityScript.Lang.Array();
        Assert.Equal(1, a.Push("x"));
        Assert.Equal(2, a.push("y"));
        Assert.Equal(new object[] { "x", "y" }, Elements(a).ToArray());
    }

    [Fact]
    public void Array_PopReturnsLastOrNullWhenEmpty()
    {
        var a = ArrayOf("a", "b");
        Assert.Equal("b", a.Pop());
        Assert.Equal("a", a.Pop());
        Assert.Null(a.Pop());
        Assert.Equal(0, a.length);
    }

    [Fact]
    public void Array_UnshiftInsertsFirstThenRestAtFront()
    {
        // Compiled `sections.unshift(s)` calls Unshift(s, new object[0]).
        var a = ArrayOf("c");
        Assert.Equal(2, a.Unshift("a", new object[0]));
        Assert.Equal(5, a.Unshift("x", new object[] { "y", "z" }));
        Assert.Equal(new object[] { "x", "y", "z", "a", "c" }, Elements(a).ToArray());
    }

    [Fact]
    public void Array_RemoveDropsFirstMatchOnly()
    {
        var a = ArrayOf("k", "j", "k");
        a.Remove("k");
        Assert.Equal(new object[] { "j", "k" }, Elements(a).ToArray());
        a.Remove("absent");
        Assert.Equal(2, a.length);
    }

    [Fact]
    public void Array_SortUsesStringOrderAndPutsNullsLast()
    {
        var a = ArrayOf("b", null, "a", "c");
        UnityScript.Lang.Array sorted = a.Sort();
        Assert.Same(a, sorted);
        Assert.Equal(new object[] { "a", "b", "c", null }, Elements(a).ToArray());
    }

    [Fact]
    public void Array_ReadPastEndIsNull_WritePastEndAppends()
    {
        var a = ArrayOf(1);
        Assert.Null(a[5]);
        a[3] = "far";
        Assert.Equal(4, a.length);
        Assert.Null(a[2]);
        Assert.Equal("far", a[3]);
    }

    [Fact]
    public void Array_NegativeWriteThrows() =>
        Assert.Throws<IndexOutOfRangeException>(() => ArrayOf(1)[-1] = 2);

    [Fact]
    public void Array_ToBuiltinCopiesIntoTypedArray()
    {
        var a = ArrayOf(1, 2, null);
        System.Array typed = a.ToBuiltin(typeof(int));
        Assert.Equal(typeof(int[]), typed.GetType());
        Assert.Equal(new[] { 1, 2, 0 }, (int[])typed);
    }

    [Fact]
    public void Array_ConstructedFromEnumerable()
    {
        var a = new UnityScript.Lang.Array(new List<object> { "p", "q" });
        Assert.Equal(new object[] { "p", "q" }, Elements(a).ToArray());
    }

    [Fact]
    public void Array_SubclassesKeepBehaviour()
    {
        // XMLNodeList in the tron bundle derives from UnityScript.Lang.Array.
        var sub = new SubList();
        sub.Push(1);
        Assert.Equal(1, sub.length);
    }

    private sealed class SubList : UnityScript.Lang.Array
    {
        public SubList()
        {
        }
    }

    [Fact]
    public void Array_IsIListForInterop()
    {
        IList list = ArrayOf(1, 2);
        Assert.Equal(2, list.Count);
        Assert.Equal(2, list[1]);
    }

    // ---- Extensions, UnityBuiltins ----------------------------------------------------------------

    [Fact]
    public void Extensions_GetLengthOfArrayAndString()
    {
        Assert.Equal(3, UnityScript.Lang.Extensions.get_length(new object[3]));
        Assert.Equal(5, UnityScript.Lang.Extensions.get_length("hello"));
        Assert.Throws<NullReferenceException>(() => UnityScript.Lang.Extensions.get_length((string)null));
    }

    [Theory]
    [InlineData("42", 42)]
    [InlineData("  -7abc", -7)]
    [InlineData("+5", 5)]
    [InlineData("0x1F", 31)]
    [InlineData("12.9", 12)]
    [InlineData("abc", 0)]
    [InlineData("99999999999", int.MaxValue)]
    public void UnityBuiltins_ParseIntFollowsJavaScriptForIntegerPrefixes(string text, int expected) =>
        Assert.Equal(expected, UnityScript.Lang.UnityBuiltins.parseInt(text));

    // ---- UnityRuntimeServices ----------------------------------------------------------------------

    [Fact]
    public void GetEnumerator_IteratesAnyEnumerable()
    {
        IEnumerator e = UnityScript.Lang.UnityRuntimeServices.GetEnumerator(new[] { "a", "b" });
        Assert.True(e.MoveNext());
        Assert.Equal("a", e.Current);
        Assert.True(e.MoveNext());
        Assert.Equal("b", e.Current);
        Assert.False(e.MoveNext());
    }

    [Fact]
    public void GetEnumerator_NullAndNonEnumerableThrow()
    {
        Assert.Throws<NullReferenceException>(() => UnityScript.Lang.UnityRuntimeServices.GetEnumerator(null));
        Assert.Throws<InvalidCastException>(() => UnityScript.Lang.UnityRuntimeServices.GetEnumerator(5));
    }

    [Fact]
    public void GetTypeOf_ReturnsRuntimeTypeOrNull()
    {
        Assert.Equal(typeof(string), UnityScript.Lang.UnityRuntimeServices.GetTypeOf("x"));
        Assert.Null(UnityScript.Lang.UnityRuntimeServices.GetTypeOf(null));
    }

    [Fact]
    public void Invoke_TypeTargetCallsStaticMethod_AsInMessengerUpdate()
    {
        // Messenger.Update calls DebugWatch.Add("Messenger", key, count) with a Type target.
        object result = UnityScript.Lang.UnityRuntimeServices.Invoke(
            typeof(StaticHost), "Add", new object[] { "Messenger", "key", 3 }, typeof(object));
        Assert.Equal("Messenger/key=3", result);
    }

    [Fact]
    public void Invoke_FallsBackToStaticTypeWhenInstanceHasNoMethod()
    {
        object result = UnityScript.Lang.UnityRuntimeServices.Invoke(new object(), "Tag", Array.Empty<object>(), typeof(StaticHost));
        Assert.Equal("tag", result);
    }

    [Fact]
    public void Invoke_PrefersInstanceMethodOverStaticFallback()
    {
        object result = UnityScript.Lang.UnityRuntimeServices.Invoke(new InstanceHost(), "Tag", Array.Empty<object>(), typeof(StaticHost));
        Assert.Equal("instance", result);
    }

    [Fact]
    public void Update_LeavesSnapshotEnumeratorAdvancing()
    {
        // iTween loops call Update(enumerator, component) after Destroy and then MoveNext; the snapshot must keep going.
        IEnumerator e = UnityScript.Lang.UnityRuntimeServices.GetEnumerator(new[] { 1, 2, 3 });
        Assert.True(e.MoveNext());
        UnityScript.Lang.UnityRuntimeServices.Update(e, "destroyed");
        Assert.True(e.MoveNext());
        Assert.Equal(2, e.Current);
    }

    [Fact]
    public void PropagateValueTypeChanges_WritesOnlyChangedMembers()
    {
        var holder = new Holder();
        object sameCamera = holder.Camera;
        var same = new UnityScript.Lang.UnityRuntimeServices.MemberValueTypeChange(holder, "Camera", sameCamera);
        UnityScript.Lang.UnityRuntimeServices.PropagateValueTypeChanges(new[] { same });
        Assert.Equal(0, holder.Writes);

        var replacement = new object();
        var change = new UnityScript.Lang.UnityRuntimeServices.MemberValueTypeChange(holder, "Camera", replacement);
        UnityScript.Lang.UnityRuntimeServices.PropagateValueTypeChanges(new[] { change });
        Assert.Same(replacement, holder.Camera);
        Assert.Equal(1, holder.Writes);
    }

    [Fact]
    public void PropagateValueTypeChanges_NullListIsNoOp() =>
        UnityScript.Lang.UnityRuntimeServices.PropagateValueTypeChanges(null);

    [Fact]
    public void MemberValueTypeChange_IsAValueTypeChangeArrayElement()
    {
        Type changeType = typeof(UnityScript.Lang.UnityRuntimeServices).GetNestedType("ValueTypeChange");
        Assert.NotNull(changeType);
        Assert.True(changeType.IsAssignableFrom(typeof(UnityScript.Lang.UnityRuntimeServices.MemberValueTypeChange)));
    }

    // ---- Fixtures -----------------------------------------------------------------------------------

    public class StaticHost
    {
        public static string Add(string who, string key, int count) => $"{who}/{key}={count}";

        public static string Tag() => "tag";
    }

    public class InstanceHost
    {
        public string Tag() => "instance";
    }

    public sealed class Holder
    {
        private object _camera = new object();

        public object Camera
        {
            get => _camera;
            set
            {
                _camera = value;
                Writes++;
            }
        }

        public int Writes { get; private set; }
    }
}
