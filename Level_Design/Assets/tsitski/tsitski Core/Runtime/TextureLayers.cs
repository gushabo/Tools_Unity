using System;
using System.Collections.Generic;
using UnityEngine;

namespace Tsitski.Core {
    public enum TextureArrayResolution {
        [InspectorName("256")] _256 = 256,
        [InspectorName("512")] _512 = 512,
        [InspectorName("1024")] _1024 = 1024,
        [InspectorName("2048")] _2048 = 2048
    }

    public enum TextureArrayCompression {
        None,
        Fast,
        HighQuality
    }

    [Serializable]
    public class TsitskiTextureLayer {
        [HideInInspector] public int id;
        [Tooltip(CoreTooltips.LayerName)] public string name = "New Layer";
        [Tooltip(CoreTooltips.LayerDiffuse)] public Texture2D diffuse;
        [Tooltip(CoreTooltips.LayerNormal)] public Texture2D normalMap;
        [Tooltip(CoreTooltips.LayerMask)] public Texture2D maskMap;
        [Tooltip(CoreTooltips.LayerTileSize)] public Vector2 tileSize = new(15f, 15f);
        [Tooltip(CoreTooltips.LayerTileOffset)] public Vector2 tileOffset;
        [Tooltip(CoreTooltips.LayerTint)] public Color tint = Color.white;
        [Tooltip(CoreTooltips.LayerNormalScale)] [Range(0f, 2f)] public float normalScale = 1f;
        [Tooltip(CoreTooltips.LayerMetallic)] [Range(0f, 1f)] public float metallic;
        [Tooltip(CoreTooltips.LayerSmoothness)] [Range(0f, 1f)] public float smoothness = 0.2f;
        [Tooltip(CoreTooltips.LayerMaskRemapMin)] public Vector4 maskRemapMin = Vector4.zero;
        [Tooltip(CoreTooltips.LayerMaskRemapMax)] public Vector4 maskRemapMax = Vector4.one;
        [Tooltip(CoreTooltips.LayerDisplacement)] [Range(0f, 2f)] public float displacement = 1f;

        public static TsitskiTextureLayer From(TerrainLayer source) {
            TsitskiTextureLayer layer = new();
            if (!source)
                return layer;

            layer.name = source.name;
            layer.diffuse = source.diffuseTexture;
            layer.normalMap = source.normalMapTexture;
            layer.maskMap = source.maskMapTexture;
            layer.tileSize = source.tileSize;
            layer.tileOffset = source.tileOffset;
            Vector4 remap = source.diffuseRemapMax;
            layer.tint = new Color(remap.x, remap.y, remap.z, 1f);
            layer.normalScale = source.normalScale;
            layer.metallic = source.metallic;
            layer.smoothness = source.smoothness;
            layer.maskRemapMin = source.maskMapRemapMin;
            layer.maskRemapMax = source.maskMapRemapMax;
            return layer;
        }
    }

    public interface ITextureLayerSet {
        List<TsitskiTextureLayer> textureLayers { get; }
        int maxTextureLayers { get; }
        TextureArrayResolution arrayResolution { get; }
        TextureArrayCompression arrayCompression { get; }
        FilterMode arrayFilterMode { get; set; }
        FilterMode maskArrayFilterMode { get; set; }
        bool arrayFilterModesSet { get; set; }
        Texture2DArray albedoArray { get; set; }
        Texture2DArray normalArray { get; set; }
        Texture2DArray maskArray { get; set; }
        string arrayHash { get; set; }
        void NotifyChanged();
    }

    public static class TextureLayerSets {
        public static readonly int AlbedoArrayId = Shader.PropertyToID("_AlbedoArray");
        public static readonly int NormalArrayId = Shader.PropertyToID("_NormalArray");
        public static readonly int MaskArrayId = Shader.PropertyToID("_MaskArray");
        public static readonly int LayerDataId = Shader.PropertyToID("_LayerData");
        public const int LayerDataRows = 6;

        private static Texture2DArray _fallbackAlbedo;
        private static Texture2DArray _fallbackNormal;
        private static Texture2DArray _fallbackMask;

        public static void InitFilterModes(this ITextureLayerSet set) {
            if (set.arrayFilterModesSet)
                return;
            if (set.albedoArray)
                set.arrayFilterMode = set.albedoArray.filterMode;
            if (set.maskArray)
                set.maskArrayFilterMode = set.maskArray.filterMode;
            set.arrayFilterModesSet = true;
        }

        public static int LayerCount(this ITextureLayerSet set) => Mathf.Min(set.textureLayers.Count, set.maxTextureLayers);

        public static bool ArraysValid(this ITextureLayerSet set) {
            int count = set.LayerCount();
            return set.albedoArray && set.normalArray && set.maskArray &&
                   set.albedoArray.depth >= count && set.normalArray.depth >= count && set.maskArray.depth >= count;
        }

