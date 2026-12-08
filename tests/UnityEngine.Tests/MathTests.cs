using System;
using Xunit;

namespace UnityEngine.Tests
{
    public class MathTests
    {
        private const float Tol = 1e-4f;

        private static void AssertVec(Vector3 expected, Vector3 actual, float tol = Tol)
        {
            Assert.True(Math.Abs(expected.x - actual.x) <= tol, $"x: expected {expected.x} got {actual.x}");
            Assert.True(Math.Abs(expected.y - actual.y) <= tol, $"y: expected {expected.y} got {actual.y}");
            Assert.True(Math.Abs(expected.z - actual.z) <= tol, $"z: expected {expected.z} got {actual.z}");
        }

        private static void AssertNear(float expected, float actual, float tol = Tol)
        {
            Assert.True(Math.Abs(expected - actual) <= tol, $"expected {expected} got {actual}");
        }

        // ---- Vector ----

        [Fact]
        public void Vector3_Ops_AndMagnitude()
        {
            Vector3 a = new Vector3(1, 2, 3);
            Vector3 b = new Vector3(4, 5, 6);
            AssertVec(new Vector3(5, 7, 9), a + b);
            AssertVec(new Vector3(-3, -3, -3), a - b);
            AssertVec(new Vector3(2, 4, 6), a * 2f);
            AssertVec(new Vector3(2, 4, 6), 2f * a);
            AssertVec(new Vector3(0.5f, 1f, 1.5f), a / 2f);
            AssertVec(new Vector3(-1, -2, -3), -a);
            AssertNear(32f, Vector3.Dot(a, b));
            AssertVec(new Vector3(-3, 6, -3), Vector3.Cross(a, b));
            AssertNear((float)Math.Sqrt(14), a.magnitude);
            AssertNear(14f, a.sqrMagnitude);
            AssertNear(5f, Vector3.Distance(new Vector3(0, 0, 0), new Vector3(3, 4, 0)));
        }

        [Fact]
        public void Vector3_Equality_IsApproximate()
        {
            Vector3 a = new Vector3(1f, 2f, 3f);
            Vector3 b = new Vector3(1f + 1e-6f, 2f, 3f);
            Assert.True(a == b);
            Assert.False(a != b);
            Assert.False(a == new Vector3(1.1f, 2f, 3f));
        }

        [Fact]
        public void Vector3_Normalize_ZeroStaysZero()
        {
            AssertVec(Vector3.zero, Vector3.zero.normalized);
            AssertVec(new Vector3(0, 0, 1), new Vector3(0, 0, 5).normalized);
        }

        [Fact]
        public void Vector3_Angle_And_Lerp()
        {
            AssertNear(90f, Vector3.Angle(Vector3.right, Vector3.up));
            AssertVec(new Vector3(0.5f, 0.5f, 0.5f), Vector3.Lerp(Vector3.zero, Vector3.one, 0.5f));
            AssertVec(Vector3.one, Vector3.Lerp(Vector3.zero, Vector3.one, 5f)); // clamped
        }

        [Fact]
        public void Vector3_Slerp_HalfwayBetweenAxes()
        {
            Vector3 mid = Vector3.Slerp(Vector3.right, Vector3.up, 0.5f);
            AssertVec(new Vector3(0.70710677f, 0.70710677f, 0f), mid, 1e-4f);
        }

        [Fact]
        public void Vector3_MoveTowards()
        {
            AssertVec(new Vector3(1, 0, 0), Vector3.MoveTowards(Vector3.zero, new Vector3(10, 0, 0), 1f));
            AssertVec(new Vector3(10, 0, 0), Vector3.MoveTowards(Vector3.zero, new Vector3(10, 0, 0), 100f));
        }

        [Fact]
        public void Vector3_Indexer_And_Set()
        {
            Vector3 v = new Vector3(1, 2, 3);
            Assert.Equal(2f, v[1]);
            v[2] = 9f;
            Assert.Equal(9f, v.z);
            v.Set(4, 5, 6);
            Assert.True(new Vector3(4, 5, 6) == v);
        }

