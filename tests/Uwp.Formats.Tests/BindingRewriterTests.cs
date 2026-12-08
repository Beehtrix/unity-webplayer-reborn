#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Runtime.Loader;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Uwp.Runtime.Hosting;
using Xunit;
using MethodAttributes = Mono.Cecil.MethodAttributes;
using MethodImplAttributes = Mono.Cecil.MethodImplAttributes;
using PInvokeAttributes = Mono.Cecil.PInvokeAttributes;
using TypeAttributes = Mono.Cecil.TypeAttributes;

namespace Uwp.Formats.Tests;

/// <summary>
/// Tests for <see cref="BindingRewriter"/>: delegate BeginInvoke/EndInvoke, <c>__Internal</c> P/Invokes,
/// AppDomainSetup/AppDomain members. Fixtures are emitted in-process with Mono.Cecil.
/// </summary>
public class BindingRewriterTests
{
    private const string GameEntry = "Managed/Game.dll";

    /// <summary>
    /// Emits <c>Game.dll</c> with:
    /// <list type="bullet">
    /// <item><c>Game.Fn(int) : int</c>, a delegate with runtime-implemented Invoke/BeginInvoke/EndInvoke.</item>
    /// <item><c>Game.Impl.Twice(int) : int</c>, the delegate target.</item>
    /// <item><c>Game.Calls.Run(Fn, int) : int</c>, which calls <c>BeginInvoke</c> then <c>EndInvoke</c> on its argument.</item>
    /// <item><c>Game.Native.Call() : int</c>, which calls a <c>__Internal</c> P/Invoke <c>NativeFn</c>.</item>
    /// <item><c>Game.Setup.SetBase(object, string)</c>, which calls <c>AppDomainSetup.set_ApplicationBase</c>.</item>
    /// <item><c>Game.Domains.Make() : AppDomain</c>, which calls <c>AppDomain.CreateDomain(string, object, object)</c>.</item>
    /// </list>
    /// </summary>
    private static byte[] BuildGame()
    {
        var asm = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("Game", new Version(1, 0, 0, 0)), "Game", ModuleKind.Dll);
        ModuleDefinition mod = asm.MainModule;
        TypeSystem ts = mod.TypeSystem;

        // Delegate Fn(int) : int
        var fn = new TypeDefinition("Game", "Fn",
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.AutoClass | TypeAttributes.Class,
            mod.ImportReference(typeof(MulticastDelegate)));
        mod.Types.Add(fn);
        const MethodAttributes runtimeVirtual = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.NewSlot | MethodAttributes.Virtual;
        var ctor = new MethodDefinition(".ctor",
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName,
            ts.Void) { ImplAttributes = MethodImplAttributes.Runtime | MethodImplAttributes.Managed };
        ctor.Parameters.Add(new ParameterDefinition(ts.Object));
        ctor.Parameters.Add(new ParameterDefinition(ts.IntPtr));
        fn.Methods.Add(ctor);

        var invoke = new MethodDefinition("Invoke", runtimeVirtual, ts.Int32) { ImplAttributes = MethodImplAttributes.Runtime | MethodImplAttributes.Managed };
        invoke.Parameters.Add(new ParameterDefinition(ts.Int32));
        fn.Methods.Add(invoke);

        TypeReference asyncResult = mod.ImportReference(typeof(IAsyncResult));
        var begin = new MethodDefinition("BeginInvoke", runtimeVirtual, asyncResult) { ImplAttributes = MethodImplAttributes.Runtime | MethodImplAttributes.Managed };
        begin.Parameters.Add(new ParameterDefinition(ts.Int32));
        begin.Parameters.Add(new ParameterDefinition(mod.ImportReference(typeof(AsyncCallback))));
        begin.Parameters.Add(new ParameterDefinition(ts.Object));
        fn.Methods.Add(begin);

