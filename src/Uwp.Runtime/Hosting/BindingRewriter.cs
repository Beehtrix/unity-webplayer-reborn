#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Uwp.Runtime.Hosting;

/// <summary>What <see cref="BindingRewriter.Rewrite"/> changed in one assembly.</summary>
/// <param name="DelegateMembersRemoved">Delegate <c>BeginInvoke</c>/<c>EndInvoke</c> definitions removed from their delegate types.</param>
/// <param name="DelegateCallSitesRewritten">Call sites of those members retargeted to <see cref="BclCompat"/>.</param>
/// <param name="AppDomainCallSitesRewritten"><c>AppDomainSetup</c> accessor call sites retargeted to <see cref="BclCompat"/>.</param>
/// <param name="NativeImportsStubbed"><c>__Internal</c> P/Invokes replaced by managed stubs (<c>library!entry</c>).</param>
/// <param name="UnsupportedSites">Delegate call sites left unchanged because a signature could not be lowered.</param>
/// <param name="TypeRedirects">Type references retargeted to a <see cref="BclCompat"/> type (for example CrossAppDomainDelegate).</param>
public sealed record BindingRewriteReport(
    int DelegateMembersRemoved,
    int DelegateCallSitesRewritten,
    int AppDomainCallSitesRewritten,
    IReadOnlyList<string> NativeImportsStubbed,
    int UnsupportedSites,
    int TypeRedirects = 0)
{
    /// <summary>True when the assembly was changed.</summary>
    public bool Changed =>
        DelegateMembersRemoved + DelegateCallSitesRewritten + AppDomainCallSitesRewritten + TypeRedirects +
        NativeImportsStubbed.Count > 0;

    /// <summary>One-line description for the resolution log.</summary>
    public string Summary =>
        $"removed {DelegateMembersRemoved} delegate BeginInvoke/EndInvoke definitions; " +
        $"retargeted {DelegateCallSitesRewritten} delegate call sites, {AppDomainCallSitesRewritten} AppDomain call sites " +
        $"and {TypeRedirects} type references; stubbed {NativeImportsStubbed.Count} __Internal P/Invokes; " +
        $"{UnsupportedSites} unsupported sites left unchanged";
}

/// <summary>
/// Type facts gathered from every bundle assembly before rewriting, so call sites can be lowered without resolving
/// assemblies that are not on disk.
/// </summary>
public sealed class BindingTypeIndex
{
    private readonly HashSet<string> _delegates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _valueTypes = new(StringComparer.Ordinal);

    /// <summary>Indexes the type definitions of the given CLI images. Images that cannot be read are skipped.</summary>
    public static BindingTypeIndex FromImages(IEnumerable<byte[]> images)
    {
        ArgumentNullException.ThrowIfNull(images);
        var index = new BindingTypeIndex();
        foreach (byte[] data in images)
        {
            try
            {
                using var stream = new MemoryStream(data, writable: false);
                using AssemblyDefinition asm = AssemblyDefinition.ReadAssembly(stream, new ReaderParameters { InMemory = true, ReadSymbols = false });
                foreach (TypeDefinition type in asm.MainModule.GetTypes())
                {
                    index.Add(type);
                }
            }
            catch (Exception ex) when (ex is BadImageFormatException or ArgumentException or IOException)
            {
                // Not indexable; the rewriter leaves it unchanged as well.
            }
        }

        return index;
    }

    /// <summary>True if <paramref name="fullName"/> is a delegate type declared in the indexed images.</summary>
    public bool IsDelegate(string fullName) => _delegates.Contains(fullName);

    /// <summary>Value-type test: indexed bundle types first, then the host framework and the shim; null if unknown.</summary>
    public bool? IsValueType(string fullName)
    {
        if (_valueTypes.TryGetValue(fullName, out bool known))
        {
            return known;
        }

        return HostIsValueType(fullName);
    }

    private void Add(TypeDefinition type)
    {
        string name = type.FullName;
        bool isValue = type.IsValueType || type.BaseType?.FullName is "System.ValueType" or "System.Enum";
        _valueTypes[name] = isValue;
        if (type.BaseType?.FullName == "System.MulticastDelegate")
        {
            _delegates.Add(name);
        }
    }

    private static bool? HostIsValueType(string fullName)
    {
        string clr = fullName.Replace('/', '+');
        foreach (System.Reflection.Assembly host in new[]
                 {
                     typeof(object).Assembly,
                     typeof(BindingTypeIndex).Assembly,
                     typeof(UnityEngine.Object).Assembly,
                 })
        {
            Type? type = host.GetType(clr, throwOnError: false);
            if (type is not null)
            {
                return type.IsValueType;
            }
        }

        return null;
    }
}

