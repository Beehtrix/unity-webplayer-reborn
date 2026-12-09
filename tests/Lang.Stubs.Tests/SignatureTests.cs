using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Lang.Stubs.Tests;

/// <summary>
/// Pins the stub surface to the exact MemberRefs the bundled games reference (paper-moon and tron, dumped from their
/// game assemblies with Mono.Cecil). Binding is by signature: name, parameter types, return type, and the field type.
/// </summary>
public class SignatureTests
{
    private static Assembly Boo => typeof(Boo.Lang.DuckTypedAttribute).Assembly;
    private static Assembly UnityScript => typeof(UnityScript.Lang.Array).Assembly;

    /// <summary>One MemberRef: owner type, member name, return type, parameter types. Generic parameter T is written "!0".</summary>
    public sealed record Ref(string Owner, string Name, string Returns, params string[] Parameters)
    {
        public override string ToString() => $"{Owner}::{Name}({string.Join(", ", Parameters)}) -> {Returns}";
    }

    public static TheoryData<Ref> BooRefs => Data(
        new Ref("Boo.Lang.DuckTypedAttribute", ".ctor", "System.Void"),
        new Ref("Boo.Lang.GenericGenerator`1", ".ctor", "System.Void"),
        new Ref("Boo.Lang.GenericGeneratorEnumerator`1", ".ctor", "System.Void"),
        new Ref("Boo.Lang.GenericGeneratorEnumerator`1", "Yield", "System.Boolean", "System.Int32", "!0"),
        new Ref("Boo.Lang.Hash", ".ctor", "System.Void"),
        new Ref("Boo.Lang.Runtime.RuntimeServices", "Coerce", "System.Object", "System.Object", "System.Type"),
        new Ref("Boo.Lang.Runtime.RuntimeServices", "EqualityOperator", "System.Boolean", "System.Object", "System.Object"),
        new Ref("Boo.Lang.Runtime.RuntimeServices", "GetProperty", "System.Object", "System.Object", "System.String"),
        new Ref("Boo.Lang.Runtime.RuntimeServices", "GetSlice", "System.Object", "System.Object", "System.String", "System.Object[]"),
        new Ref("Boo.Lang.Runtime.RuntimeServices", "Invoke", "System.Object", "System.Object", "System.String", "System.Object[]"),
        new Ref("Boo.Lang.Runtime.RuntimeServices", "InvokeBinaryOperator", "System.Object", "System.String", "System.Object", "System.Object"),
        new Ref("Boo.Lang.Runtime.RuntimeServices", "NormalizeArrayIndex", "System.Int32", "System.Array", "System.Int32"),
        new Ref("Boo.Lang.Runtime.RuntimeServices", "SetProperty", "System.Object", "System.Object", "System.String", "System.Object"),
        new Ref("Boo.Lang.Runtime.RuntimeServices", "ToBool", "System.Boolean", "System.Object"),
        new Ref("Boo.Lang.Runtime.RuntimeServices", "UnboxInt32", "System.Int32", "System.Object"),
        new Ref("Boo.Lang.Runtime.RuntimeServices", "UnboxSingle", "System.Single", "System.Object"),
        new Ref("Boo.Lang.Runtime.RuntimeServices", "op_Addition", "System.String", "System.Object", "System.String"),
        new Ref("Boo.Lang.Runtime.RuntimeServices", "op_Addition", "System.String", "System.String", "System.Object"),
        new Ref("Boo.Lang.Runtime.RuntimeServices", "op_Addition", "System.String", "System.String", "System.String"));

    public static TheoryData<Ref> UnityScriptRefs => Data(
        new Ref("UnityScript.Lang.Array", ".ctor", "System.Void"),
        new Ref("UnityScript.Lang.Array", ".ctor", "System.Void", "System.Collections.IEnumerable"),
        new Ref("UnityScript.Lang.Array", "Add", "System.Void", "System.Object"),
        new Ref("UnityScript.Lang.Array", "Push", "System.Int32", "System.Object"),
        new Ref("UnityScript.Lang.Array", "push", "System.Int32", "System.Object"),
        new Ref("UnityScript.Lang.Array", "Pop", "System.Object"),
        new Ref("UnityScript.Lang.Array", "Unshift", "System.Int32", "System.Object", "System.Object[]"),
        new Ref("UnityScript.Lang.Array", "Remove", "System.Void", "System.Object"),
        new Ref("UnityScript.Lang.Array", "Sort", "UnityScript.Lang.Array"),
        new Ref("UnityScript.Lang.Array", "ToBuiltin", "System.Array", "System.Type"),
        new Ref("UnityScript.Lang.Array", "get_Item", "System.Object", "System.Int32"),
        new Ref("UnityScript.Lang.Array", "set_Item", "System.Void", "System.Int32", "System.Object"),
        new Ref("UnityScript.Lang.Array", "get_length", "System.Int32"),
        new Ref("UnityScript.Lang.Extensions", "get_length", "System.Int32", "System.Array"),
        new Ref("UnityScript.Lang.Extensions", "get_length", "System.Int32", "System.String"),
        new Ref("UnityScript.Lang.UnityBuiltins", "parseInt", "System.Int32", "System.String"),
        new Ref("UnityScript.Lang.UnityRuntimeServices", "GetEnumerator", "System.Collections.IEnumerator", "System.Object"),
        new Ref("UnityScript.Lang.UnityRuntimeServices", "GetTypeOf", "System.Type", "System.Object"),
        new Ref("UnityScript.Lang.UnityRuntimeServices", "Invoke", "System.Object", "System.Object", "System.String", "System.Object[]", "System.Type"),
        new Ref("UnityScript.Lang.UnityRuntimeServices", "Update", "System.Void", "System.Collections.IEnumerator", "System.Object"),
        new Ref("UnityScript.Lang.UnityRuntimeServices", "PropagateValueTypeChanges", "System.Void", "UnityScript.Lang.UnityRuntimeServices+ValueTypeChange[]"),
        new Ref("UnityScript.Lang.UnityRuntimeServices+MemberValueTypeChange", ".ctor", "System.Void", "System.Object", "System.String", "System.Object"));

