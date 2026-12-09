using System;
using System.Collections;
using Boo.Lang;
using Boo.Lang.Runtime;
using Xunit;

namespace Lang.Stubs.Tests;

/// <summary>Behaviour of the Boo.Lang.Runtime.RuntimeServices members the games call.</summary>
public class RuntimeServicesTests
{
    // Operator and member fixtures. Only the members used by the tests are declared.
    public sealed class Vec
    {
        public float X;
        public Vec(float x) => X = x;
        public static Vec operator *(Vec v, float f) => new Vec(v.X * f); // compiles to op_Multiply(Vec, float)
    }

    public sealed class Box
    {
        public long Size { get; set; }
        public int Fixed { get; } = 7;
        public int[] Items { get; } = { 10, 20, 30 };
        public string Label = "start";
        public int Add(int a, int b) => a + b;
        public string Add(string a, string b) => a + b;
        public static string Tag() => "static-tag";
        public static int Twice(int v) => v * 2;
        public int Count => Items.Length;
        public int Missing(int v) => v;
    }

    // ---- Coerce -------------------------------------------------------------------------------

    [Fact]
    public void Coerce_NullToReferenceType_IsNull() =>
        Assert.Null(RuntimeServices.Coerce(null, typeof(Box)));

    [Fact]
    public void Coerce_NullToValueType_Throws() =>
        Assert.Throws<InvalidCastException>(() => RuntimeServices.Coerce(null, typeof(int)));

    [Fact]
    public void Coerce_AlreadyAssignable_ReturnsSameObject()
    {
        var box = new Box();
        Assert.Same(box, RuntimeServices.Coerce(box, typeof(object)));
    }

    [Fact]
    public void Coerce_NumericWidening_ConvertsValue()
    {
        Assert.Equal(3.0, RuntimeServices.Coerce(3, typeof(double)));
        Assert.Equal(7L, RuntimeServices.Coerce(7, typeof(long)));
    }

    [Fact]
    public void Coerce_ToString_UsesInvariantText()
    {
        Assert.Equal("12", RuntimeServices.Coerce(12, typeof(string)));
        Assert.Equal("true", RuntimeServices.Coerce(true, typeof(string)));
    }

    [Fact]
    public void Coerce_ToEnumFromNameAndNumber()
    {
        Assert.Equal(DayOfWeek.Friday, RuntimeServices.Coerce("Friday", typeof(DayOfWeek)));
        Assert.Equal(DayOfWeek.Tuesday, RuntimeServices.Coerce(2, typeof(DayOfWeek)));
    }

    [Fact]
    public void Coerce_IncompatibleObject_Throws() =>
        Assert.Throws<InvalidCastException>(() => RuntimeServices.Coerce(new Box(), typeof(string[])));

    // ---- ToBool / unboxing --------------------------------------------------------------------