/// <summary>
/// Load-time IL rewriting for the binding gaps between the game's .NET Framework-era BCL usage and .NET 10:
/// <list type="bullet">
/// <item>Delegate <c>BeginInvoke</c>/<c>EndInvoke</c> are runtime-implemented stubs that throw
/// <see cref="PlatformNotSupportedException"/> and cannot carry an IL body (the CLR rejects one). Their definitions are
/// removed and call sites are retargeted to <see cref="BclCompat.BeginInvoke"/> / <see cref="BclCompat.EndInvoke"/>.</item>
/// <item><c>AppDomainSetup.get/set_ApplicationBase</c> call sites are retargeted to <see cref="BclCompat"/>.</item>
/// <item><c>__Internal</c> P/Invokes become managed stubs that record the call and return the default value.</item>
/// </list>
/// Only the bytes given are changed; the bundle itself is never written.
/// </summary>
public static class BindingRewriter
{
    private const string AsyncCallbackName = "System.AsyncCallback";
    private const string ObjectName = "System.Object";
    private const string VoidName = "System.Void";

    /// <summary>
    /// Returns the rewritten image, or the original bytes when nothing needed changing. <paramref name="report"/>
    /// describes the changes.
    /// </summary>
    public static byte[] Rewrite(byte[] image, BindingTypeIndex index, out BindingRewriteReport report)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(index);

        using var input = new MemoryStream(image, writable: false);
        using AssemblyDefinition asm = AssemblyDefinition.ReadAssembly(input, new ReaderParameters { InMemory = true, ReadSymbols = false });
        ModuleDefinition module = asm.MainModule;

        int removed = 0;
        int delegateSites = 0;
        int appDomainSites = 0;
        int unsupported = 0;
        int redirects = 0;
        var stubbed = new List<string>();

        var types = new List<TypeDefinition>(module.GetTypes());

        // Call sites first: Cecil clears DeclaringType on a method removed from its type, and call-site lowering
        // needs the declaring delegate type of each BeginInvoke/EndInvoke reference.
        foreach (TypeDefinition type in types)
        {
            foreach (MethodDefinition method in type.Methods)
            {
                if (!method.HasBody)
                {
                    continue;
                }

                RedirectCompatTypes(module, method, ref redirects);
                RewriteCallSites(module, method, index, ref delegateSites, ref appDomainSites, ref unsupported);
            }
        }

        foreach (TypeDefinition type in types)
        {
            if (!index.IsDelegate(type.FullName))
            {
                continue;
            }

            for (int i = type.Methods.Count - 1; i >= 0; i--)
            {
                string name = type.Methods[i].Name;
                if (name is "BeginInvoke" or "EndInvoke")
                {
                    type.Methods.RemoveAt(i);
                    removed++;
                }
            }
        }

        foreach (TypeDefinition type in types)
        {
            foreach (MethodDefinition method in type.Methods)
            {
                if (method.IsPInvokeImpl && method.PInvokeInfo?.Module?.Name == "__Internal")
                {
                    stubbed.Add(StubNativeImport(module, method));
                }
            }
        }

        report = new BindingRewriteReport(removed, delegateSites, appDomainSites, stubbed, unsupported, redirects);
        if (!report.Changed)
        {
            return image;
        }

