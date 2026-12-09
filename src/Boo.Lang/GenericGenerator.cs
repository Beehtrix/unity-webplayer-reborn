using System;
using System.Collections;
using System.Collections.Generic;

namespace Boo.Lang
{
    /// <summary>
    /// Base of a compiled generator function (a coroutine body written in Boo or UnityScript). Compiled code derives
    /// a subclass that overrides <see cref="GetEnumerator"/> and returns a <see cref="GenericGeneratorEnumerator{T}"/>.
    /// </summary>
    public abstract class GenericGenerator<T> : IEnumerable<T>, IEnumerable
    {
        protected GenericGenerator()
        {
        }

        /// <summary>Returns a fresh enumerator that runs the generator body from its start.</summary>
        public abstract IEnumerator<T> GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>
    /// State-machine enumerator for a generator body. Compiled code overrides <see cref="MoveNext"/>, switches on
    /// <c>_state</c>, and reports each yielded value through <see cref="Yield"/>, which records the state and the
    /// current value and returns true.
    /// </summary>
    public abstract class GenericGeneratorEnumerator<T> : IEnumerator<T>, IEnumerator, IDisposable
    {
        /// <summary>The resume point of the state machine. Compiled subclasses read it directly.</summary>
        protected int _state;

        private T _current;

        protected GenericGeneratorEnumerator()
        {
            _state = 0;
        }

        /// <summary>The value passed to the most recent <see cref="Yield"/>.</summary>
        public T Current => _current;

        object IEnumerator.Current => _current;

        /// <summary>Advances the state machine. Returns false once the body has finished.</summary>
        public abstract bool MoveNext();

        /// <summary>Generators cannot be rewound; start a new enumerator with <see cref="GenericGenerator{T}.GetEnumerator"/>.</summary>
        public void Reset() => throw new NotSupportedException("A generator enumerator cannot be reset.");

        public void Dispose()
        {
        }

        /// <summary>Records the resume state and the yielded value. Returns true so <see cref="MoveNext"/> can return it.</summary>
        protected bool Yield(int state, T value)
        {
            _state = state;
            _current = value;
            return true;
        }
    }
}