        [Fact]
        public void Vector2_Ops_And_Implicit()
        {
            Vector2 a = new Vector2(3, 4);
            Assert.Equal(5f, a.magnitude, 4);
            Vector3 asV3 = a;
            Assert.Equal(new Vector3(3, 4, 0), asV3);
            Vector2 back = new Vector3(7, 8, 9);
            Assert.Equal(7f, back.x);
            Assert.Equal(1f, Vector2.Dot(new Vector2(1, 0), new Vector2(1, 0)));
            Assert.Equal(new Vector2(2, 2), new Vector2(1, 1) + new Vector2(1, 1));
        }

        [Fact]
        public void Vector4_Dot_And_Implicit()
        {
            Vector4 v = new Vector4(1, 2, 3, 4);
            Assert.Equal(30f, Vector4.Dot(v, v));
            Vector4 fromV3 = new Vector3(1, 2, 3);
            Assert.Equal(0f, fromV3.w);
            Vector3 toV3 = v;
            Assert.Equal(new Vector3(1, 2, 3), toV3);
        }

        // ---- Quaternion ----

        [Fact]
        public void Quaternion_Euler_RoundTrip()
        {
            Vector3[] samples =
            {
                new Vector3(10, 20, 30),
                new Vector3(45, 0, 0),
                new Vector3(0, 90, 0),
                new Vector3(-30, 75, 15),
                new Vector3(80, 170, 200),
            };
            foreach (var e in samples)
            {
                Quaternion q = Quaternion.Euler(e);
                Vector3 back = q.eulerAngles;
                // eulerAngles is in [0,360); compare modulo 360.
                for (int i = 0; i < 3; i++)
                {
                    float d = Math.Abs(((back[i] - e[i]) % 360f + 540f) % 360f - 180f);
                    Assert.True(d < 1e-2f, $"component {i} of {e}: got {back}");
                }
            }
        }

        [Fact]
        public void Quaternion_Euler_AppliesZThenXThenY()
        {
            // Euler(0,90,0) rotates +Z (forward) to +X (right) in Unity's left-handed convention.
            AssertVec(Vector3.right, Quaternion.Euler(0, 90, 0) * Vector3.forward);
            // Euler(x,y,z) must equal the explicit composition qY * qX * qZ.
            Quaternion composed = Quaternion.AngleAxis(90, Vector3.up) * Quaternion.AngleAxis(30, Vector3.right) * Quaternion.AngleAxis(45, Vector3.forward);
            Quaternion euler = Quaternion.Euler(30, 90, 45);
            AssertVec(composed * Vector3.one, euler * Vector3.one);
        }

        [Fact]
        public void Quaternion_Identity_And_Multiply()
        {
            Quaternion q = Quaternion.AngleAxis(33, new Vector3(1, 2, 3));
            AssertVec(new Vector3(1, 2, 3), Quaternion.identity * new Vector3(1, 2, 3));
            Quaternion r = q * Quaternion.Inverse(q);
            Assert.True(r == Quaternion.identity);
        }

        [Fact]
        public void Quaternion_AngleAxis_ToAngleAxis_RoundTrip()
        {
            Quaternion q = Quaternion.AngleAxis(60, new Vector3(0, 1, 0));
            float angle = 0f;
            Vector3 axis = Vector3.zero;
            q.ToAngleAxis(ref angle, ref axis);
            AssertNear(60f, angle, 1e-3f);
            AssertVec(new Vector3(0, 1, 0), axis, 1e-4f);
        }

        [Fact]
        public void Quaternion_LookRotation_MapsForwardOntoTarget()
        {
            Vector3 dir = new Vector3(1, 0.5f, 2).normalized;
            Quaternion q = Quaternion.LookRotation(dir);
            AssertVec(dir, q * Vector3.forward, 1e-4f);
            // Unity default up: the result's up is (0,1,0)-aligned when forward is horizontal.
            Quaternion ident = Quaternion.LookRotation(Vector3.forward);
            Assert.True(ident == Quaternion.identity);
            AssertVec(Vector3.right, Quaternion.LookRotation(Vector3.right) * Vector3.forward, 1e-4f);
        }