        public static bool EnsureLayerIds(this ITextureLayerSet set) {
            bool changed = false;
            HashSet<int> used = new();
            int next = 1;
            foreach (TsitskiTextureLayer layer in set.textureLayers)
                if (layer != null)
                    next = Mathf.Max(next, layer.id + 1);

            foreach (TsitskiTextureLayer layer in set.textureLayers) {
                if (layer == null || layer.id > 0 && used.Add(layer.id))
                    continue;
                layer.id = next++;
                used.Add(layer.id);
                changed = true;
            }

            return changed;
        }

        public static int LayerIndex(this ITextureLayerSet set, int id) {
            List<TsitskiTextureLayer> layers = set.textureLayers;
            int count = set.LayerCount();
            for (int i = 0; i < count; i++)
                if (layers[i] != null && layers[i].id == id)
                    return i;
            return -1;
        }

        public static bool SyncLayerNames(this ITextureLayerSet set) {
            bool changed = false;
            foreach (TsitskiTextureLayer layer in set.textureLayers) {
                if (layer == null || !layer.diffuse || layer.name == layer.diffuse.name)
                    continue;
                layer.name = layer.diffuse.name;
                changed = true;
            }

            return changed;
        }

        public static void ApplyArrays(this ITextureLayerSet set, Material material, bool arraysValid) {
            material.SetTexture(AlbedoArrayId, arraysValid ? set.albedoArray : FallbackAlbedo);
            material.SetTexture(NormalArrayId, arraysValid ? set.normalArray : FallbackNormal);
            material.SetTexture(MaskArrayId, arraysValid ? set.maskArray : FallbackMask);
        }

        public static Texture2D CreateLayerData(int width, string name, HideFlags hideFlags = HideFlags.None) => new(Mathf.Max(1, width), LayerDataRows, TextureFormat.RGBAFloat, false, true) {
            name = name,
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = hideFlags
        };

        public static void FillLayerData(Texture2D target, IList<TsitskiTextureLayer> layers, bool arraysValid) {
            int width = target.width;
            Color[] pixels = new Color[width * LayerDataRows];
            for (int i = 0; i < width; i++) {
                TsitskiTextureLayer layer = arraysValid && i < layers.Count ? layers[i] : null;

                Vector2 tile = layer?.tileSize ?? new Vector2(15f, 15f);
                tile.x = Mathf.Max(0.001f, tile.x);
                tile.y = Mathf.Max(0.001f, tile.y);
                Vector2 offset = layer?.tileOffset ?? Vector2.zero;
                pixels[i] = new Color(1f / tile.x, 1f / tile.y, offset.x / tile.x, offset.y / tile.y);

                Color tint = layer?.tint ?? Color.white;
                pixels[width + i] = new Color(0f, 0f, 0f, layer?.normalScale ?? 1f);
                pixels[width * 2 + i] = new Color(tint.r, tint.g, tint.b, 1f);

                if (layer != null && layer.maskMap) {
                    pixels[width * 3 + i] = layer.maskRemapMin;
                    pixels[width * 4 + i] = layer.maskRemapMax;
                }
                else {
                    Color constant = new(layer?.metallic ?? 0f, 1f, 0.5f, layer?.smoothness ?? 0f);
                    pixels[width * 3 + i] = constant;
                    pixels[width * 4 + i] = constant;
                }

                pixels[width * 5 + i] = new Color(layer?.displacement ?? 0f, layer != null && layer.normalMap ? 1f : 0f, 0f, 0f);
            }

            target.SetPixels(pixels);
            target.Apply(false, false);
        }

        private static Texture2DArray FallbackAlbedo => _fallbackAlbedo ? _fallbackAlbedo : _fallbackAlbedo = SolidArray(new Color(0.5f, 0.5f, 0.5f, 1f), false, "Fallback Albedo");
        private static Texture2DArray FallbackNormal => _fallbackNormal ? _fallbackNormal : _fallbackNormal = SolidArray(new Color(0.5f, 0.5f, 1f, 1f), true, "Fallback Normal");
        private static Texture2DArray FallbackMask => _fallbackMask ? _fallbackMask : _fallbackMask = SolidArray(new Color(0f, 1f, 0.5f, 0.2f), true, "Fallback Mask");

        private static Texture2DArray SolidArray(Color color, bool linear, string arrayName) {
            Texture2DArray array = new(4, 4, 1, TextureFormat.RGBA32, false, linear) {
                name = arrayName,
                hideFlags = HideFlags.HideAndDontSave
            };
            Color[] pixels = new Color[16];
            Array.Fill(pixels, color);
            array.SetPixels(pixels, 0);
            array.Apply(false, true);
            return array;
        }
    }
}