    [Theory]
    [InlineData(null, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData("", false)]
    [InlineData("0", true)]          // JavaScript truthiness: any non-empty string is true
    [InlineData(0, false)]
    [InlineData(3, true)]
    [InlineData(0.0, false)]
    [InlineData(double.NaN, false)]
    [InlineData(-0.5f, true)]
    public void ToBool_FollowsScriptTruthiness(object value, bool expected) =>
        Assert.Equal(expected, RuntimeServices.ToBool(value));

    [Fact]
    public void ToBool_ReferenceObject_IsTrue() => Assert.True(RuntimeServices.ToBool(new Box()));

    [Fact]
    public void UnboxInt32_NullIsZero_FloatsTruncateTowardZero()
    {
        Assert.Equal(0, RuntimeServices.UnboxInt32(null));
        Assert.Equal(3, RuntimeServices.UnboxInt32(3.9f));
        Assert.Equal(-3, RuntimeServices.UnboxInt32(-3.9));
        Assert.Equal(42, RuntimeServices.UnboxInt32(42L));
        Assert.Equal(12, RuntimeServices.UnboxInt32("12"));
    }

    [Fact]
    public void UnboxSingle_NullIsZero_NumbersConvert()
    {
        Assert.Equal(0f, RuntimeServices.UnboxSingle(null));
        Assert.Equal(2f, RuntimeServices.UnboxSingle(2));
        Assert.Equal(1.5f, RuntimeServices.UnboxSingle(1.5d));
    }

    // ---- String concatenation (op_Addition overloads) -----------------------------------------

    [Fact]
    public void OpAddition_ObjectThenString_ConcatenatesStringForms() =>
        Assert.Equal("1x", RuntimeServices.op_Addition((object)1, "x"));

    [Fact]
    public void OpAddition_StringThenObject_ConcatenatesStringForms() =>
        Assert.Equal("a2.5", RuntimeServices.op_Addition("a", (object)2.5));

    [Fact]
    public void OpAddition_StringThenString_Concatenates() =>
        Assert.Equal("ab", RuntimeServices.op_Addition("a", "b"));

    [Fact]
    public void OpAddition_NullPrintsAsNullAndBooleansLowercase()
    {
        Assert.Equal("nullx", RuntimeServices.op_Addition((object)null, "x"));
        Assert.Equal("v" + "true", RuntimeServices.op_Addition("v", (object)true));
    }

    // ---- Equality -----------------------------------------------------------------------------

    [Fact]
    public void EqualityOperator_NullsAreEqualOnlyToEachOther()
    {
        Assert.True(RuntimeServices.EqualityOperator(null, null));
        Assert.False(RuntimeServices.EqualityOperator(null, "x"));
        Assert.False(RuntimeServices.EqualityOperator(new Box(), null));
    }

    [Fact]
    public void EqualityOperator_NumbersCompareByValueAcrossTypes() =>
        Assert.True(RuntimeServices.EqualityOperator(1, 1.0));

    [Fact]
    public void EqualityOperator_StringsCompareOrdinal()
    {
        Assert.True(RuntimeServices.EqualityOperator("abc", "abc"));
        Assert.False(RuntimeServices.EqualityOperator("abc", "ABC"));
    }

    // ---- Operators by CLI name ----------------------------------------------------------------

    [Fact]
    public void InvokeBinaryOperator_IntegerComparison_ReturnsBool() =>
        Assert.Equal(true, RuntimeServices.InvokeBinaryOperator("op_GreaterThan", 5, 1));

    [Fact]
    public void InvokeBinaryOperator_IntegerArithmetic_StaysInt() =>
        Assert.Equal(5, RuntimeServices.InvokeBinaryOperator("op_Subtraction", 7, 2));

    [Fact]
    public void InvokeBinaryOperator_FloatOperand_PromotesToFloat() =>
        Assert.Equal(3f, RuntimeServices.InvokeBinaryOperator("op_Multiply", 2, 1.5f));

    [Fact]
    public void InvokeBinaryOperator_DoubleOperand_PromotesToDouble() =>
        Assert.Equal(0.5, RuntimeServices.InvokeBinaryOperator("op_Division", 1, 2.0));

    [Fact]
    public void InvokeBinaryOperator_BitwiseAndShift()
    {
        Assert.Equal(4, RuntimeServices.InvokeBinaryOperator("op_BitwiseAnd", 12, 6));
        Assert.Equal(8, RuntimeServices.InvokeBinaryOperator("op_LeftShift", 1, 3));
    }

    [Fact]
    public void InvokeBinaryOperator_AdditionWithString_ConcatenatesEvenWhenNumeric() =>
        Assert.Equal("a1", RuntimeServices.InvokeBinaryOperator("op_Addition", "a", 1));

    [Fact]
    public void InvokeBinaryOperator_UserDefinedOperator_IsInvoked()
    {
        object result = RuntimeServices.InvokeBinaryOperator("op_Multiply", new Vec(2f), 3f);
        Assert.Equal(6f, Assert.IsType<Vec>(result).X);
    }

    [Fact]
    public void InvokeBinaryOperator_StringOrdering_CompareOrdinal() =>
        Assert.Equal(true, RuntimeServices.InvokeBinaryOperator("op_LessThan", "a", "b"));

    [Fact]
    public void InvokeBinaryOperator_EqualityNames()
    {
        Assert.Equal(true, RuntimeServices.InvokeBinaryOperator("op_Equality", null, null));
        Assert.Equal(false, RuntimeServices.InvokeBinaryOperator("op_Inequality", null, null));
    }

    [Fact]
    public void InvokeBinaryOperator_UnknownPair_Throws() =>
        Assert.Throws<InvalidOperationException>(() => RuntimeServices.InvokeBinaryOperator("op_Subtraction", new Box(), new Box()));

    // ---- Properties ---------------------------------------------------------------------------

    [Fact]
    public void GetProperty_ReadsPropertyThenField()
    {
        var box = new Box { Size = 9 };
        Assert.Equal(9L, RuntimeServices.GetProperty(box, "Size"));
        Assert.Equal("start", RuntimeServices.GetProperty(box, "Label"));
    }

    [Fact]
    public void SetProperty_ConvertsToMemberTypeAndReturnsValue()
    {
        var box = new Box();
        object returned = RuntimeServices.SetProperty(box, "Size", 5);
        Assert.Equal(5, returned);
        Assert.Equal(5L, box.Size);
    }

    [Fact]
    public void SetProperty_ReadOnlyMember_Throws()
    {
        var box = new Box();
        Assert.Throws<MissingMemberException>(() => RuntimeServices.SetProperty(box, "Fixed", 1));
    }

    [Fact]
    public void GetProperty_MissingMember_Throws() =>
        Assert.Throws<MissingMemberException>(() => RuntimeServices.GetProperty(new Box(), "NoSuchThing"));

    [Fact]
    public void Hash_KeysReadAndWriteAsProperties()
    {
        var hash = new Hash();
        hash["key"] = "value";
        Assert.Equal("value", RuntimeServices.GetProperty(hash, "key"));
        Assert.Null(RuntimeServices.GetProperty(hash, "absent"));

        RuntimeServices.SetProperty(hash, "other", 2);
        Assert.Equal(2, hash["other"]);
    }

    [Fact]
    public void GetProperty_OnNull_Throws() =>
        Assert.Throws<NullReferenceException>(() => RuntimeServices.GetProperty(null, "x"));

    // ---- Indexing (GetSlice) and array index normalisation ------------------------------------

    [Fact]
    public void GetSlice_EmptyNameIndexesTheTargetDirectly()
    {
        Assert.Equal("b", RuntimeServices.GetSlice("abc", string.Empty, new object[] { 1 }));
        Assert.Equal(30, RuntimeServices.GetSlice(new object[] { 10, 20, 30 }, string.Empty, new object[] { -1 }));
    }

    [Fact]
    public void GetSlice_NamedMemberIsIndexed()
    {
        var box = new Box();
        Assert.Equal(20, RuntimeServices.GetSlice(box, "Items", new object[] { 1 }));
    }

    [Fact]
    public void GetSlice_HashKeyLookup_MissingKeyIsNull()
    {
        var hash = new Hash { ["config"] = "on" };
        Assert.Equal("on", RuntimeServices.GetSlice(hash, string.Empty, new object[] { "config" }));
        Assert.Null(RuntimeServices.GetSlice(hash, string.Empty, new object[] { "absent" }));
    }

    [Fact]
    public void NormalizeArrayIndex_NegativeCountsFromEnd()
    {
        var items = new object[3];
        Assert.Equal(2, RuntimeServices.NormalizeArrayIndex(items, -1));
        Assert.Equal(1, RuntimeServices.NormalizeArrayIndex(items, 1));
        Assert.Throws<NullReferenceException>(() => RuntimeServices.NormalizeArrayIndex(null, 0));
    }

    // ---- Invoke -------------------------------------------------------------------------------

    [Fact]
    public void Invoke_ChoosesOverloadByRuntimeArgumentTypes()
    {
        var box = new Box();
        Assert.Equal(5, RuntimeServices.Invoke(box, "Add", new object[] { 2, 3 }));
        Assert.Equal("ab", RuntimeServices.Invoke(box, "Add", new object[] { "a", "b" }));
    }

    [Fact]
    public void Invoke_TypeTargetCallsStaticMethod()
    {
        Assert.Equal("static-tag", RuntimeServices.Invoke(typeof(Box), "Tag", Array.Empty<object>()));
        Assert.Equal(8, RuntimeServices.Invoke(typeof(Box), "Twice", new object[] { 4 }));
    }

    [Fact]
    public void Invoke_NumericArgumentConvertsWhenNoExactOverload()
    {
        // Twice takes an int; a long argument has no exact match and reaches the parameter through the conversion pass.
        Assert.Equal(8, RuntimeServices.Invoke(typeof(Box), "Twice", new object[] { 4L }));
    }

    [Fact]
    public void Invoke_NoMatchingMethod_Throws() =>
        Assert.Throws<MissingMethodException>(() => RuntimeServices.Invoke(new Box(), "Missing", new object[] { "not an int" }));

    [Fact]
    public void Invoke_OnNull_Throws() =>
        Assert.Throws<NullReferenceException>(() => RuntimeServices.Invoke(null, "Add", new object[] { 1, 2 }));
}