        [Fact]
        public void Quaternion_LookRotation_WithUp()
        {
            Quaternion q = Quaternion.LookRotation(new Vector3(0, 0, 1), new Vector3(0, 1, 0));
            AssertVec(Vector3.forward, q * Vector3.forward);
            AssertVec(Vector3.up, q * Vector3.up);
        }

        [Fact]
        public void Quaternion_Slerp_Midpoint()
        {
            Quaternion a = Quaternion.identity;
            Quaternion b = Quaternion.AngleAxis(90, Vector3.up);
            Quaternion mid = Quaternion.Slerp(a, b, 0.5f);
            AssertNear(45f, Quaternion.Angle(a, mid), 1e-3f);
            Quaternion end = Quaternion.Slerp(a, b, 1f);
            Assert.True(end == b);
        }

        [Fact]
        public void Quaternion_FromToRotation()
        {
            Quaternion q = Quaternion.FromToRotation(Vector3.up, Vector3.right);
            AssertVec(Vector3.right, q * Vector3.up, 1e-4f);
        }

        [Fact]
        public void Quaternion_RotateTowards_Clamps()
        {
            Quaternion from = Quaternion.identity;
            Quaternion to = Quaternion.AngleAxis(90, Vector3.up);
            Quaternion step = Quaternion.RotateTowards(from, to, 10f);
            AssertNear(10f, Quaternion.Angle(from, step), 1e-3f);
        }

        // ---- Matrix4x4 ----

        [Fact]
        public void Matrix_Identity_And_Indexers()
        {
            Matrix4x4 id = Matrix4x4.identity;
            Assert.Equal(1f, id.m00);
            Assert.Equal(1f, id[0]);
            Assert.Equal(0f, id.m03);
            Matrix4x4 m = Matrix4x4.zero;
            m[12] = 7f; // column 3, row 0 => m03
            Assert.Equal(7f, m.m03);
            m.m21 = 4f;
            Assert.Equal(4f, m[6]); // row 2, column 1 => index 1*4+2 = 6
        }

        [Fact]
        public void Matrix_TRS_Inverse_IsIdentity()
        {
            Matrix4x4 trs = Matrix4x4.TRS(new Vector3(1, 2, 3), Quaternion.Euler(20, 30, 40), new Vector3(2, 3, 4));
            Matrix4x4 inv = trs.inverse;
            Matrix4x4 prod = trs * inv;
            Matrix4x4 id = Matrix4x4.identity;
            for (int i = 0; i < 16; i++) AssertNear(id[i], prod[i], 1e-4f);
        }

        [Fact]
        public void Matrix_TRS_MatchesQuaternionTransform()
        {
            Vector3 pos = new Vector3(1, -2, 5);
            Quaternion rot = Quaternion.Euler(15, 60, -25);
            Vector3 scale = new Vector3(2, 0.5f, 3);
            Matrix4x4 m = Matrix4x4.TRS(pos, rot, scale);
            Vector3 p = new Vector3(0.3f, 0.7f, -1.1f);
            AssertVec(rot * Vector3.Scale(p, scale) + pos, m.MultiplyPoint3x4(p), 1e-4f);
            AssertVec(rot * Vector3.Scale(new Vector3(1, 0, 0), scale), m.MultiplyVector(new Vector3(1, 0, 0)), 1e-4f);
        }

        [Fact]
        public void Matrix_Transpose_And_Multiply_Vector4()
        {
            Matrix4x4 m = Matrix4x4.TRS(new Vector3(4, 5, 6), Quaternion.identity, Vector3.one);
            Matrix4x4 t = m.transpose;
            Assert.Equal(m.m03, t.m30);
            Vector4 v = m * new Vector4(1, 1, 1, 1);
            Assert.Equal(5f, v.x);
            Assert.Equal(6f, v.y);
            Assert.Equal(7f, v.z);
            Assert.Equal(1f, v.w);
        }

