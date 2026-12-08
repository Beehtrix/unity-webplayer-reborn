using System;

namespace UnityEngine
{
    public partial class UnityException : Exception
    {
        public UnityException() { }

        public UnityException(string message) : base(message) { }

        public UnityException(string message, Exception innerException) : base(message, innerException) { }
    }
}
