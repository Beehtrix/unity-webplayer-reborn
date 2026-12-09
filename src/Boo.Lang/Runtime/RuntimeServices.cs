using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace Boo.Lang.Runtime
{
    /// <summary>
    /// Dynamic conversion, property, indexer, invocation and operator helpers that compiled Boo and UnityScript code
    /// calls when static types are not enough. Only the members the bundled games reference are declared here, each
    /// with the exact parameter and return types of its MemberRef.
    /// </summary>
    public static class RuntimeServices
    {
        /// <summary>Converts <paramref name="value"/> to <paramref name="type"/>; throws <see cref="InvalidCastException"/> when no conversion exists.</summary>
        public static object Coerce(object value, Type type)
        {
            if (type is null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            if (value is null)
            {
                return Dispatch.ConvertForStore(null, type);
            }

            if (type.IsInstanceOfType(value))
            {
                return value;
            }

            if (type == typeof(string))
            {
                return Dispatch.Str(value);
            }

            if (type == typeof(bool))
            {
                return ToBool(value);
            }

            return Dispatch.ConvertForStore(value, type);
        }

        /// <summary>
        /// Equality with Unity semantics: two nulls (or a destroyed object and null) are equal; numbers compare by value;
        /// Unity objects compare with their overloaded <c>==</c>.
        /// </summary>
        public static bool EqualityOperator(object lhs, object rhs)
        {
            bool lhsNull = Dispatch.IsNull(lhs);
            bool rhsNull = Dispatch.IsNull(rhs);
            if (lhsNull || rhsNull)
            {
                return lhsNull && rhsNull;
            }

            if (lhs is UnityEngine.Object lu && rhs is UnityEngine.Object ru)
            {
                return lu == ru;
            }

            if (lhs is string ls && rhs is string rs)
            {
                return string.Equals(ls, rs, StringComparison.Ordinal);
            }

            if (Dispatch.IsNumeric(lhs) && Dispatch.IsNumeric(rhs))
            {
                return CompareNumeric(lhs, rhs) == 0;
            }

            if (lhs is bool lb && rhs is bool rb)
            {
                return lb == rb;
            }

            return lhs.Equals(rhs);
        }

        /// <summary>Reads a property (or, failing that, a field) by name. A <see cref="Hashtable"/>-style target falls back to its key.</summary>
        public static object GetProperty(object target, string name)
        {
            if (name is null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (target is null)
            {
                throw new NullReferenceException($"Cannot read '{name}' of null.");
            }

            (Type type, object instance, BindingFlags flags) = Describe(target);
            PropertyInfo property = Dispatch.Properties(type, flags, name).FirstOrDefault(p => p.CanRead);
            if (property is not null)
            {
                return Dispatch.Call(() => property.GetValue(instance));
            }

            FieldInfo field = type.GetFields(flags).FirstOrDefault(f => f.Name == name);
            if (field is not null)
            {
                return Dispatch.Call(() => field.GetValue(instance));
            }

            if (target is IDictionary dictionary)
            {
                return dictionary.Contains(name) ? dictionary[name] : null;
            }

            throw new MissingMemberException($"{type.FullName} has no readable property or field '{name}'.");
        }

        /// <summary>Writes a property (or field) by name, converting the value to the member type. Returns the value.</summary>
        public static object SetProperty(object target, string name, object value)
        {
            if (name is null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (target is null)
            {
                throw new NullReferenceException($"Cannot write '{name}' of null.");
            }

            (Type type, object instance, BindingFlags flags) = Describe(target);
            PropertyInfo property = Dispatch.Properties(type, flags, name).FirstOrDefault(p => p.CanWrite);
            if (property is not null)
            {
                object stored = Dispatch.ConvertForStore(value, property.PropertyType);
                Dispatch.Call(() => { property.SetValue(instance, stored); return null; });
                return value;
            }

            FieldInfo field = type.GetFields(flags).FirstOrDefault(f => f.Name == name && !f.IsInitOnly && !f.IsLiteral);
            if (field is not null)
            {
                field.SetValue(instance, Dispatch.ConvertForStore(value, field.FieldType));
                return value;
            }

            if (target is IDictionary dictionary)
            {
                dictionary[name] = value;
                return value;
            }

            throw new MissingMemberException($"{type.FullName} has no writable property or field '{name}'.");
        }

        /// <summary>
        /// Indexed read. With an empty <paramref name="name"/>, indexes <paramref name="target"/> directly; otherwise indexes
        /// the value of its member <paramref name="name"/>. One index reads a dictionary key, an array or list element, or a
        /// string character; more than one index calls <c>get_Item</c>.
        /// </summary>
        public static object GetSlice(object target, string name, object[] args)
        {
            object value = string.IsNullOrEmpty(name) ? target : GetProperty(target, name);
            if (args is null || args.Length == 0)
            {
                return value;
            }

            if (args.Length == 1)
            {
                return Index(value, args[0]);
            }

            if (value is null)
            {
                throw new NullReferenceException("Cannot index null.");
            }

            return Dispatch.InvokeMethod(value.GetType(), value, "get_Item", args, Dispatch.Members);
        }

        /// <summary>Invokes a method by name, choosing the best overload for the runtime argument types. A Type target calls a static method.</summary>
        public static object Invoke(object target, string name, object[] args)
        {
            if (name is null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            args ??= Array.Empty<object>();
            if (target is Type type)
            {
                return Dispatch.InvokeMethod(type, null, name, args, Dispatch.StaticMembers);
            }

            if (target is null)
            {
                throw new NullReferenceException($"Cannot call '{name}' on null.");
            }

            return Dispatch.InvokeMethod(target.GetType(), target, name, args, Dispatch.Members);
        }

        /// <summary>
        /// Applies a binary operator named by its CLI name (<c>op_Addition</c>, <c>op_GreaterThan</c>, ...). A user-defined
        /// operator on either operand wins; otherwise numbers, strings and equality use Boo/UnityScript rules.
        /// </summary>
        public static object InvokeBinaryOperator(string operatorName, object lhs, object rhs)
        {
            if (operatorName is null)
            {
                throw new ArgumentNullException(nameof(operatorName));
            }

            string op = operatorName.StartsWith("op_", StringComparison.Ordinal) ? operatorName.Substring(3) : operatorName;

            if (op == "Equality")
            {
                return EqualityOperator(lhs, rhs);
            }

            if (op == "Inequality")
            {
                return !EqualityOperator(lhs, rhs);
            }

            if (op == "Addition" && (lhs is string || rhs is string))
            {
                return Dispatch.Str(lhs) + Dispatch.Str(rhs);
            }

            if (TryUserOperator(operatorName, lhs, rhs, out object result))
            {
                return result;
            }

            if (Dispatch.IsNumeric(lhs) && Dispatch.IsNumeric(rhs))
            {
                return Numeric(op, lhs, rhs);
            }

            if (lhs is string ls && rhs is string rs && IsComparison(op))
            {
                return Compare(op, string.CompareOrdinal(ls, rs));
            }

            throw new InvalidOperationException($"No '{op}' operator for {TypeName(lhs)} and {TypeName(rhs)}.");
        }

        /// <summary>Maps a negative index onto the end of the array (<c>-1</c> is the last element). Other indexes are returned unchanged.</summary>
        public static int NormalizeArrayIndex(Array array, int index)
        {
            if (array is null)
            {
                throw new NullReferenceException("Cannot index null.");
            }

            return NormalizeIndex(array.Length, index);
        }

        /// <summary>Truthiness: null, false, zero, NaN, an empty string and a destroyed Unity object are false; everything else is true.</summary>
        public static bool ToBool(object value)
        {
            switch (value)
            {
                case null:
                    return false;
                case bool b:
                    return b;
                case string s:
                    return s.Length > 0;
                case UnityEngine.Object u:
                    return u != null;
            }

            if (Dispatch.IsNumeric(value))
            {
                double d = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                return d != 0 && !double.IsNaN(d);
            }

            return true;
        }

        /// <summary>Unboxes an int; null becomes 0 and floating-point values truncate toward zero.</summary>
        public static int UnboxInt32(object value)
        {
            switch (value)
            {
                case null:
                    return 0;
                case float f:
                    return (int)f;
                case double d:
                    return (int)d;
                default:
                    return Convert.ToInt32(value, CultureInfo.InvariantCulture);
            }
        }

        /// <summary>Unboxes a float; null becomes 0.</summary>
        public static float UnboxSingle(object value) =>
            value is null ? 0f : Convert.ToSingle(value, CultureInfo.InvariantCulture);

        /// <summary>String concatenation: the object's string form, then the string. Null prints as "null" (UnityScript rule).</summary>
        public static string op_Addition(object lhs, string rhs) => Dispatch.Str(lhs) + Dispatch.Str(rhs);

        /// <summary>String concatenation: the string, then the object's string form. Null prints as "null" (UnityScript rule).</summary>
        public static string op_Addition(string lhs, object rhs) => Dispatch.Str(lhs) + Dispatch.Str(rhs);

        /// <summary>String concatenation. Null prints as "null" (UnityScript rule).</summary>
        public static string op_Addition(string lhs, string rhs) => Dispatch.Str(lhs) + Dispatch.Str(rhs);

        // ---------------------------------------------------------------------------------------------------------

        private static (Type Type, object Instance, BindingFlags Flags) Describe(object target)
        {
            if (target is Type type)
            {
                return (type, null, Dispatch.StaticMembers);
            }

            return (target.GetType(), target, Dispatch.Members);
        }

        private static object Index(object value, object key)
        {
            switch (value)
            {
                case null:
                    throw new NullReferenceException("Cannot index null.");
                case IDictionary dictionary:
                    return key is not null && dictionary.Contains(key) ? dictionary[key] : null;
                case string text:
                    return text[NormalizeIndex(text.Length, UnboxInt32(key))].ToString();
                case Array array:
                    return array.GetValue(NormalizeArrayIndex(array, UnboxInt32(key)));
                case IList list:
                    return list[NormalizeIndex(list.Count, UnboxInt32(key))];
                default:
                    return Dispatch.InvokeMethod(value.GetType(), value, "get_Item", new[] { key }, Dispatch.Members);
            }
        }

        private static int NormalizeIndex(int length, int index) => index < 0 ? index + length : index;

        private static bool TryUserOperator(string operatorName, object lhs, object rhs, out object result)
        {
            var args = new[] { lhs, rhs };
            foreach (object operand in args)
            {
                if (operand is null || operand is string || Dispatch.IsNumeric(operand))
                {
                    continue;
                }

                if (Dispatch.TryInvoke(operand.GetType(), null, operatorName, args, Dispatch.StaticMembers, out result))
                {
                    return true;
                }
            }

            result = null;
            return false;
        }

        private static bool IsComparison(string op) =>
            op is "LessThan" or "LessThanOrEqual" or "GreaterThan" or "GreaterThanOrEqual";

        private static bool Compare(string op, int comparison) => op switch
        {
            "LessThan" => comparison < 0,
            "LessThanOrEqual" => comparison <= 0,
            "GreaterThan" => comparison > 0,
            _ => comparison >= 0,
        };

        private static bool IsFloating(object value) => value is double or float or decimal;

        private static int CompareNumeric(object lhs, object rhs)
        {
            if (IsFloating(lhs) || IsFloating(rhs))
            {
                return Convert.ToDouble(lhs, CultureInfo.InvariantCulture).CompareTo(Convert.ToDouble(rhs, CultureInfo.InvariantCulture));
            }

            return Truncate(lhs).CompareTo(Truncate(rhs));
        }

        /// <summary>Arithmetic on two numeric operands: doubles when either is double or decimal, floats when either is float, otherwise integers.</summary>
        private static object Numeric(string op, object lhs, object rhs)
        {
            if (IsComparison(op))
            {
                return Compare(op, CompareNumeric(lhs, rhs));
            }

            bool bitwise = op is "BitwiseAnd" or "BitwiseOr" or "ExclusiveOr" or "LeftShift" or "RightShift";
            bool arithmetic = op is "Addition" or "Subtraction" or "Multiply" or "Division" or "Modulus";
            if (!bitwise && !arithmetic)
            {
                throw new InvalidOperationException($"Unknown numeric operator '{op}'.");
            }

            if (!bitwise && (lhs is double or decimal || rhs is double or decimal))
            {
                double a = Convert.ToDouble(lhs, CultureInfo.InvariantCulture);
                double b = Convert.ToDouble(rhs, CultureInfo.InvariantCulture);
                return op switch
                {
                    "Addition" => a + b,
                    "Subtraction" => a - b,
                    "Multiply" => a * b,
                    "Division" => a / b,
                    _ => a % b,
                };
            }

            if (!bitwise && (lhs is float || rhs is float))
            {
                float a = Convert.ToSingle(lhs, CultureInfo.InvariantCulture);
                float b = Convert.ToSingle(rhs, CultureInfo.InvariantCulture);
                return op switch
                {
                    "Addition" => a + b,
                    "Subtraction" => a - b,
                    "Multiply" => a * b,
                    "Division" => a / b,
                    _ => a % b,
                };
            }

            long x = Truncate(lhs);
            long y = Truncate(rhs);
            long r = op switch
            {
                "Addition" => x + y,
                "Subtraction" => x - y,
                "Multiply" => x * y,
                "Division" => x / y,
                "Modulus" => x % y,
                "BitwiseAnd" => x & y,
                "BitwiseOr" => x | y,
                "ExclusiveOr" => x ^ y,
                "LeftShift" => x << (int)y,
                _ => x >> (int)y,
            };

            bool small = IsSmallInteger(lhs) && IsSmallInteger(rhs);
            return small ? (object)(int)r : r;
        }

        private static long Truncate(object value) => value switch
        {
            double d => (long)d,
            float f => (long)f,
            decimal m => (long)m,
            _ => Convert.ToInt64(value, CultureInfo.InvariantCulture),
        };

        private static bool IsSmallInteger(object value) =>
            value is sbyte or byte or short or ushort or int;

        private static string TypeName(object value) => value is null ? "null" : value.GetType().FullName;
    }
}
