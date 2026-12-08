using System.Linq;
using UnityEngine.Internal;
using Xunit;

namespace UnityEngine.Tests
{
    /// <summary>Regression tests for prefab/asset lifetime: Resources-loaded prefabs must behave as assets, not scene objects.</summary>
    public class AssetLifetimeTests
    {
        public class AssetProbe : MonoBehaviour
        {
            public static int Awakes;

            void Awake() { Awakes++; }
        }

        [Fact]
        public void AssetGameObjectIsNeverActiveInHierarchy()
        {
            var go = new GameObject("prefab");
            go.m_IsAsset = true;

            Assert.False(go.activeInHierarchy);
        }

        [Fact]
        public void FindObjectsOfTypeSkipsAssetPrefabComponents()
        {
            var go = new GameObject("prefab_find");
            go.m_IsAsset = true;
            var probe = go.AddComponent<AssetProbe>();
            probe.m_IsAsset = true;

            Object[] found = Object.FindObjectsOfType(typeof(AssetProbe));

            Assert.DoesNotContain(probe, found);
        }

        [Fact]
        public void AssetComponentsDoNotRunLifecycle()
        {
            int before = AssetProbe.Awakes;
            var go = new GameObject("prefab_awake");
            go.m_IsAsset = true;
            var probe = go.AddComponent<AssetProbe>();
            probe.m_IsAsset = true;

            Lifecycle.Wake(probe);

            Assert.Equal(before, AssetProbe.Awakes);
        }

        [Fact]
        public void InstantiatedCopyOfAssetIsASceneObject()
        {
            var prefab = new GameObject("prefab_clone");
            prefab.m_IsAsset = true;
            prefab.AddComponent<AssetProbe>().m_IsAsset = true;

            var copy = (GameObject)Object.Instantiate(prefab);

            Assert.False(copy.m_IsAsset);
            Assert.True(copy.activeInHierarchy);
            Assert.False(copy.GetComponent<AssetProbe>().m_IsAsset);
            Assert.Contains(copy.GetComponent<AssetProbe>(), Object.FindObjectsOfType(typeof(AssetProbe)).Cast<Component>());
        }

        [Fact]
        public void ComponentWithoutOwnNameReportsGameObjectName()
        {
            var go = new GameObject("maquiFont");
            var probe = go.AddComponent<AssetProbe>();

            Assert.Equal("maquiFont", probe.name);

            probe.name = "explicit";
            Assert.Equal("explicit", probe.name);
        }

        [Fact]
        public void MeshFilterMeshAssignmentIsVisibleAsSharedMesh()
        {
            var filter = new GameObject("meshed").AddComponent<MeshFilter>();
            var mesh = new Mesh();

            filter.mesh = mesh;

            Assert.Same(mesh, filter.sharedMesh);
        }
    }
}
