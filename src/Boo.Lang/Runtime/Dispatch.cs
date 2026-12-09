using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Boo.Lang.Runtime
{
    /// <summary>
    /// Reflection-based member lookup and argument conversion shared by <see cref="RuntimeServices"/> and the
    /// UnityScript stub. Overload selection tries exact assignability first, then numeric and enum conversions.
    /// </summary>
    internal static class Dispatch
    {
        internal const BindingFlags Members = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
        internal const BindingFlags StaticMembers = BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy;

        /// <summary>True for null and for a destroyed Unity object (Unity compares those equal to null).</summary>
        internal static bool IsNull(object value) => value is null || (value is UnityEngine.Object o && o == null);

        internal static bool IsNumeric(Type type) =>
            type == typeof(sbyte) || type == typeof(byte) || type == typeof(short) || type == typeof(ushort) ||
            type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong) ||
            type == typeof(float) || type == typeof(double) || type == typeof(decimal);

        internal static bool IsNumeric(object value) => value is not null && IsNumeric(value.GetType());

        /// <summary>Invokes the single best matching method, or throws <see cref="MissingMethodException"/>.</summary>
        internal static object InvokeMethod(Type type, object target, string name, object[] args, BindingFlags flags)
        {
            if (!TryInvoke(type, target, name, args, flags, out object result))
            {
                throw new MissingMethodException(
                    $"No method '{name}' taking {args.Length} argument(s) on {type.FullName} with the given argument types.");
            }

            return result;
        }

        /// <summary>Invokes the best matching method if one exists. Returns false without invoking anything otherwise.</summary>
        internal static bool TryInvoke(Type type, object target, string name, object[] args, BindingFlags flags, out object result)
        {
            MethodInfo[] candidates = type.GetMethods(flags).Where(m => m.Name == name).ToArray();
            if (!TrySelect(candidates, args, out MethodInfo method, out object[] converted))
            {
                result = null;
                return false;
            }

            if (!method.IsStatic && target is null)
            {
                throw new NullReferenceException($"Cannot call instance method '{name}' on null.");
            }

            result = Call(() => method.Invoke(method.IsStatic ? null : target, converted));
            return true;
        }

        /// <summary>Chooses the first method whose parameters accept every argument; exact matches win over conversions.</summary>
        internal static bool TrySelect(MethodInfo[] candidates, object[] args, out MethodInfo method, out object[] converted)
        {
            foreach (bool allowConversion in new[] { false, true })
            {
                foreach (MethodInfo candidate in candidates)
                {
                    ParameterInfo[] parameters = candidate.GetParameters();
                    if (parameters.Length != args.Length)
                    {
                        continue;
                    }

                    var values = new object[args.Length];
                    bool ok = true;
                    for (int i = 0; i < parameters.Length && ok; i++)
                    {
                        ok = TryConvert(args[i], parameters[i].ParameterType, allowConversion, out values[i]);
                    }

                    if (ok)
                    {
                        method = candidate;
                        converted = values;
                        return true;
                    }
                }
            }

            method = null;
            converted = null;
            return false;
        }

        /// <summary>Converts one argument to a parameter type, or reports that it does not fit.</summary>
        internal static bool TryConvert(object arg, Type paramType, bool allowConversion, out object converted)
        {
            converted = arg;
            if (arg is null)
            {
                return !paramType.IsValueType || Nullable.GetUnderlyingType(paramType) is not null;
            }

            if (paramType.IsInstanceOfType(arg))
            {
                return true;
            }

            if (!allowConversion)
            {
                return false;
            }

            Type target = Nullable.GetUnderlyingType(paramType) ?? paramType;
            try
            {
                if (IsNumeric(target) && IsNumeric(arg))
                {
                    converted = Convert.ChangeType(arg, target, CultureInfo.InvariantCulture);
                    return true;
                }

                if (target.IsEnum)
                {
                    if (arg is string text)
                    {
                        converted = Enum.Parse(target, text, ignoreCase: true);
                        return true;
                    }

                    if (IsNumeric(arg))
                    {
                        converted = Enum.ToObject(target, Convert.ToInt64(arg, CultureInfo.InvariantCulture));
                        return true;
                    }
                }
            }
            catch (Exception ex) when (ex is OverflowException or FormatException or ArgumentException or InvalidCastException)
            {
                return false;
            }

            return false;
        }

        /// <summary>Converts a value to the given type for a property or field store, or throws <see cref="InvalidCastException"/>.</summary>
        internal static object ConvertForStore(object value, Type type)
        {
            if (value is null)
            {
                if (type.IsValueType && Nullable.GetUnderlyingType(type) is null)
                {
                    throw new InvalidCastException($"Cannot store null in a {type.FullName}.");
                }

                return null;
            }

            if (TryConvert(value, type, allowConversion: true, out object converted))
            {
                return converted;
            }

            throw new InvalidCastException($"Cannot convert {value.GetType().FullName} to {type.FullName}.");
        }

        /// <summary>Runs a reflection call and rethrows the target's own exception instead of TargetInvocationException.</summary>
        internal static object Call(Func<object> invoke)
        {
            try
            {
                return invoke();
            }
            catch (TargetInvocationException ex) when (ex.InnerException is not null)
            {
                ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                throw;
            }
        }

        /// <summary>String form used by string concatenation: null prints as "null", booleans as true/false.</summary>
        internal static string Str(object value) => value switch
        {
            null => "null",
            bool b => b ? "true" : "false",
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString(),
        };

        internal static IEnumerable<PropertyInfo> Properties(Type type, BindingFlags flags, string name) =>
            type.GetProperties(flags).Where(p => p.Name == name && p.GetIndexParameters().Length == 0);
    }
}
