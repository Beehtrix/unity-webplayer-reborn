using System;
using System.Collections;
using System.Globalization;
using Boo.Lang.Runtime;

namespace UnityScript.Lang
{
    /// <summary>Length helpers for arrays and strings (UnityScript's <c>.length</c> on a value of unknown static type).</summary>
    public static class Extensions
    {
        public static int get_length(System.Array array)
        {
            if (array is null)
            {
                throw new NullReferenceException("Cannot read length of null.");
            }

            return array.Length;
        }

        public static int get_length(string text)
        {
            if (text is null)
            {
                throw new NullReferenceException("Cannot read length of null.");
            }

            return text.Length;
        }
    }

    /// <summary>JavaScript-style global functions that UnityScript code calls directly.</summary>
    public static class UnityBuiltins
    {
        /// <summary>
        /// JavaScript <c>parseInt</c> with radix 10 (or 16 after a <c>0x</c> prefix): skips leading whitespace, reads an
        /// optional sign and then digits, and stops at the first non-digit. Where JavaScript returns NaN (no digits) this
        /// returns 0, because the bundled call site is typed int. Out-of-range values clamp to the int range.
        /// </summary>
        public static int parseInt(string text)
        {
            if (text is null)
            {
                throw new NullReferenceException("parseInt of null.");
            }

            int i = 0;
            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            bool negative = false;
            if (i < text.Length && (text[i] == '+' || text[i] == '-'))
            {
                negative = text[i] == '-';
                i++;
            }

            int radix = 10;
            if (i + 1 < text.Length && text[i] == '0' && (text[i + 1] == 'x' || text[i + 1] == 'X'))
            {
                radix = 16;
                i += 2;
            }

            long value = 0;
            bool any = false;
            for (; i < text.Length; i++)
            {
                int digit = DigitValue(text[i]);
                if (digit < 0 || digit >= radix)
                {
                    break;
                }

                any = true;
                value = Math.Min(value * radix + digit, (long)int.MaxValue + 1);
            }

            if (!any)
            {
                return 0;
            }

            if (negative)
            {
                value = -value;
            }

            return (int)Math.Clamp(value, int.MinValue, int.MaxValue);
        }

        private static int DigitValue(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }
    }

    /// <summary>Entry points the compiler emits for enumeration, type queries, dynamic calls and value-type write-back.</summary>
    public static class UnityRuntimeServices
    {
        /// <summary>Enumerator for <c>for (x in value)</c>. Any <see cref="IEnumerable"/> works; anything else throws.</summary>
        public static IEnumerator GetEnumerator(object value)
        {
            if (value is null)
            {
                throw new NullReferenceException("Cannot enumerate null.");
            }

            if (value is IEnumerable enumerable)
            {
                return enumerable.GetEnumerator();
            }

            throw new InvalidCastException(value.GetType().FullName + " is not enumerable.");
        }

        public static Type GetTypeOf(object value) => value?.GetType();

        /// <summary>
        /// Dynamic call. A Type target calls a static method on that type. Otherwise the method is looked up on the
        /// target's runtime type, and failing that on <paramref name="staticType"/> (the type the call was compiled
        /// against) as a static method.
        /// </summary>
        public static object Invoke(object target, string name, object[] args, Type staticType)
        {
            args ??= System.Array.Empty<object>();
            if (target is Type type)
            {
                return RuntimeServices.Invoke(type, name, args);
            }

            if (target is null)
            {
                throw new NullReferenceException($"Cannot call '{name}' on null.");
            }

            if (staticType is not null && !HasInstanceMethod(target, name) &&
                Dispatch.TryInvoke(staticType, null, name, args, Dispatch.StaticMembers, out object staticResult))
            {
                return staticResult;
            }

            return RuntimeServices.Invoke(target, name, args);
        }

        /// <summary>
        /// Write-back point for a loop whose enumerator walks a snapshot array (what <see cref="GetEnumerator"/> returns).
        /// A snapshot is not invalidated when an element is destroyed, so there is nothing to resynchronise and this does nothing.
        /// </summary>
        public static void Update(IEnumerator enumerator, object target)
        {
        }

        /// <summary>Applies each pending value-type write-back in order.</summary>
        public static void PropagateValueTypeChanges(ValueTypeChange[] changes)
        {
            if (changes is null)
            {
                return;
            }

            foreach (ValueTypeChange change in changes)
            {
                change?.Apply();
            }
        }

        /// <summary>
        /// A pending write-back of a value-type member, such as <c>cam.camera</c> after the copy was modified.
        /// Applying it is a no-op when the member already holds the new value, so reference members are not rewritten.
        /// </summary>
        public abstract class ValueTypeChange
        {
            internal abstract void Apply();
        }

        public sealed class MemberValueTypeChange : ValueTypeChange
        {
            private readonly object _target;
            private readonly string _member;
            private readonly object _value;

            public MemberValueTypeChange(object target, string member, object value)
            {
                _target = target;
                _member = member;
                _value = value;
            }

            internal override void Apply()
            {
                object current = RuntimeServices.GetProperty(_target, _member);
                if (ReferenceEquals(current, _value) || Equals(current, _value))
                {
                    return;
                }

                RuntimeServices.SetProperty(_target, _member, _value);
            }
        }

        private static bool HasInstanceMethod(object target, string name)
        {
            foreach (System.Reflection.MethodInfo method in target.GetType().GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                if (method.Name == name)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