    [Fact]
    public void StubAssemblyIdentitiesMatchTheGameReferences()
    {
        // Games reference Boo.Lang 2.0.0.0 and UnityScript.Lang 1.0.0.0; the loader returns these objects for those names.
        Assert.Equal("Boo.Lang", Boo.GetName().Name);
        Assert.Equal(new Version(2, 0, 0, 0), Boo.GetName().Version);
        Assert.Equal("UnityScript.Lang", UnityScript.GetName().Name);
        Assert.Equal(new Version(1, 0, 0, 0), UnityScript.GetName().Version);
    }

    [Theory]
    [MemberData(nameof(BooRefs))]
    public void BooMemberRefBindsWithExactSignature(Ref r) => AssertBinds(Boo, r);

    [Theory]
    [MemberData(nameof(UnityScriptRefs))]
    public void UnityScriptMemberRefBindsWithExactSignature(Ref r) => AssertBinds(UnityScript, r);

    [Fact]
    public void GeneratorStateFieldIsProtectedInt32()
    {
        // Compiled generator bodies load GenericGeneratorEnumerator<T>._state directly, so it must be an accessible Int32 field.
        Type open = Boo.GetType("Boo.Lang.GenericGeneratorEnumerator`1", throwOnError: true);
        FieldInfo state = open.GetField("_state", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.NotNull(state);
        Assert.Equal(typeof(int), state.FieldType);
        Assert.True(state.IsFamily, "_state must be protected so derived generator bodies can read it.");
    }

    private static void AssertBinds(Assembly asm, Ref r)
    {
        Type owner = ResolveType(asm, r.Owner);
        Type[] parameters = r.Parameters.Select(p => ResolveParameter(owner, p, asm)).ToArray();

        if (r.Name == ".ctor")
        {
            ConstructorInfo ctor = owner.GetConstructor(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, parameters, null);
            Assert.True(ctor is not null, $"missing constructor: {r}");
            return;
        }

        if (r.Parameters.Length == 0 && owner.GetField(r.Name) is FieldInfo field0)
        {
            Assert.Equal(ResolveType(asm, r.Returns), field0.FieldType);
            return;
        }

        MethodInfo method = owner.GetMethod(
            r.Name,
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static,
            null,
            parameters,
            null);
        Assert.True(method is not null, $"missing method: {r}");
        Assert.Equal(ResolveParameter(owner, r.Returns, asm), method.ReturnType);
    }

    /// <summary>Reads the game-side name, handling generic arity ("`1") and nested types ("+").</summary>
    private static Type ResolveType(Assembly asm, string name)
    {
        Type type = asm.GetType(name) ?? Type.GetType(name) ?? typeof(object).Assembly.GetType(name);
        if (type is null)
        {
            type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).FirstOrDefault(t => t is not null);
        }

        Assert.True(type is not null, $"type not found: {name}");
        return type;
    }

    /// <summary>Resolves one parameter or return name; "!0" is the owner's generic argument, "T[]" an array of T.</summary>
    private static Type ResolveParameter(Type owner, string name, Assembly asm)
    {
        if (name == "!0")
        {
            return owner.GetGenericArguments()[0];
        }

        if (name.EndsWith("[]", StringComparison.Ordinal))
        {
            return ResolveParameter(owner, name[..^2], asm).MakeArrayType();
        }

        return name switch
        {
            "System.Void" => typeof(void),
            "System.Object" => typeof(object),
            "System.String" => typeof(string),
            "System.Int32" => typeof(int),
            "System.Single" => typeof(float),
            "System.Boolean" => typeof(bool),
            "System.Array" => typeof(Array),
            "System.Type" => typeof(Type),
            "System.Collections.IEnumerable" => typeof(IEnumerable),
            "System.Collections.IEnumerator" => typeof(IEnumerator),
            _ => ResolveType(asm, name),
        };
    }

    private static TheoryData<Ref> Data(params Ref[] refs)
    {
        var data = new TheoryData<Ref>();
        foreach (Ref r in refs)
        {
            data.Add(r);
        }

        return data;
    }
}