        using var output = new MemoryStream();
        asm.Write(output);
        return output.ToArray();
    }

    /// <summary>
    /// Mapping of removed BCL types to their compat stand-ins. A matching TypeReference is retargeted in place, so every
    /// member and signature in the module that names it follows.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, Type> RemovedTypes = new Dictionary<string, Type>(StringComparer.Ordinal)
    {
        ["System.CrossAppDomainDelegate"] = typeof(CrossAppDomainDelegate),
    };

    private static void RedirectCompatTypes(ModuleDefinition module, MethodDefinition method, ref int redirects)
    {
        foreach (Instruction ins in method.Body.Instructions)
        {
            switch (ins.Operand)
            {
                case TypeReference tr:
                    redirects += RedirectType(module, tr);
                    break;
                case MethodReference mr:
                    redirects += RedirectType(module, mr.DeclaringType);
                    foreach (ParameterDefinition p in mr.Parameters)
                    {
                        redirects += RedirectType(module, p.ParameterType);
                    }

                    redirects += RedirectType(module, mr.ReturnType);
                    break;
            }
        }
    }

    private static int RedirectType(ModuleDefinition module, TypeReference? type)
    {
        if (type is null || !RemovedTypes.TryGetValue(type.FullName, out Type? target))
        {
            return 0;
        }

        TypeReference imported = module.ImportReference(target);
        type.Namespace = imported.Namespace;
        type.Name = imported.Name;
        type.Scope = imported.Scope;
        return 1;
    }

    private static void RewriteCallSites(
        ModuleDefinition module,
        MethodDefinition method,
        BindingTypeIndex index,
        ref int delegateSites,
        ref int appDomainSites,
        ref int unsupported)
    {
        ILProcessor il = method.Body.GetILProcessor();
        foreach (Instruction ins in method.Body.Instructions.ToArray())
        {
            if (ins.Operand is not MethodReference mr)
            {
                continue;
            }

            string declaring = mr.DeclaringType is GenericInstanceType generic ? generic.ElementType.FullName : mr.DeclaringType.FullName;

            if (mr.Name is "BeginInvoke" or "EndInvoke" && index.IsDelegate(declaring))
            {
                bool ok = mr.Name == "BeginInvoke"
                    ? RewriteBeginInvoke(module, method, il, ins, mr, index)
                    : RewriteEndInvoke(module, il, ins, mr, index);
                if (ok)
                {
                    delegateSites++;
                }
                else
                {
                    unsupported++;
                }

                continue;
            }

            if (declaring == "System.AppDomainSetup" && mr.Name is "set_ApplicationBase" or "get_ApplicationBase")
            {
                System.Reflection.MethodInfo target = typeof(BclCompat).GetMethod(mr.Name == "set_ApplicationBase" ? nameof(BclCompat.SetApplicationBase) : nameof(BclCompat.GetApplicationBase))!;
                ins.OpCode = OpCodes.Call;
                ins.Operand = module.ImportReference(target);
                appDomainSites++;
            }
            else if (declaring == "System.AppDomain" && mr.Name == nameof(BclCompat.CreateDomain) && mr.Parameters.Count == 3)
            {
                // Same stack shape (string, reference, reference) -> AppDomain; the stub throws when executed.
                ins.OpCode = OpCodes.Call;
                ins.Operand = module.ImportReference(typeof(BclCompat).GetMethod(nameof(BclCompat.CreateDomain))!);
                appDomainSites++;
            }
            else if (declaring == "System.AppDomain" && mr.Name == nameof(BclCompat.DoCallBack) && mr.Parameters.Count == 1)
            {
                // Instance receiver plus one delegate argument maps onto the static (AppDomain, delegate) stub.
                ins.OpCode = OpCodes.Call;
                ins.Operand = module.ImportReference(typeof(BclCompat).GetMethod(nameof(BclCompat.DoCallBack))!);
                appDomainSites++;
            }
        }
    }

    /// <summary>
    /// Lowers <c>callvirt D::BeginInvoke(p1..pn, AsyncCallback, object)</c> to
    /// <c>BclCompat.BeginInvoke(D, object[]{p1..pn}, cb, state)</c>. The argument values are spilled to locals, boxed
    /// into an array, and the call instruction itself becomes the helper call.
    /// </summary>
    private static bool RewriteBeginInvoke(ModuleDefinition module, MethodDefinition method, ILProcessor il, Instruction ins, MethodReference mr, BindingTypeIndex index)
    {
        var ps = mr.Parameters;
        if (ps.Count < 2)
        {
            return false;
        }

        int n = ps.Count - 2;
        if (ps[n].ParameterType.FullName != AsyncCallbackName || ps[n + 1].ParameterType.FullName != ObjectName)
        {
            return false;
        }

        var boxed = new bool[n];
        for (int i = 0; i < n; i++)
        {
            bool? isValue = ParameterIsValueType(ps[i].ParameterType, index);
            if (isValue is null)
            {
                return false;
            }

            boxed[i] = isValue.Value;
        }

        MethodBody body = method.Body;
        var stateVar = new VariableDefinition(module.TypeSystem.Object);
        var callbackVar = new VariableDefinition(module.ImportReference(typeof(AsyncCallback)));
        body.Variables.Add(stateVar);
        body.Variables.Add(callbackVar);
        var argVars = new VariableDefinition[n];
        for (int i = 0; i < n; i++)
        {
            argVars[i] = new VariableDefinition(ps[i].ParameterType);
            body.Variables.Add(argVars[i]);
        }

        il.InsertBefore(ins, il.Create(OpCodes.Stloc, stateVar));
        il.InsertBefore(ins, il.Create(OpCodes.Stloc, callbackVar));
        for (int i = n - 1; i >= 0; i--)
        {
            il.InsertBefore(ins, il.Create(OpCodes.Stloc, argVars[i]));
        }

        il.InsertBefore(ins, il.Create(OpCodes.Ldc_I4, n));
        il.InsertBefore(ins, il.Create(OpCodes.Newarr, module.TypeSystem.Object));
        for (int i = 0; i < n; i++)
        {
            il.InsertBefore(ins, il.Create(OpCodes.Dup));
            il.InsertBefore(ins, il.Create(OpCodes.Ldc_I4, i));
            il.InsertBefore(ins, il.Create(OpCodes.Ldloc, argVars[i]));
            if (boxed[i])
            {
                il.InsertBefore(ins, il.Create(OpCodes.Box, ps[i].ParameterType));
            }

            il.InsertBefore(ins, il.Create(OpCodes.Stelem_Ref));
        }

        il.InsertBefore(ins, il.Create(OpCodes.Ldloc, callbackVar));
        il.InsertBefore(ins, il.Create(OpCodes.Ldloc, stateVar));

        ins.OpCode = OpCodes.Call;
        ins.Operand = module.ImportReference(typeof(BclCompat).GetMethod(nameof(BclCompat.BeginInvoke))!);
        return true;
    }

    /// <summary>
    /// Lowers <c>callvirt D::EndInvoke(IAsyncResult)</c> to <c>BclCompat.EndInvoke(D, IAsyncResult)</c> and converts the
    /// returned object to the declared return type (or pops it for void).
    /// </summary>
    private static bool RewriteEndInvoke(ModuleDefinition module, ILProcessor il, Instruction ins, MethodReference mr, BindingTypeIndex index)
    {
        TypeReference ret = mr.ReturnType;
        bool? retIsValue = null;
        bool needsConversion = ret.FullName is not (VoidName or ObjectName);
        if (needsConversion)
        {
            retIsValue = ParameterIsValueType(ret, index);
            if (retIsValue is null)
            {
                return false;
            }
        }

        ins.OpCode = OpCodes.Call;
        ins.Operand = module.ImportReference(typeof(BclCompat).GetMethod(nameof(BclCompat.EndInvoke))!);

        if (ret.FullName == VoidName)
        {
            il.InsertAfter(ins, il.Create(OpCodes.Pop));
        }
        else if (needsConversion)
        {
            il.InsertAfter(ins, retIsValue!.Value
                ? il.Create(OpCodes.Unbox_Any, ret)
                : il.Create(OpCodes.Castclass, ret));
        }

        return true;
    }

    private static bool? ParameterIsValueType(TypeReference type, BindingTypeIndex index)
    {
        if (type.IsByReference || type.IsPointer || type.IsGenericParameter)
        {
            return null;
        }

        if (type is ArrayType)
        {
            return false;
        }

        string name = type is GenericInstanceType generic ? generic.ElementType.FullName : type.FullName;
        return index.IsValueType(name);
    }

    /// <summary>
    /// Replaces a <c>__Internal</c> P/Invoke with a managed stub that calls <see cref="BclCompat.UnresolvedNative"/> and
    /// returns the default value of the declared return type. Returns the <c>library!entry</c> name.
    /// </summary>
    private static string StubNativeImport(ModuleDefinition module, MethodDefinition method)
    {
        string entry = method.PInvokeInfo?.EntryPoint ?? method.Name;
        method.PInvokeInfo = null;
        method.IsPInvokeImpl = false;
        method.ImplAttributes = MethodImplAttributes.IL | MethodImplAttributes.Managed;
        method.Body = new MethodBody(method) { InitLocals = true };

        ILProcessor il = method.Body.GetILProcessor();
        il.Append(il.Create(OpCodes.Ldstr, "__Internal"));
        il.Append(il.Create(OpCodes.Ldstr, entry));
        il.Append(il.Create(OpCodes.Call, module.ImportReference(typeof(BclCompat).GetMethod(nameof(BclCompat.UnresolvedNative))!)));

        if (method.ReturnType.FullName == VoidName)
        {
            il.Append(il.Create(OpCodes.Ret));
        }
        else
        {
            var local = new VariableDefinition(method.ReturnType);
            method.Body.Variables.Add(local);
            il.Append(il.Create(OpCodes.Ldloca_S, local));
            il.Append(il.Create(OpCodes.Initobj, method.ReturnType));
            il.Append(il.Create(OpCodes.Ldloc, local));
            il.Append(il.Create(OpCodes.Ret));
        }

        return "__Internal!" + entry;
    }
}
