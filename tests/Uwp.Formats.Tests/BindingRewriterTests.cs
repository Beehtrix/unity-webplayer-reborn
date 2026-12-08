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

    [Fact]
    public void Rewrite_RefOutDelegate_PreservesMembersAndCountsUnsupported()
    {
        var asm = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("RefOutGame", new Version(1, 0, 0, 0)), "RefOutGame", ModuleKind.Dll);
        ModuleDefinition mod = asm.MainModule;
        TypeSystem ts = mod.TypeSystem;

        var fn = new TypeDefinition("Game", "RefFn",
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.AutoClass | TypeAttributes.Class,
            mod.ImportReference(typeof(MulticastDelegate)));
        mod.Types.Add(fn);
        const MethodAttributes rv = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.NewSlot | MethodAttributes.Virtual;

        var ctor = new MethodDefinition(".ctor",
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName,
            ts.Void) { ImplAttributes = MethodImplAttributes.Runtime | MethodImplAttributes.Managed };
        ctor.Parameters.Add(new ParameterDefinition(ts.Object));
        ctor.Parameters.Add(new ParameterDefinition(ts.IntPtr));
        fn.Methods.Add(ctor);

        var invoke = new MethodDefinition("Invoke", rv, ts.Void) { ImplAttributes = MethodImplAttributes.Runtime | MethodImplAttributes.Managed };
        invoke.Parameters.Add(new ParameterDefinition(new ByReferenceType(ts.Int32)));
        fn.Methods.Add(invoke);

        TypeReference asyncResult = mod.ImportReference(typeof(IAsyncResult));
        var begin = new MethodDefinition("BeginInvoke", rv, asyncResult) { ImplAttributes = MethodImplAttributes.Runtime | MethodImplAttributes.Managed };
        begin.Parameters.Add(new ParameterDefinition(new ByReferenceType(ts.Int32)));
        begin.Parameters.Add(new ParameterDefinition(mod.ImportReference(typeof(AsyncCallback))));
        begin.Parameters.Add(new ParameterDefinition(ts.Object));
        fn.Methods.Add(begin);

        var end = new MethodDefinition("EndInvoke", rv, ts.Void) { ImplAttributes = MethodImplAttributes.Runtime | MethodImplAttributes.Managed };
        end.Parameters.Add(new ParameterDefinition(new ByReferenceType(ts.Int32)));
        end.Parameters.Add(new ParameterDefinition(asyncResult));
        fn.Methods.Add(end);

        var caller = new TypeDefinition("Game", "Caller", TypeAttributes.Public | TypeAttributes.Class, ts.Object);
        mod.Types.Add(caller);
        var run = new MethodDefinition("Run", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, ts.Void);
        run.Parameters.Add(new ParameterDefinition(fn));
        run.Parameters.Add(new ParameterDefinition(new ByReferenceType(ts.Int32)));
        caller.Methods.Add(run);
        run.Body = new MethodBody(run);
        ILProcessor il = run.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Ldnull);
        il.Emit(OpCodes.Ldnull);
        il.Emit(OpCodes.Callvirt, begin);
        il.Emit(OpCodes.Callvirt, end);
        il.Emit(OpCodes.Ret);

        using var ms = new MemoryStream();
        asm.Write(ms);
        byte[] bytes = ms.ToArray();

        byte[] rewritten = BindingRewriter.Rewrite(bytes, BindingTypeIndex.FromImages(new[] { bytes }), out BindingRewriteReport report);

        Assert.Equal(2, report.UnsupportedSites);
        Assert.Equal(0, report.DelegateCallSitesRewritten);
        Assert.Equal(0, report.DelegateMembersRemoved);
        Assert.False(report.Changed);
        Assert.Same(bytes, rewritten);
    }

    [Fact]
    public void Rewrite_BranchToBeginInvokeAndTryCatchEndInvoke_ExecutesCleanly()
    {
        var asm = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("BranchGame", new Version(1, 0, 0, 0)), "BranchGame", ModuleKind.Dll);
        ModuleDefinition mod = asm.MainModule;
        TypeSystem ts = mod.TypeSystem;

        var fn = new TypeDefinition("Game", "Fn",
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.AutoClass | TypeAttributes.Class,
            mod.ImportReference(typeof(MulticastDelegate)));
        mod.Types.Add(fn);
        const MethodAttributes rv = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.NewSlot | MethodAttributes.Virtual;

        var ctor = new MethodDefinition(".ctor",
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName,
            ts.Void) { ImplAttributes = MethodImplAttributes.Runtime | MethodImplAttributes.Managed };
        ctor.Parameters.Add(new ParameterDefinition(ts.Object));
        ctor.Parameters.Add(new ParameterDefinition(ts.IntPtr));
        fn.Methods.Add(ctor);

        var invoke = new MethodDefinition("Invoke", rv, ts.Int32) { ImplAttributes = MethodImplAttributes.Runtime | MethodImplAttributes.Managed };
        invoke.Parameters.Add(new ParameterDefinition(ts.Int32));
        fn.Methods.Add(invoke);

        TypeReference asyncResult = mod.ImportReference(typeof(IAsyncResult));
        var begin = new MethodDefinition("BeginInvoke", rv, asyncResult) { ImplAttributes = MethodImplAttributes.Runtime | MethodImplAttributes.Managed };
        begin.Parameters.Add(new ParameterDefinition(ts.Int32));
        begin.Parameters.Add(new ParameterDefinition(mod.ImportReference(typeof(AsyncCallback))));
        begin.Parameters.Add(new ParameterDefinition(ts.Object));
        fn.Methods.Add(begin);

        var end = new MethodDefinition("EndInvoke", rv, ts.Int32) { ImplAttributes = MethodImplAttributes.Runtime | MethodImplAttributes.Managed };
        end.Parameters.Add(new ParameterDefinition(asyncResult));
        fn.Methods.Add(end);

        // Method with tight MaxStackSize=4, branch directly targeting BeginInvoke, and try/catch around EndInvoke.
        var host = new TypeDefinition("Game", "Branched", TypeAttributes.Public | TypeAttributes.Class, ts.Object);
        mod.Types.Add(host);
        var run = new MethodDefinition("Run", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, ts.Int32);
        run.Parameters.Add(new ParameterDefinition(fn));
        run.Parameters.Add(new ParameterDefinition(ts.Int32));
        host.Methods.Add(run);
        run.Body = new MethodBody(run) { MaxStackSize = 4, InitLocals = true };
        var resultVar = new VariableDefinition(ts.Int32);
        var arVar = new VariableDefinition(asyncResult);
        run.Body.Variables.Add(resultVar);
        run.Body.Variables.Add(arVar);
        ILProcessor il = run.Body.GetILProcessor();

        Instruction callBegin = il.Create(OpCodes.Callvirt, begin);
        Instruction tryStart = il.Create(OpCodes.Ldarg_0);
        Instruction callEnd = il.Create(OpCodes.Callvirt, end);
        Instruction storeRes = il.Create(OpCodes.Stloc, resultVar);
        Instruction retIns = il.Create(OpCodes.Ldloc, resultVar);
        Instruction catchStart = il.Create(OpCodes.Pop);
        Instruction leaveTry = il.Create(OpCodes.Leave_S, retIns);
        Instruction leaveCatch = il.Create(OpCodes.Leave_S, retIns);

        // Push receiver + args, branch directly to callBegin (skipping a nop).
        il.Append(il.Create(OpCodes.Ldarg_0));
        il.Append(il.Create(OpCodes.Ldarg_1));
        il.Append(il.Create(OpCodes.Ldnull));
        il.Append(il.Create(OpCodes.Ldnull));
        il.Append(il.Create(OpCodes.Br_S, callBegin));
        il.Append(il.Create(OpCodes.Nop));
        il.Append(callBegin);
        il.Append(il.Create(OpCodes.Stloc, arVar));
        // try { res = f.EndInvoke(ar); } catch (Exception) { res = -1; }
        il.Append(tryStart);
        il.Append(il.Create(OpCodes.Ldloc, arVar));
        il.Append(callEnd);
        il.Append(storeRes);
        il.Append(leaveTry);
        il.Append(catchStart);
        il.Append(il.Create(OpCodes.Ldc_I4_M1));
        il.Append(il.Create(OpCodes.Stloc, resultVar));
        il.Append(leaveCatch);
        il.Append(retIns);
        il.Append(il.Create(OpCodes.Ret));

        run.Body.ExceptionHandlers.Add(new ExceptionHandler(ExceptionHandlerType.Catch)
        {
            CatchType = mod.ImportReference(typeof(Exception)),
            TryStart = tryStart,
            TryEnd = catchStart,
            HandlerStart = catchStart,
            HandlerEnd = retIns,
        });

        using var ms = new MemoryStream();
        asm.Write(ms);
        byte[] bytes = ms.ToArray();

        byte[] rewritten = BindingRewriter.Rewrite(bytes, BindingTypeIndex.FromImages(new[] { bytes }), out BindingRewriteReport report);
        Assert.Equal(2, report.DelegateCallSitesRewritten);

        // Verify MaxStackSize was raised beyond the tight original 4 to cover the generated array-building IL.
        using (var checkStream = new MemoryStream(rewritten, writable: false))
        using (var checkAsm = AssemblyDefinition.ReadAssembly(checkStream))
        {
            MethodDefinition checkRun = checkAsm.MainModule.GetType("Game.Branched").Methods.Single(m => m.Name == "Run");
            Assert.True(checkRun.Body.MaxStackSize >= 5, $"Actual MaxStackSize: {checkRun.Body.MaxStackSize}");
        }

        var alc = new GameAssemblyLoadContext(new[] { ("Managed/BranchGame.dll", bytes) });
        Assert.Empty(ShimBindingChecker.CheckPrepared(alc.GameAssemblies).Failures);

        System.Reflection.Assembly loaded = alc.GameAssemblies.Single();
        Type loadedFn = loaded.GetType("Game.Fn")!;
        Delegate okTarget = Delegate.CreateDelegate(loadedFn, new Func<int, int>(x => x + 10), "Invoke");
        Delegate throwingTarget = Delegate.CreateDelegate(loadedFn, new Func<int, int>(_ => throw new InvalidOperationException("boom")), "Invoke");

        System.Reflection.MethodInfo runMethod = loaded.GetType("Game.Branched")!.GetMethod("Run")!;
        Assert.Equal(15, runMethod.Invoke(null, new object[] { okTarget, 5 }));
        Assert.Equal(-1, runMethod.Invoke(null, new object[] { throwingTarget, 5 }));
    }

    [Fact]
    public void Rewrite_FrameworkDelegateBeginEndInvoke_ExecutesSynchronously()
    {
        var asm = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("FrameworkDelGame", new Version(1, 0, 0, 0)), "FrameworkDelGame", ModuleKind.Dll);
        ModuleDefinition mod = asm.MainModule;
        TypeSystem ts = mod.TypeSystem;

        TypeReference openFunc = mod.ImportReference(typeof(Func<,>));
        var closedFunc = new GenericInstanceType(openFunc);
        closedFunc.GenericArguments.Add(ts.Int32);
        closedFunc.GenericArguments.Add(ts.Int32);

        TypeReference asyncResult = mod.ImportReference(typeof(IAsyncResult));
        var beginRef = new MethodReference("BeginInvoke", asyncResult, closedFunc) { HasThis = true };
        beginRef.Parameters.Add(new ParameterDefinition(openFunc.GenericParameters[0]));
        beginRef.Parameters.Add(new ParameterDefinition(mod.ImportReference(typeof(AsyncCallback))));
        beginRef.Parameters.Add(new ParameterDefinition(ts.Object));

        var endRef = new MethodReference("EndInvoke", openFunc.GenericParameters[1], closedFunc) { HasThis = true };
        endRef.Parameters.Add(new ParameterDefinition(asyncResult));

        var host = new TypeDefinition("Game", "FrameworkCalls", TypeAttributes.Public | TypeAttributes.Class, ts.Object);
        mod.Types.Add(host);
        var run = new MethodDefinition("Run", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, ts.Int32);
        run.Parameters.Add(new ParameterDefinition(closedFunc));
        run.Parameters.Add(new ParameterDefinition(ts.Int32));
        host.Methods.Add(run);
        run.Body = new MethodBody(run);
        ILProcessor il = run.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Ldnull);
        il.Emit(OpCodes.Ldnull);
        il.Emit(OpCodes.Callvirt, beginRef);
        il.Emit(OpCodes.Callvirt, endRef);
        il.Emit(OpCodes.Ret);

        using var ms = new MemoryStream();
        asm.Write(ms);
        byte[] bytes = ms.ToArray();

        var alc = new GameAssemblyLoadContext(new[] { ("Managed/FrameworkDelGame.dll", bytes) });
        Assert.Empty(ShimBindingChecker.CheckPrepared(alc.GameAssemblies).Failures);

        Func<int, int> fn = x => x * 3;
        object? result = alc.GameAssemblies.Single().GetType("Game.FrameworkCalls")!.GetMethod("Run")!.Invoke(null, new object[] { fn, 7 });
        Assert.Equal(21, result);
    }

    [Fact]
    public void Rewrite_CrossAppDomainDelegate_RedirectsFieldsSignaturesLocalsAndWrappedTypes()
    {
        var asm = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("CrossDomainGame", new Version(1, 0, 0, 0)), "CrossDomainGame", ModuleKind.Dll);
        ModuleDefinition mod = asm.MainModule;
        TypeSystem ts = mod.TypeSystem;

        var removedDel = new TypeReference("System", "CrossAppDomainDelegate", mod, ts.CoreLibrary);
        var arrayDel = new ArrayType(removedDel);
        var listOfDel = new GenericInstanceType(mod.ImportReference(typeof(System.Collections.Generic.List<>)));
        listOfDel.GenericArguments.Add(removedDel);

        var holder = new TypeDefinition("Game", "Holder", TypeAttributes.Public | TypeAttributes.Class, ts.Object);
        mod.Types.Add(holder);
        holder.Fields.Add(new FieldDefinition("Single", FieldAttributes.Public, removedDel));
        holder.Fields.Add(new FieldDefinition("Many", FieldAttributes.Public, arrayDel));
        holder.Fields.Add(new FieldDefinition("List", FieldAttributes.Public, listOfDel));

        var echo = new MethodDefinition("Echo", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, removedDel);
        echo.Parameters.Add(new ParameterDefinition(removedDel));
        holder.Methods.Add(echo);
        echo.Body = new MethodBody(echo) { InitLocals = true };
        var local = new VariableDefinition(removedDel);
        echo.Body.Variables.Add(local);
        ILProcessor il = echo.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Stloc, local);
        il.Emit(OpCodes.Ldloc, local);
        il.Emit(OpCodes.Ret);

        using var ms = new MemoryStream();
        asm.Write(ms);
        byte[] bytes = ms.ToArray();

        BindingRewriter.Rewrite(bytes, BindingTypeIndex.FromImages(new[] { bytes }), out BindingRewriteReport report);
        Assert.True(report.TypeRedirects >= 1);

        var alc = new GameAssemblyLoadContext(new[] { ("Managed/CrossDomainGame.dll", bytes) });
        Assert.Empty(ShimBindingChecker.CheckPrepared(alc.GameAssemblies).Failures);

        Type loadedHolder = alc.GameAssemblies.Single().GetType("Game.Holder")!;
        Assert.Equal(typeof(CrossAppDomainDelegate), loadedHolder.GetField("Single")!.FieldType);
        Assert.Equal(typeof(CrossAppDomainDelegate[]), loadedHolder.GetField("Many")!.FieldType);
        Assert.Equal(typeof(System.Collections.Generic.List<CrossAppDomainDelegate>), loadedHolder.GetField("List")!.FieldType);
        Assert.Equal(typeof(CrossAppDomainDelegate), loadedHolder.GetMethod("Echo")!.ReturnType);
    }

    [Fact]
    public void Rewrite_SameNamedTypesAcrossBundleAssemblies_DoNotCollide()
    {
        // AsmA defines Shared.Thing as a MulticastDelegate; AsmB defines Shared.Thing as a normal class with BeginInvoke().
        var asmA = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("AsmA", new Version(1, 0, 0, 0)), "AsmA", ModuleKind.Dll);
        var delType = new TypeDefinition("Shared", "Thing",
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.AutoClass | TypeAttributes.Class,
            asmA.MainModule.ImportReference(typeof(MulticastDelegate)));
        asmA.MainModule.Types.Add(delType);
        const MethodAttributes rv = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.NewSlot | MethodAttributes.Virtual;
        var delBegin = new MethodDefinition("BeginInvoke", rv, asmA.MainModule.ImportReference(typeof(IAsyncResult)))
        {
            ImplAttributes = MethodImplAttributes.Runtime | MethodImplAttributes.Managed,
        };
        delBegin.Parameters.Add(new ParameterDefinition(asmA.MainModule.ImportReference(typeof(AsyncCallback))));
        delBegin.Parameters.Add(new ParameterDefinition(asmA.MainModule.TypeSystem.Object));
        delType.Methods.Add(delBegin);

        var asmB = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("AsmB", new Version(1, 0, 0, 0)), "AsmB", ModuleKind.Dll);
        TypeSystem tsB = asmB.MainModule.TypeSystem;
        var classType = new TypeDefinition("Shared", "Thing", TypeAttributes.Public | TypeAttributes.Class, tsB.Object);
        asmB.MainModule.Types.Add(classType);
        var classBegin = new MethodDefinition("BeginInvoke", MethodAttributes.Public | MethodAttributes.HideBySig, tsB.Int32);
        classType.Methods.Add(classBegin);
        classBegin.Body = new MethodBody(classBegin);
        ILProcessor cIl = classBegin.Body.GetILProcessor();
        cIl.Emit(OpCodes.Ldc_I4, 77);
        cIl.Emit(OpCodes.Ret);

        using var msA = new MemoryStream();
        asmA.Write(msA);
        byte[] bytesA = msA.ToArray();

        using var msB = new MemoryStream();
        asmB.Write(msB);
        byte[] bytesB = msB.ToArray();

        BindingTypeIndex index = BindingTypeIndex.FromImages(new[] { bytesA, bytesB });

        BindingRewriter.Rewrite(bytesA, index, out BindingRewriteReport reportA);
        byte[] rewrittenB = BindingRewriter.Rewrite(bytesB, index, out BindingRewriteReport reportB);

        Assert.Equal(1, reportA.DelegateMembersRemoved);
        Assert.Equal(0, reportB.DelegateMembersRemoved);
        Assert.False(reportB.Changed);
        Assert.Same(bytesB, rewrittenB);
    }

    [Fact]
    public void Rewrite_NativeImportWithPointerReturnAndOutParameters_ZeroesOutAndReturnsNullPointer()
    {
        var asm = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("NativePtrGame", new Version(1, 0, 0, 0)), "NativePtrGame", ModuleKind.Dll);
        ModuleDefinition mod = asm.MainModule;
        TypeSystem ts = mod.TypeSystem;

        var native = new TypeDefinition("Game", "NativePtr", TypeAttributes.Public | TypeAttributes.Class, ts.Object);
        mod.Types.Add(native);
        var internalModule = new ModuleReference("__Internal");
        mod.ModuleReferences.Add(internalModule);

        // [DllImport("__Internal")] static extern void* GetPtr(out int count, out string label);
        var nativeFn = new MethodDefinition(
            "GetPtr",
            MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.PInvokeImpl,
            new PointerType(ts.Void))
        {
            ImplAttributes = MethodImplAttributes.PreserveSig,
            PInvokeInfo = new PInvokeInfo(PInvokeAttributes.CharSetAnsi, "GetPtr", internalModule),
        };
        nativeFn.Parameters.Add(new ParameterDefinition("count", ParameterAttributes.Out, new ByReferenceType(ts.Int32)));
        nativeFn.Parameters.Add(new ParameterDefinition("label", ParameterAttributes.Out, new ByReferenceType(ts.String)));
        native.Methods.Add(nativeFn);

        // Wrapper: sets count=99, label="stale", calls GetPtr(out count, out label), returns (ptr == null && count == 0 && label == null)
        var check = new MethodDefinition("Check", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, ts.Boolean);
        native.Methods.Add(check);
        check.Body = new MethodBody(check) { InitLocals = true };
        var countVar = new VariableDefinition(ts.Int32);
        var labelVar = new VariableDefinition(ts.String);
        var ptrVar = new VariableDefinition(ts.IntPtr);
        check.Body.Variables.Add(countVar);
        check.Body.Variables.Add(labelVar);
        check.Body.Variables.Add(ptrVar);
        ILProcessor il = check.Body.GetILProcessor();

        il.Emit(OpCodes.Ldc_I4, 99);
        il.Emit(OpCodes.Stloc, countVar);
        il.Emit(OpCodes.Ldstr, "stale");
        il.Emit(OpCodes.Stloc, labelVar);
        il.Emit(OpCodes.Ldloca, countVar);
        il.Emit(OpCodes.Ldloca, labelVar);
        il.Emit(OpCodes.Call, nativeFn);
        il.Emit(OpCodes.Conv_I);
        il.Emit(OpCodes.Stloc, ptrVar);

        Instruction fail = il.Create(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Ldloc, ptrVar);
        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Conv_I);
        il.Emit(OpCodes.Bne_Un_S, fail);
        il.Emit(OpCodes.Ldloc, countVar);
        il.Emit(OpCodes.Brtrue_S, fail);
        il.Emit(OpCodes.Ldloc, labelVar);
        il.Emit(OpCodes.Brtrue_S, fail);
        il.Emit(OpCodes.Ldc_I4_1);
        il.Emit(OpCodes.Ret);
        il.Append(fail);
        il.Emit(OpCodes.Ret);

        using var ms = new MemoryStream();
        asm.Write(ms);
        byte[] bytes = ms.ToArray();

        var alc = new GameAssemblyLoadContext(new[] { ("Managed/NativePtrGame.dll", bytes) });
        Assert.Empty(ShimBindingChecker.CheckPrepared(alc.GameAssemblies).Failures);

        object? ok = alc.GameAssemblies.Single().GetType("Game.NativePtr")!.GetMethod("Check")!.Invoke(null, Array.Empty<object>());
        Assert.Equal(true, ok);
    }

    [Fact]
    public void Rewrite_LdftnOnDelegateOrAppDomainMethod_IsNotTurnedIntoCall()
    {
        var asm = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("LdftnGame", new Version(1, 0, 0, 0)), "LdftnGame", ModuleKind.Dll);
        ModuleDefinition mod = asm.MainModule;
        TypeSystem ts = mod.TypeSystem;

        var fn = new TypeDefinition("Game", "Fn",
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.AutoClass | TypeAttributes.Class,
            mod.ImportReference(typeof(MulticastDelegate)));
        mod.Types.Add(fn);
        const MethodAttributes rv = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.NewSlot | MethodAttributes.Virtual;
        var begin = new MethodDefinition("BeginInvoke", rv, mod.ImportReference(typeof(IAsyncResult)))
        {
            ImplAttributes = MethodImplAttributes.Runtime | MethodImplAttributes.Managed,
        };
        begin.Parameters.Add(new ParameterDefinition(mod.ImportReference(typeof(AsyncCallback))));
        begin.Parameters.Add(new ParameterDefinition(ts.Object));
        fn.Methods.Add(begin);

        var appDomainSetup = new TypeReference("System", "AppDomainSetup", mod, ts.CoreLibrary);
        var setBaseRef = new MethodReference("set_ApplicationBase", ts.Void, appDomainSetup) { HasThis = true };
        setBaseRef.Parameters.Add(new ParameterDefinition(ts.String));

        var host = new TypeDefinition("Game", "Ptrs", TypeAttributes.Public | TypeAttributes.Class, ts.Object);
        mod.Types.Add(host);
        var getPtrs = new MethodDefinition("GetPtrs", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, ts.IntPtr);
        host.Methods.Add(getPtrs);
        getPtrs.Body = new MethodBody(getPtrs);
        ILProcessor il = getPtrs.Body.GetILProcessor();
        il.Emit(OpCodes.Ldftn, begin);
        il.Emit(OpCodes.Pop);
        il.Emit(OpCodes.Ldftn, setBaseRef);
        il.Emit(OpCodes.Ret);

        using var ms = new MemoryStream();
        asm.Write(ms);
        byte[] bytes = ms.ToArray();

        byte[] rewritten = BindingRewriter.Rewrite(bytes, BindingTypeIndex.FromImages(new[] { bytes }), out BindingRewriteReport report);

        Assert.Equal(1, report.UnsupportedSites);
        Assert.Equal(0, report.DelegateMembersRemoved);
        Assert.Equal(0, report.DelegateCallSitesRewritten);
        Assert.Equal(0, report.AppDomainCallSitesRewritten);
        Assert.Same(bytes, rewritten);
    }

    [Fact]
    public void BclCompat_NullReceiversThrowNullReferenceException()
    {
        System.Reflection.Assembly game = LoadGame(BuildGame());

        var callEx = Assert.Throws<System.Reflection.TargetInvocationException>(() =>
            game.GetType("Game.Calls")!.GetMethod("Run")!.Invoke(null, new object?[] { null, 1 }));
        Assert.IsType<NullReferenceException>(callEx.InnerException);

        var setupEx = Assert.Throws<System.Reflection.TargetInvocationException>(() =>
            game.GetType("Game.Setup")!.GetMethod("SetBase")!.Invoke(null, new object?[] { null, "/path" }));
        Assert.IsType<NullReferenceException>(setupEx.InnerException);

        Assert.Throws<NullReferenceException>(() => BclCompat.GetApplicationBase(null!));
        Assert.Throws<NullReferenceException>(() => BclCompat.DoCallBack(null!, () => { }));
        Assert.Throws<NullReferenceException>(() => BclCompat.EndInvoke(null!, BclCompat.BeginInvoke(new Action(() => { }), Array.Empty<object?>(), null, null)));
    }

    [Fact]
    public void BclCompat_ApplicationBaseAllowsNullAndEndInvokeChecksDelegateAndDisposesWaitHandle()
    {
        var setup = new object();
        BclCompat.SetApplicationBase(setup, "/games/a");
        Assert.Equal("/games/a", BclCompat.GetApplicationBase(setup));
        BclCompat.SetApplicationBase(setup, null);
        Assert.Null(BclCompat.GetApplicationBase(setup));

        Func<int> d1 = () => 1;
        Func<int> d2 = () => 2;
        IAsyncResult ar = BclCompat.BeginInvoke(d1, Array.Empty<object?>(), null, null);
        System.Threading.WaitHandle handle = ar.AsyncWaitHandle;
        Assert.True(handle.WaitOne(0));

        Assert.Throws<ArgumentException>(() => BclCompat.EndInvoke(d2, ar));
        Assert.Equal(1, BclCompat.EndInvoke(d1, ar));
        Assert.Throws<ObjectDisposedException>(() => handle.WaitOne(0));
    }
}
