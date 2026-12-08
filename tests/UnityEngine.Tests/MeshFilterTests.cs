// Regression (#30): assigning MeshFilter.mesh must make it readable as sharedMesh (Unity keeps one
// mesh reference per filter). Lego's GUIObjectImageData assigns `mesh = new Mesh()` and then calls
// `sharedMesh.RecalculateBounds()`; a null there aborted every GUI screen's Update.
using Xunit;

namespace UnityEngine.Tests
{
    public class MeshFilterTests
    {
        [Fact]
        public void AssignedInstanceMesh_IsReadBackAsSharedMesh()
        {
            var go = new GameObject("meshfilter-mesh");
            MeshFilter filter = go.AddComponent<MeshFilter>();
            var mesh = new Mesh();

            filter.mesh = mesh;

            Assert.Same(mesh, filter.mesh);
            Assert.Same(mesh, filter.sharedMesh);
            filter.sharedMesh.RecalculateBounds(); // the exact call that threw before
        }

        [Fact]
        public void SharedMeshAssignment_InstanceGetterClonesWithoutReplacingTheSharedMesh()
        {
            var go = new GameObject("meshfilter-shared");
            MeshFilter filter = go.AddComponent<MeshFilter>();
            var shared = new Mesh();

            filter.sharedMesh = shared;
            Mesh instance = filter.mesh;

            Assert.NotSame(shared, instance);
            Assert.Same(shared, filter.sharedMesh);
        }

        [Fact]
        public void InstanceGetter_OnEmptyFilter_ReturnsAMeshAndLeavesSharedNull()
        {
            var go = new GameObject("meshfilter-empty");
            MeshFilter filter = go.AddComponent<MeshFilter>();

            Assert.NotNull(filter.mesh);
            Assert.Null(filter.sharedMesh);
        }
    }
}
