using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine.Internal
{
    /// <summary>
    /// Registry of every live UnityEngine.Object keyed by instance id.
    /// Objects register in their constructor (or CreateClone) and unregister when destroyed.
    /// Used by Find*, FindObjectsOfType, Resources.FindObjectsOfTypeAll and by the runtime.
    /// Single-threaded: all engine code runs on the main thread.
    /// </summary>
    internal static class ObjectRegistry
    {
        private static readonly Dictionary<int, Object> s_ById = new Dictionary<int, Object>();
        private static int s_LastId;

        internal static int Register(Object o)
        {
            int id = ++s_LastId;
            s_ById[id] = o;
            return id;
        }

        internal static void Unregister(Object o)
        {
            s_ById.Remove(o.m_InstanceID);
        }

        internal static bool TryGet(int instanceId, out Object o)
        {
            return s_ById.TryGetValue(instanceId, out o);
        }

        /// <summary>Live objects in creation order (ascending instance id). Safe to mutate the scene while iterating.</summary>
        internal static List<Object> Snapshot()
        {
            var list = new List<Object>(s_ById.Values);
            list.Sort((a, b) => a.m_InstanceID.CompareTo(b.m_InstanceID));
            return list;
        }

        internal static List<T> OfType<T>() where T : Object
        {
            var list = new List<T>();
            foreach (Object o in Snapshot())
            {
                if (o is T t) list.Add(t);
            }
            return list;
        }
    }

    /// <summary>Resolves class names (used by AddComponent(string), ScriptableObject.CreateInstance(string)).</summary>
    internal static class TypeLookup
    {
        internal static Type Find(string name, Type requiredBase)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = asm.GetTypes(); }
                catch (ReflectionTypeLoadException ex) { types = ex.Types ?? new Type[0]; }
                catch (Exception) { continue; }

                foreach (Type t in types)
                {
                    if (t == null || t.IsAbstract || !requiredBase.IsAssignableFrom(t)) continue;
                    if (t.Name == name || t.FullName == name) return t;
                }
            }
            return null;
        }
    }
}
