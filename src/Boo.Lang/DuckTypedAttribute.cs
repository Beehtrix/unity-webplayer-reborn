using System;

namespace Boo.Lang
{
    /// <summary>Marks a member whose calls are bound at run time (duck typing). Carries no behaviour of its own.</summary>
    [AttributeUsage(AttributeTargets.All)]
    public class DuckTypedAttribute : Attribute
    {
        public DuckTypedAttribute()
        {
        }
    }

    /// <summary>
    /// Boo's dynamic hash: a <see cref="System.Collections.Hashtable"/> whose keys are also readable as properties through
    /// <see cref="Runtime.RuntimeServices.GetProperty"/>.
    /// </summary>
    public class Hash : System.Collections.Hashtable
    {
        public Hash()
        {
        }
    }
}