        [Fact]
        public void Matrix_Perspective_Entries()
        {
            Matrix4x4 p = Matrix4x4.Perspective(90f, 2f, 1f, 100f);
            AssertNear(1f / 2f, p.m00, 1e-5f);   // f/aspect, f = 1/tan(45deg) = 1
            AssertNear(1f, p.m11, 1e-5f);
            AssertNear(-1f, p.m32, 1e-6f);
            AssertNear((100f + 1f) / (1f - 100f), p.m22, 1e-4f);
        }

        [Fact]
        public void Matrix_Ortho_MapsCorners()
        {
            Matrix4x4 o = Matrix4x4.Ortho(-1, 1, -1, 1, 0, 10);
            Vector3 corner = o.MultiplyPoint(new Vector3(1, 1, 0));
            AssertVec(new Vector3(1, 1, -1), corner, 1e-5f);
        }

        // ---- Rect / Bounds / Ray / Plane ----

        [Fact]
        public void Rect_Edges_Contains()
        {
            Rect r = new Rect(10, 20, 30, 40);
            Assert.Equal(10f, r.xMin);
            Assert.Equal(40f, r.xMax);
            Assert.Equal(20f, r.yMin);
            Assert.Equal(60f, r.yMax);
            Assert.Equal(new Vector2(25, 40), r.center);
            Assert.True(r.Contains(new Vector2(10, 20)));
            Assert.False(r.Contains(new Vector2(40, 20))); // xMax exclusive
            Assert.False(r.Contains(new Vector2(5, 30)));
            r.xMax = 50f;
            Assert.Equal(40f, r.width);
            Rect mm = Rect.MinMaxRect(0, 0, 4, 6);
            Assert.Equal(4f, mm.width);
            Assert.Equal(6f, mm.height);
        }

        [Fact]
        public void Bounds_MinMax_Contains()
        {
            Bounds b = new Bounds(new Vector3(0, 0, 0), new Vector3(2, 4, 6));
            AssertVec(new Vector3(-1, -2, -3), b.min);
            AssertVec(new Vector3(1, 2, 3), b.max);
            AssertVec(new Vector3(2, 4, 6), b.size);
            Assert.True(b.Contains(new Vector3(0.5f, 0.5f, 0.5f)));
            Assert.False(b.Contains(new Vector3(5, 0, 0)));
            b.Encapsulate(new Vector3(10, 0, 0));
            AssertNear(10f, b.max.x);
        }

        [Fact]
        public void Ray_Normalizes_And_GetPoint()
        {
            Ray r = new Ray(new Vector3(1, 1, 1), new Vector3(0, 0, 5));
            AssertVec(new Vector3(0, 0, 1), r.direction);
            AssertVec(new Vector3(1, 1, 4), r.GetPoint(3f));
        }

        [Fact]
        public void Plane_Raycast_HitsGround()
        {
            Plane ground = new Plane(Vector3.up, Vector3.zero);
            Ray down = new Ray(new Vector3(0, 10, 0), Vector3.down);
            float enter = 0f;
            Assert.True(ground.Raycast(down, ref enter));
            AssertNear(10f, enter);
            Ray away = new Ray(new Vector3(0, 10, 0), Vector3.up);
            Assert.False(ground.Raycast(away, ref enter));
            Ray parallel = new Ray(new Vector3(0, 10, 0), Vector3.right);
            Assert.False(ground.Raycast(parallel, ref enter));
        }

        [Fact]
        public void Plane_FromThreePoints_And_Distance()
        {
            Plane p = new Plane(new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 0, 1));
            AssertVec(Vector3.up * -1f, p.normal);
            AssertNear(0f, p.GetDistanceToPoint(new Vector3(5, 0, 5)));
        }

        // ---- Mathf / Random / LayerMask / Color ----

