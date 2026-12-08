namespace UnityEngine
{
    public partial class Behaviour
    {
        internal bool m_Enabled = true;

        protected internal Behaviour() { }

        public bool enabled
        {
            get { return m_Enabled; }
            set
            {
                if (m_Enabled == value) return;
                m_Enabled = value;
                Internal.Lifecycle.OnEnabledChanged(this);
            }
        }

        public bool isActiveAndEnabled
        {
            get { return m_Enabled && IsActiveInHierarchy; }
        }
    }
}
