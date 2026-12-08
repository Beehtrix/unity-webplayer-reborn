#nullable enable

using System;
using UnityEngine;

namespace Uwp.Backend.SilkGL;

/// <summary>
/// Matrix helpers for the scene pass. Shim matrices are column-vector, m[row, col], Unity left-handed:
/// the camera looks down +Z and its view matrix maps world to a left-handed view space.
/// GL wants a right-handed view looking down -Z with clip depth in [-1, 1], so the view is mirrored
/// on Z (flip row 2) and a GL perspective/orthographic projection is built from the camera lens fields.
/// All matrices here are row-major float[16]; use <see cref="ToColumnMajor"/> before a GL upload.
/// </summary>
public static class SceneMath
{
    public static float[] Identity()
    {
        return new float[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
    }

    /// <summary>Converts a shim matrix (m[row, col]) to row-major floats.</summary>
    public static float[] FromShim(Matrix4x4 m)
    {
        float[] r = new float[16];
        for (int row = 0; row < 4; row++)
            for (int col = 0; col < 4; col++)
                r[row * 4 + col] = m[row, col];
        return r;
    }

    public static float[] Multiply(float[] a, float[] b)
    {
        float[] r = new float[16];
        for (int row = 0; row < 4; row++)
            for (int col = 0; col < 4; col++)
            {
                float s = 0f;
                for (int k = 0; k < 4; k++) s += a[row * 4 + k] * b[k * 4 + col];
                r[row * 4 + col] = s;
            }
        return r;
    }

    /// <summary>Row-major to column-major (the layout glUniformMatrix4 expects with transpose = false).</summary>
    public static float[] ToColumnMajor(float[] rowMajor)
    {
        float[] r = new float[16];
        for (int row = 0; row < 4; row++)
            for (int col = 0; col < 4; col++)
                r[col * 4 + row] = rowMajor[row * 4 + col];
        return r;
    }

    /// <summary>Unity world-to-camera (left-handed) followed by the Z mirror into GL view space.</summary>
    public static float[] GlView(Camera camera)
    {
        float[] v = FromShim(camera.worldToCameraMatrix);
        // Mirror Z: negate the third row. View-space z then points down -Z for visible geometry.
        v[8] = -v[8];
        v[9] = -v[9];
        v[10] = -v[10];
        v[11] = -v[11];
        return v;
    }

    /// <summary>
    /// GL projection from the camera lens fields. fieldOfView is vertical (Unity convention).
    /// Perspective: w_clip = -z_eye = Unity view z, so the NDC x/y agree with Camera.WorldToViewportPoint.
    /// </summary>
    public static float[] GlProjection(Camera camera)
    {
        float n = camera.nearClipPlane, f = camera.farClipPlane;
        float aspect = camera.aspect;
        float[] p = new float[16];
        if (camera.orthographic)
        {
            float s = camera.orthographicSize;
            p[0] = 1f / (s * aspect);
            p[5] = 1f / s;
            p[10] = -2f / (f - n);
            p[11] = -(f + n) / (f - n);
            p[15] = 1f;
        }
        else
        {
            float t = (float)Math.Tan(camera.fieldOfView * Math.PI / 360.0);
            p[0] = 1f / (t * aspect);
            p[5] = 1f / t;
            p[10] = (f + n) / (n - f);
            p[11] = 2f * f * n / (n - f);
            p[14] = -1f;
        }
        return p;
    }

    /// <summary>Projection * GlView: maps world points straight to GL clip space.</summary>
    public static float[] ViewProjection(Camera camera)
    {
        return Multiply(GlProjection(camera), GlView(camera));
    }

    /// <summary>Transforms a point with a row-major matrix; returns clip-space (x, y, z, w).</summary>
    public static void TransformPoint(float[] m, float x, float y, float z,
                                      out float ox, out float oy, out float oz, out float ow)
    {
        ox = m[0] * x + m[1] * y + m[2] * z + m[3];
        oy = m[4] * x + m[5] * y + m[6] * z + m[7];
        oz = m[8] * x + m[9] * y + m[10] * z + m[11];
        ow = m[12] * x + m[13] * y + m[14] * z + m[15];
    }

    /// <summary>Inverse-transpose of the upper-left 3x3 of a model matrix (row-major 3x3), for normals.</summary>
    public static float[] NormalMatrix3(float[] model)
    {
        float a = model[0], b = model[1], c = model[2];
        float d = model[4], e = model[5], f = model[6];
        float g = model[8], h = model[9], i = model[10];

        float c00 = e * i - f * h;
        float c01 = -(d * i - f * g);
        float c02 = d * h - e * g;
        float det = a * c00 + b * c01 + c * c02;
        if (Math.Abs(det) < 1e-12f) return new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 };

        // inverse = adjugate / det; the adjugate is the transpose of the cofactor matrix,
        // so inverse-transpose = cofactor / det.
        float inv = 1f / det;
        float c10 = -(b * i - c * h), c11 = a * i - c * g, c12 = -(a * h - b * g);
        float c20 = b * f - c * e, c21 = -(a * f - c * d), c22 = a * e - b * d;
        return new float[]
        {
            c00 * inv, c01 * inv, c02 * inv,
            c10 * inv, c11 * inv, c12 * inv,
            c20 * inv, c21 * inv, c22 * inv,
        };
    }

    /// <summary>Row-major 3x3 to column-major (for mat3 uniforms).</summary>
    public static float[] ToColumnMajor3(float[] rowMajor)
    {
        float[] r = new float[9];
        for (int row = 0; row < 3; row++)
            for (int col = 0; col < 3; col++)
                r[col * 3 + row] = rowMajor[row * 3 + col];
        return r;
    }
}