        var end = new MethodDefinition("EndInvoke", runtimeVirtual, ts.Int32) { ImplAttributes = MethodImplAttributes.Runtime | MethodImplAttributes.Managed };
        end.Parameters.Add(new ParameterDefinition(asyncResult));
        fn.Methods.Add(end);

        // Impl.Twice(int) : int
        var impl = new TypeDefinition("Game", "Impl", TypeAttributes.Public | TypeAttributes.Class, ts.Object);
        mod.Types.Add(impl);
        var twice = new MethodDefinition("Twice", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, ts.Int32);
        twice.Parameters.Add(new ParameterDefinition(ts.Int32));
        impl.Methods.Add(twice);
        twice.Body = new MethodBody(twice);
        ILProcessor tIl = twice.Body.GetILProcessor();
        tIl.Emit(OpCodes.Ldarg_0);
        tIl.Emit(OpCodes.Ldc_I4, 2);
        tIl.Emit(OpCodes.Mul);
        tIl.Emit(OpCodes.Ret);

        // Calls.Run(Fn f, int x) : int  =>  f.EndInvoke(f.BeginInvoke(x, null, null))
        var calls = new TypeDefinition("Game", "Calls", TypeAttributes.Public | TypeAttributes.Class, ts.Object);
        mod.Types.Add(calls);
        var run = new MethodDefinition("Run", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, ts.Int32);
        run.Parameters.Add(new ParameterDefinition(fn));
        run.Parameters.Add(new ParameterDefinition(ts.Int32));
        calls.Methods.Add(run);
        run.Body = new MethodBody(run);
        ILProcessor rIl = run.Body.GetILProcessor();
        rIl.Emit(OpCodes.Ldarg_0);
        rIl.Emit(OpCodes.Ldarg_0);
        rIl.Emit(OpCodes.Ldarg_1);
        rIl.Emit(OpCodes.Ldnull);
        rIl.Emit(OpCodes.Ldnull);
        rIl.Emit(OpCodes.Callvirt, begin);
        rIl.Emit(OpCodes.Callvirt, end);
        rIl.Emit(OpCodes.Ret);

        // Native.NativeFn() : int  [DllImport("__Internal")];  Native.Call() : int => NativeFn()
        var native = new TypeDefinition("Game", "Native", TypeAttributes.Public | TypeAttributes.Class, ts.Object);
        mod.Types.Add(native);
        var internalModule = new ModuleReference("__Internal");
        mod.ModuleReferences.Add(internalModule);
        var nativeFn = new MethodDefinition("NativeFn", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.PInvokeImpl, ts.Int32)
        {
            ImplAttributes = MethodImplAttributes.PreserveSig,
            PInvokeInfo = new PInvokeInfo(PInvokeAttributes.CharSetAnsi, "NativeFn", internalModule),
        };
        native.Methods.Add(nativeFn);
        var nativeCall = new MethodDefinition("Call", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, ts.Int32);
        native.Methods.Add(nativeCall);
        nativeCall.Body = new MethodBody(nativeCall);
        ILProcessor nIl = nativeCall.Body.GetILProcessor();
        nIl.Emit(OpCodes.Call, nativeFn);
        nIl.Emit(OpCodes.Ret);

        // Setup.SetBase(object setup, string value) => ((AppDomainSetup)setup).ApplicationBase = value
        var appDomainSetup = new TypeReference("System", "AppDomainSetup", mod, ts.CoreLibrary);
        var setSetBase = new MethodReference("set_ApplicationBase", ts.Void, appDomainSetup) { HasThis = true };
        setSetBase.Parameters.Add(new ParameterDefinition(ts.String));
        var setup = new TypeDefinition("Game", "Setup", TypeAttributes.Public | TypeAttributes.Class, ts.Object);
        mod.Types.Add(setup);
        var setBase = new MethodDefinition("SetBase", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, ts.Void);
        setBase.Parameters.Add(new ParameterDefinition(ts.Object));
        setBase.Parameters.Add(new ParameterDefinition(ts.String));
        setup.Methods.Add(setBase);
        setBase.Body = new MethodBody(setBase);
        ILProcessor sIl = setBase.Body.GetILProcessor();
        sIl.Emit(OpCodes.Ldarg_0);
        sIl.Emit(OpCodes.Ldarg_1);
        sIl.Emit(OpCodes.Callvirt, setSetBase);
        sIl.Emit(OpCodes.Ret);

