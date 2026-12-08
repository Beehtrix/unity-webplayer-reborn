#nullable enable

using System;
using System.Collections.Generic;
using Uwp.Formats.Serialized;
using Uwp.Runtime.Player.Hydration;

namespace Uwp.Runtime.Player;

/// <summary>Result of one hydration pass.</summary>
/// <param name="FieldsSet">Fields assigned, including nested struct/class/list members.</param>
/// <param name="UnresolvedReferences">PPtrs that the resolver could not map to an object (left null).</param>
public readonly record struct HydrationStats(int FieldsSet, int UnresolvedReferences);

/// <summary>
/// Populates game MonoBehaviour/ScriptableObject serialized fields from TypeTree data, following Unity 2.x–4.x rules
/// (see <see cref="Hydration.FieldPlanner"/>). Never runs Awake/OnEnable and never throws: every problem is a warning
/// of the form "Type.field: reason".
/// </summary>
public sealed class MonoBehaviourHydrator : IFieldHydrator
{
    public void Populate(UnityEngine.Object target, TypeTreeObject data, SerializedFile file, IObjectResolver resolver, IList<string> warnings)
    {
        PopulateWithStats(target, data, file, resolver, warnings);
    }

    /// <summary>Same as <see cref="Populate"/>, also returning counters for diagnostics.</summary>
    public HydrationStats PopulateWithStats(UnityEngine.Object target, TypeTreeObject data, SerializedFile file, IObjectResolver resolver, IList<string> warnings)
    {
        if (target is null || data is null)
        {
            return default;
        }

        warnings ??= new List<string>();
        var ctx = new HydrationContext(file, resolver, warnings);
        Type type = target.GetType();
        try
        {
            ValueConverter.PopulateInstance(target, type, data, ctx, type.Name, depth: 0);
        }
        catch (Exception ex)
        {
            ctx.Warn($"{type.Name}: hydration aborted: {ex.Message}");
        }

        return new HydrationStats(ctx.FieldsSet, ctx.UnresolvedReferences);
    }
}
