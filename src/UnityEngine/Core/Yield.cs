using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.Internal;

namespace UnityEngine
{
    /// <summary>Handle returned by StartCoroutine. Advanced by Scheduler (see Core/Scheduler.cs for the contract).</summary>
    public partial class Coroutine
    {
        internal readonly MonoBehaviour Owner;
        internal readonly string MethodName;
        internal readonly IEnumerator Root;
        internal readonly Stack<IEnumerator> Frames = new Stack<IEnumerator>();
        internal bool Finished;
        internal CoroutineWait Wait;
        internal double WakeAt;
        internal long YieldedTick;
        internal Coroutine WaitTarget;
        internal Func<bool> Poll;

        internal Coroutine(MonoBehaviour owner, string methodName, IEnumerator root)
        {
            Owner = owner;
            MethodName = methodName;
            Root = root;
            Frames.Push(root);
        }
    }

    public partial class WaitForSeconds
    {
        internal float m_Seconds;

        public WaitForSeconds(float seconds)
        {
            m_Seconds = seconds;
        }
    }

    public partial class WaitForEndOfFrame
    {
        public WaitForEndOfFrame() { }
    }

    public partial class WaitForFixedUpdate
    {
        public WaitForFixedUpdate() { }
    }

    /// <summary>Async load handle. The runtime completes it with Complete() or attaches a probe via Attach().</summary>
    public partial class AsyncOperation
    {
        internal bool m_Done;
        internal float m_Progress;
        internal Func<bool> m_Probe;
        internal int m_Priority;
        internal bool m_AllowSceneActivation = true;

        public AsyncOperation() { }

        public bool isDone
        {
            get
            {
                if (!m_Done && m_Probe != null && m_Probe()) m_Done = true;
                return m_Done;
            }
        }

        public float progress
        {
            get { return isDone ? 1f : m_Progress; }
        }

        public int priority
        {
            get { return m_Priority; }
            set { m_Priority = value; }
        }

        public bool allowSceneActivation
        {
            get { return m_AllowSceneActivation; }
            set { m_AllowSceneActivation = value; }
        }

        internal void SetProgress(float value)
        {
            m_Progress = value;
        }

        internal void Complete()
        {
            m_Done = true;
            m_Progress = 1f;
        }

        internal void Attach(Func<bool> probe)
        {
            m_Probe = probe;
        }
    }

    /// <summary>Base for engine objects that hold a native reference; equality compares the native pointer.</summary>
    public partial class TrackedReference
    {
        internal object m_Ptr;

        public static bool operator ==(TrackedReference x, TrackedReference y)
        {
            object px = (object)x == null ? null : x.m_Ptr;
            object py = (object)y == null ? null : y.m_Ptr;
            if (px == null && py == null) return true;
            return ReferenceEquals(px, py);
        }

        public static bool operator !=(TrackedReference x, TrackedReference y)
        {
            return !(x == y);
        }

        public override bool Equals(object other)
        {
            return other is TrackedReference t && this == t;
        }

        public override int GetHashCode()
        {
            return m_Ptr == null ? 0 : m_Ptr.GetHashCode();
        }
    }
}
