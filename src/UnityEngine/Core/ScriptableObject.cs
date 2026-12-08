using System;
using UnityEngine.Internal;

namespace UnityEngine
{
    /// <summary>Data asset base class. Instances created here are marked as assets (not scene objects).</summary>
    public partial class ScriptableObject
    {
        public ScriptableObject()
        {
            m_IsAsset = true;
        }

        internal override string DefaultName()
        {
            return GetType().Name;
        }

        public static ScriptableObject CreateInstance(string className)
        {
            Type t = TypeLookup.Find(className, typeof(ScriptableObject));
            if (t == null)
            {
                Debug.LogError("ScriptableObject.CreateInstance: type '" + className + "' not found");
                return null;
            }
            return CreateInstance(t);
        }

        public static ScriptableObject CreateInstance(Type type)
        {
            if (type == null || !typeof(ScriptableObject).IsAssignableFrom(type))
            {
                throw new ArgumentException("CreateInstance: type must derive from ScriptableObject");
            }
            var so = (ScriptableObject)Activator.CreateInstance(type, true);
            so.m_IsAsset = true;
            return so;
        }

        public static T CreateInstance<T>() where T : ScriptableObject
        {
            return (T)CreateInstance(typeof(T));
        }
    }
}