        // Domains.Make() : AppDomain => AppDomain.CreateDomain("probe", null, null)
        var appDomain = new TypeReference("System", "AppDomain", mod, ts.CoreLibrary);
        var createDomain = new MethodReference("CreateDomain", appDomain, appDomain) { HasThis = false };
        createDomain.Parameters.Add(new ParameterDefinition(ts.String));
        createDomain.Parameters.Add(new ParameterDefinition(ts.Object));
        createDomain.Parameters.Add(new ParameterDefinition(ts.Object));
        var domains = new TypeDefinition("Game", "Domains", TypeAttributes.Public | TypeAttributes.Class, ts.Object);
        mod.Types.Add(domains);
        var make = new MethodDefinition("Make", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, appDomain);
        domains.Methods.Add(make);
        make.Body = new MethodBody(make);
        ILProcessor dIl = make.Body.GetILProcessor();
        dIl.Emit(OpCodes.Ldstr, "probe");
        dIl.Emit(OpCodes.Ldnull);
        dIl.Emit(OpCodes.Ldnull);
        dIl.Emit(OpCodes.Call, createDomain);
        dIl.Emit(OpCodes.Ret);

        using var stream = new MemoryStream();
        asm.Write(stream);
        return stream.ToArray();
    }

    private static byte[] BuildEmpty()
    {
        var asm = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("Plain", new Version(1, 0, 0, 0)), "Plain", ModuleKind.Dll);
        var type = new TypeDefinition("Plain", "Nothing", TypeAttributes.Public | TypeAttributes.Class, asm.MainModule.TypeSystem.Object);
        asm.MainModule.Types.Add(type);
        using var stream = new MemoryStream();
        asm.Write(stream);
        return stream.ToArray();
    }

    private static System.Reflection.Assembly LoadGame(byte[] bytes)
    {
        var alc = new GameAssemblyLoadContext(new[] { (GameEntry, bytes) });
        return alc.GameAssemblies.Single();
    }

    [Fact]
    public void Rewrite_RemovesDelegateAsyncMembersAndStubsNativeAndAppDomainMembers()
    {
        byte[] bytes = BuildGame();
        BindingTypeIndex index = BindingTypeIndex.FromImages(new[] { bytes });

        byte[] rewritten = BindingRewriter.Rewrite(bytes, index, out BindingRewriteReport report);

        Assert.NotSame(bytes, rewritten);
        Assert.True(report.Changed);
        Assert.Equal(2, report.DelegateMembersRemoved);
        Assert.Equal(2, report.DelegateCallSitesRewritten);
        Assert.Equal(0, report.UnsupportedSites);
        Assert.Equal(new[] { "__Internal!NativeFn" }, report.NativeImportsStubbed);
        Assert.Equal(2, report.AppDomainCallSitesRewritten); // set_ApplicationBase, CreateDomain
    }

    [Fact]
    public void Rewrite_PlainAssembly_ReturnsOriginalBytes()
    {
        byte[] bytes = BuildEmpty();

        byte[] result = BindingRewriter.Rewrite(bytes, BindingTypeIndex.FromImages(new[] { bytes }), out BindingRewriteReport report);

        Assert.Same(bytes, result);
        Assert.False(report.Changed);
    }

    [Fact]
    public void UnrewrittenGame_FailsPrepareOnDelegateAsyncMembers()
    {
        // Baseline: the raw IL loads in a plain context and the runtime's delegate BeginInvoke stub cannot be prepared.
        var raw = new AssemblyLoadContext("raw-probe", isCollectible: true);
        try
        {
            using var stream = new MemoryStream(BuildGame(), writable: false);
            System.Reflection.Assembly asm = raw.LoadFromStream(stream);

            PrepareReport report = ShimBindingChecker.CheckPrepared(new[] { asm });

            Assert.Contains(report.Failures, f => f.Member.Contains("BeginInvoke", StringComparison.Ordinal)
                && f.ExceptionType == "PlatformNotSupportedException");
        }
        finally
        {
            raw.Unload();
        }
    }

    [Fact]
    public void RewrittenGame_PreparesWithNoFailures()
    {
        var alc = new GameAssemblyLoadContext(new[] { (GameEntry, BuildGame()) });

        PrepareReport report = ShimBindingChecker.CheckPrepared(alc.GameAssemblies);

        Assert.Empty(report.Failures);
    }

    [Fact]
    public void RewrittenDelegateCall_RunsSynchronouslyThroughBclCompat()
    {
        System.Reflection.Assembly game = LoadGame(BuildGame());
        Type fn = game.GetType("Game.Fn")!;
        Assert.Null(fn.GetMethod("BeginInvoke"));
        Assert.Null(fn.GetMethod("EndInvoke"));

        Delegate target = Delegate.CreateDelegate(fn, game.GetType("Game.Impl")!.GetMethod("Twice")!);
        int before = BclCompat.BeginInvokeCalls;

        object? result = game.GetType("Game.Calls")!.GetMethod("Run")!.Invoke(null, new object[] { target, 21 });

        Assert.Equal(42, result);
        Assert.Equal(before + 1, BclCompat.BeginInvokeCalls);
    }

    [Fact]
    public void RewrittenNativeImport_ReturnsDefaultAndRecordsCall()
    {
        System.Reflection.Assembly game = LoadGame(BuildGame());

        object? result = game.GetType("Game.Native")!.GetMethod("Call")!.Invoke(null, Array.Empty<object>());

        Assert.Equal(0, result);
        Assert.Contains("__Internal!NativeFn", BclCompat.UnresolvedNativeEntries);
    }

    [Fact]
    public void RewrittenAppDomainSetupAccessor_StoresValueThroughBclCompat()
    {
        System.Reflection.Assembly game = LoadGame(BuildGame());
        var setup = new object();

        game.GetType("Game.Setup")!.GetMethod("SetBase")!.Invoke(null, new object[] { setup, "/games/probe" });

        Assert.Equal("/games/probe", BclCompat.GetApplicationBase(setup));
    }

    [Fact]
    public void RewrittenAppDomainCreate_BindsAndThrowsWhenExecuted()
    {
        System.Reflection.Assembly game = LoadGame(BuildGame());

        var ex = Assert.Throws<System.Reflection.TargetInvocationException>(() =>
            game.GetType("Game.Domains")!.GetMethod("Make")!.Invoke(null, Array.Empty<object>()));

        Assert.IsType<PlatformNotSupportedException>(ex.InnerException);
    }

    [Fact]
    public void Alc_LogsRewriteAndCompatAliasDecisions()
    {
        var alc = new GameAssemblyLoadContext(new[] { (GameEntry, BuildGame()) });
        System.Reflection.Assembly game = alc.GameAssemblies.Single();
        game.GetType("Game.Native")!.GetMethod("Call")!.Invoke(null, Array.Empty<object>());

        Assert.Contains(alc.ResolutionLog, r => r.Decision == AssemblyResolutionDecision.BindingRewritten
            && r.Requested == GameEntry && r.Reason.Contains("stubbed 1 __Internal", StringComparison.Ordinal));
        Assert.Contains(alc.ResolutionLog, r => r.Decision == AssemblyResolutionDecision.CompatAlias);
    }
}
