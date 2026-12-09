using System;
using System.Collections;
using System.Collections.Generic;
using Boo.Lang;
using Xunit;

namespace Lang.Stubs.Tests;

/// <summary>
/// The generator base classes, exercised the way compiled generator bodies use them: a derived enumerator overrides
/// MoveNext, switches on <c>_state</c>, and yields through <c>Yield(state, value)</c>.
/// </summary>
public class GeneratorTests
{
    /// <summary>Shaped like compiled code: <c>yield 10; yield 20;</c>.</summary>
    private sealed class TwoValues : GenericGeneratorEnumerator<int>
    {
        public override bool MoveNext()
        {
            switch (_state)
            {
                case 0:
                    return Yield(1, 10);
                case 1:
                    return Yield(2, 20);
                default:
                    return false;
            }
        }
    }

    private sealed class TwoValuesGenerator : GenericGenerator<int>
    {
        public override IEnumerator<int> GetEnumerator() => new TwoValues();
    }

    [Fact]
    public void Enumerator_YieldsValuesInOrderThenFinishes()
    {
        IEnumerator<int> e = new TwoValues();
        Assert.True(e.MoveNext());
        Assert.Equal(10, e.Current);
        Assert.True(e.MoveNext());
        Assert.Equal(20, e.Current);
        Assert.False(e.MoveNext());
    }

    [Fact]
    public void Enumerator_NonGenericCurrentBoxesTheYieldedValue()
    {
        IEnumerator e = new TwoValues();
        e.MoveNext();
        Assert.Equal(10, e.Current);
    }

    [Fact]
    public void Enumerator_ResetIsNotSupported() =>
        Assert.Throws<NotSupportedException>(() => ((IEnumerator)new TwoValues()).Reset());

    [Fact]
    public void Enumerator_DisposeIsSafe()
    {
        using IDisposable d = new TwoValues();
        Assert.NotNull(d);
    }

    [Fact]
    public void Yield_RecordsStateAndValue()
    {
        var e = new TwoValues();
        e.MoveNext();
        Assert.Equal(1, e.StateForTest());
    }

    [Fact]
    public void Generator_GetEnumeratorReturnsAFreshEnumerator()
    {
        var generator = new TwoValuesGenerator();
        IEnumerator<int> first = generator.GetEnumerator();
        IEnumerator<int> second = generator.GetEnumerator();
        Assert.NotSame(first, second);
        Assert.True(first.MoveNext());
        Assert.Equal(10, first.Current);
        Assert.True(second.MoveNext());
        Assert.Equal(10, second.Current);
    }

    [Fact]
    public void Generator_IsEnumerableNonGenerically()
    {
        IEnumerable generator = new TwoValuesGenerator();
        IEnumerator e = generator.GetEnumerator();
        Assert.True(e.MoveNext());
        Assert.Equal(10, e.Current);
    }

    [Fact]
    public void Enumerator_ClosesOverUnityWaitTypes()
    {
        // The bundled games instantiate the enumerator over UnityEngine.WaitForSeconds and Coroutine; the open generic must accept them.
        Type wait = typeof(Boo.Lang.GenericGeneratorEnumerator<>).MakeGenericType(typeof(UnityEngine.WaitForSeconds));
        Type coroutine = typeof(Boo.Lang.GenericGeneratorEnumerator<>).MakeGenericType(typeof(UnityEngine.Coroutine));
        Assert.True(typeof(IEnumerator).IsAssignableFrom(wait));
        Assert.True(typeof(IEnumerator).IsAssignableFrom(coroutine));
    }

    [Fact]
    public void Hash_IsAHashtable()
    {
        var hash = new Hash();
        hash["k"] = 1;
        Assert.IsAssignableFrom<System.Collections.Hashtable>(hash);
        Assert.Equal(1, hash["k"]);
    }

    [Fact]
    public void DuckTypedAttribute_IsAnAttribute() =>
        Assert.True(typeof(Attribute).IsAssignableFrom(typeof(DuckTypedAttribute)));
}

/// <summary>Test-only access to the protected <c>_state</c> field.</summary>
internal static class GeneratorTestExtensions
{
    public static int StateForTest(this object enumerator) =>
        (int)enumerator.GetType().BaseType.GetField("_state", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
            .GetValue(enumerator);
}
