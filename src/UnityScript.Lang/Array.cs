using System;
using System.Collections;
using System.Collections.Generic;
using Boo.Lang.Runtime;

namespace UnityScript.Lang
{
    /// <summary>
    /// UnityScript's growable array. Reads past the end return null (JavaScript's undefined); writing one past the
    /// end appends; <c>length</c> is the element count. Ordering and comparisons follow JavaScript where they differ
    /// from .NET (the default <see cref="Sort"/> compares string forms, nulls last).
    /// </summary>
    public class Array : IList
    {
        private readonly List<object> _items;

        public Array()
        {
            _items = new List<object>();
        }

        public Array(IEnumerable items)
        {
            if (items is null)
            {
                throw new ArgumentNullException(nameof(items));
            }

            _items = new List<object>();
            foreach (object item in items)
            {
                _items.Add(item);
            }
        }

        public virtual int length => _items.Count;

        public virtual object this[int index]
        {
            get => index >= 0 && index < _items.Count ? _items[index] : null;
            set
            {
                if (index < 0)
                {
                    throw new IndexOutOfRangeException($"Negative index {index}.");
                }

                while (_items.Count < index)
                {
                    _items.Add(null);
                }

                if (index == _items.Count)
                {
                    _items.Add(value);
                }
                else
                {
                    _items[index] = value;
                }
            }
        }

        public virtual void Add(object item) => _items.Add(item);

        /// <summary>Appends and returns the new length.</summary>
        public virtual int Push(object item)
        {
            _items.Add(item);
            return _items.Count;
        }

        /// <summary>The lowercase spelling UnityScript emits for <c>push</c>; same behaviour as <see cref="Push"/>.</summary>
        public virtual int push(object item) => Push(item);

        /// <summary>Removes and returns the last element, or null when empty.</summary>
        public virtual object Pop()
        {
            if (_items.Count == 0)
            {
                return null;
            }

            int last = _items.Count - 1;
            object item = _items[last];
            _items.RemoveAt(last);
            return item;
        }

        /// <summary>Inserts <paramref name="first"/> and then <paramref name="rest"/> at the front; returns the new length.</summary>
        public virtual int Unshift(object first, object[] rest)
        {
            _items.Insert(0, first);
            if (rest is not null && rest.Length > 0)
            {
                _items.InsertRange(1, rest);
            }

            return _items.Count;
        }

        /// <summary>Removes the first element equal to <paramref name="item"/>, if any.</summary>
        public virtual void Remove(object item) => _items.Remove(item);

        /// <summary>Sorts in place by string form (JavaScript's default order; nulls last) and returns this array.</summary>
        public virtual Array Sort()
        {
            _items.Sort(CompareAsJavaScript);
            return this;
        }

        /// <summary>Copies the elements into a new typed array. Null elements stay at the element type's default value.</summary>
        public virtual System.Array ToBuiltin(Type elementType)
        {
            if (elementType is null)
            {
                throw new ArgumentNullException(nameof(elementType));
            }

            System.Array result = System.Array.CreateInstance(elementType, _items.Count);
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i] is not null)
                {
                    result.SetValue(RuntimeServices.Coerce(_items[i], elementType), i);
                }
            }

            return result;
        }

        private static int CompareAsJavaScript(object a, object b)
        {
            if (a is null || b is null)
            {
                return a is null ? (b is null ? 0 : 1) : -1;
            }

            return string.CompareOrdinal(a.ToString(), b.ToString());
        }

        int ICollection.Count => _items.Count;

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        void ICollection.CopyTo(System.Array array, int index) => ((ICollection)_items).CopyTo(array, index);

        bool IList.IsFixedSize => false;

        bool IList.IsReadOnly => false;

        object IList.this[int index]
        {
            get => this[index];
            set => this[index] = value;
        }

        int IList.Add(object value)
        {
            _items.Add(value);
            return _items.Count - 1;
        }

        void IList.Clear() => _items.Clear();

        bool IList.Contains(object value) => _items.Contains(value);

        int IList.IndexOf(object value) => _items.IndexOf(value);

        void IList.Insert(int index, object value) => _items.Insert(index, value);

        void IList.Remove(object value) => _items.Remove(value);

        void IList.RemoveAt(int index) => _items.RemoveAt(index);

        IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable)_items).GetEnumerator();
    }
}