        [Fact]
        public void Mathf_Repeat_PingPong_DeltaAngle()
        {
            AssertNear(1f, Mathf.Repeat(11f, 10f));
            AssertNear(8f, Mathf.PingPong(12f, 10f));
            AssertNear(-40f, Mathf.DeltaAngle(10f, 330f));
            AssertNear(20f, Mathf.DeltaAngle(350f, 10f));
            AssertNear(-20f, Mathf.DeltaAngle(10f, 350f));
        }

        [Fact]
        public void Mathf_LerpAngle_TakesShortWay()
        {
            // Shortest path from 350 to 10 is +20; midpoint is 360 (equivalent to 0 mod 360).
            AssertNear(360f, Mathf.LerpAngle(350f, 10f, 0.5f));
        }

        [Fact]
        public void Mathf_Approximately_Rounding()
        {
            Assert.True(Mathf.Approximately(0.1f + 0.2f, 0.3f));
            Assert.False(Mathf.Approximately(1f, 1.01f));
            Assert.Equal(2, Mathf.RoundToInt(2.5f)); // Unity rounds half to even
            Assert.Equal(3, Mathf.CeilToInt(2.1f));
            Assert.Equal(2, Mathf.FloorToInt(2.9f));
        }

        [Fact]
        public void Random_Range_Int_ExclusiveMax()
        {
            Random.seed = 1;
            for (int i = 0; i < 2000; i++)
            {
                int v = Random.Range(0, 3);
                Assert.True(v >= 0 && v < 3, $"got {v}");
            }
            Assert.Equal(5, Random.Range(5, 5));
        }

        [Fact]
        public void Random_Seed_IsDeterministic()
        {
            Random.seed = 42;
            float a = Random.value;
            Vector3 p = Random.insideUnitSphere;
            Random.seed = 42;
            Assert.Equal(a, Random.value);
            Assert.Equal(p, Random.insideUnitSphere);
            Assert.True(p.magnitude <= 1f + 1e-6f);
        }

        [Fact]
        public void Random_OnUnitSphere_HasUnitLength()
        {
            Random.seed = 7;
            for (int i = 0; i < 100; i++)
                AssertNear(1f, Random.onUnitSphere.magnitude, 1e-4f);
        }

        [Fact]
        public void LayerMask_NameTable()
        {
            LayerMask.ClearLayers();
            LayerMask.RegisterLayer(8, "Enemy");
            LayerMask.RegisterLayer(9, "Player");
            Assert.Equal(8, LayerMask.NameToLayer("Enemy"));
            Assert.Equal("Player", LayerMask.LayerToName(9));
            Assert.Equal(-1, LayerMask.NameToLayer("Nope"));
            Assert.Equal((1 << 8) | (1 << 9), LayerMask.GetMask("Enemy", "Player"));
            LayerMask m = LayerMask.GetMask("Enemy");
            int asInt = m;
            Assert.Equal(1 << 8, asInt);
            LayerMask.ClearLayers();
        }

        [Fact]
        public void Color_Ops_Lerp_And_Conversions()
        {
            Color a = new Color(1, 0, 0, 1);
            Color b = new Color(0, 0, 1, 0.5f);
            Color mid = Color.Lerp(a, b, 0.5f);
            AssertNear(0.5f, mid.r);
            AssertNear(0.75f, mid.a);
            Assert.True(Color.red == new Color(1, 0, 0, 1));
            Assert.True(Color.red != Color.blue);
            Vector4 asV4 = Color.white;
            Assert.Equal(new Vector4(1, 1, 1, 1), asV4);
            Color32 c32 = Color.red;
            Assert.Equal((byte)255, c32.r);
            Assert.Equal((byte)0, c32.g);
            Color back = c32;
            AssertNear(1f, back.r);
        }

        [Fact]
        public void Color_HSV_RoundTrip()
        {
            Color c = new Color(0.2f, 0.6f, 0.9f, 1f);
            float h, s, v;
            Color.RGBToHSV(c, out h, out s, out v);
            Color back = Color.HSVToRGB(h, s, v);
            AssertNear(c.r, back.r, 1e-4f);
            AssertNear(c.g, back.g, 1e-4f);
            AssertNear(c.b, back.b, 1e-4f);
        }
    }
}
