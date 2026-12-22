using System.Collections.Generic;
using UnityEngine;

namespace Tsitski.Core {
    public struct TsitskiBrush {
        public Vector3 center;
        public Vector3 normal;
        public float radius;
        public float strength;
        public float hardness;
        public Texture2D mask;
        public float rotation;

        public TsitskiBrush(Vector3 center, float radius, float strength = 1f, float hardness = 0.5f) {
            this.center = center;
            normal = Vector3.up;
            this.radius = radius;
            this.strength = strength;
            this.hardness = hardness;
            mask = null;
            rotation = 0f;
        }

        public static float Falloff(float t, float hardness) {
            if (t >= 1f)
                return 0f;
            if (t <= hardness)
                return 1f;
            float s = (t - hardness) / Mathf.Max(1e-4f, 1f - hardness);
            return 1f - s * s * (3f - 2f * s);
        }

        public static float Rate(float strength, float dt) => 1f - Mathf.Pow(1f - Mathf.Clamp01(strength) * 0.95f, dt * 30f);
    }

    public sealed class BrushFrame {
        private readonly TsitskiBrush _brush;
        private readonly Vector3 _u;
        private readonly Vector3 _v;
        private readonly Vector3 _n;
        private readonly float[] _mask;
        private readonly int _maskSize;
        private readonly float _cos;
        private readonly float _sin;

        public BrushFrame(TsitskiBrush brush) {
            _brush = brush;
            _n = brush.normal.sqrMagnitude > 1e-6f ? brush.normal.normalized : Vector3.up;
            _u = Vector3.Cross(_n, Mathf.Abs(_n.y) < 0.99f ? Vector3.up : Vector3.forward).normalized;
            if (Mathf.Abs(_n.y) >= 0.99f)
                _u = Vector3.right;
            _v = Vector3.Cross(_n, _u).normalized;
            _mask = BrushMasks.Get(brush.mask, out _maskSize);
            float angle = brush.rotation * Mathf.Deg2Rad;
            _cos = Mathf.Cos(angle);
            _sin = Mathf.Sin(angle);
        }

        public float Planar(Vector3 position) {
            Vector3 offset = position - _brush.center;
            Vector3 flat = offset - _n * Vector3.Dot(offset, _n);
            return Weight(flat, flat.magnitude);
        }

        public float Spherical(Vector3 position) {
            Vector3 offset = position - _brush.center;
            Vector3 flat = offset - _n * Vector3.Dot(offset, _n);
            return Weight(flat, offset.magnitude);
        }

        private float Weight(Vector3 flat, float distance) {
            float radius = Mathf.Max(1e-3f, _brush.radius);
            float falloff = TsitskiBrush.Falloff(distance / radius, _brush.hardness);
            if (falloff <= 0f || _mask == null)
                return falloff;

            float x = Vector3.Dot(flat, _u) / radius;
            float y = Vector3.Dot(flat, _v) / radius;
            float rx = x * _cos - y * _sin;
            float ry = x * _sin + y * _cos;
            return falloff * SampleMask(rx * 0.5f + 0.5f, ry * 0.5f + 0.5f);
        }

        private float SampleMask(float u, float v) {
            if (u < 0f || v < 0f || u > 1f || v > 1f)
                return 0f;

            float fx = u * (_maskSize - 1);
            float fy = v * (_maskSize - 1);
            int x0 = Mathf.Min((int)fx, _maskSize - 2);
            int y0 = Mathf.Min((int)fy, _maskSize - 2);
            float tx = fx - x0;
            float ty = fy - y0;
            float a = Mathf.Lerp(_mask[y0 * _maskSize + x0], _mask[y0 * _maskSize + x0 + 1], tx);
            float b = Mathf.Lerp(_mask[(y0 + 1) * _maskSize + x0], _mask[(y0 + 1) * _maskSize + x0 + 1], tx);
            return Mathf.Lerp(a, b, ty);
        }
    }

    public static class BrushMasks {
        private const int _size = 128;
        private static readonly Dictionary<Texture2D, float[]> Cache = new();
        private static readonly Dictionary<Texture2D, uint> Versions = new();

        public static float[] Get(Texture2D texture, out int size) {
            size = _size;
            if (!texture)
                return null;

            if (Cache.TryGetValue(texture, out float[] values) && Versions.TryGetValue(texture, out uint version) && version == texture.updateCount)
                return values;

            RenderTexture previous = RenderTexture.active;
            RenderTexture target = RenderTexture.GetTemporary(_size, _size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(texture, target);
            RenderTexture.active = target;
            Texture2D read = new(_size, _size, TextureFormat.RGBA32, false, true);
            read.ReadPixels(new Rect(0, 0, _size, _size), 0, 0, false);
            read.Apply(false);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);

            Color32[] pixels = read.GetPixels32();
            Object.DestroyImmediate(read);

            values = new float[_size * _size];
            for (int i = 0; i < values.Length; i++)
                values[i] = pixels[i].r / 255f * (pixels[i].a / 255f);

            Cache[texture] = values;
            Versions[texture] = texture.updateCount;
            return values;
        }
    }
}
