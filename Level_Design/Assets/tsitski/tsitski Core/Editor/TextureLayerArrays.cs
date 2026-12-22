using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Tsitski.Core {
    public static class TextureLayerArrays {
        private const string BlitShaderName = "Hidden/tsitski/Texture Array Blit";
        private static readonly HashSet<ITextureLayerSet> Pending = new();

        public static void QueueBuild(ITextureLayerSet set) {
            if (set is not Object asset || !asset || !EditorUtility.IsPersistent(asset) || Pending.Contains(set))
                return;

            Pending.Add(set);
            EditorApplication.delayCall += () => {
                Pending.Remove(set);
                ApplyFilterModes(set);
                if (asset && !EditorApplication.isPlayingOrWillChangePlaymode && !UpToDate(set))
                    Build(set);
            };
        }

        public static string Hash(ITextureLayerSet set) {
            StringBuilder builder = new();
            builder.Append((int)set.arrayResolution).Append('|').Append((int)set.arrayCompression).Append('|');
            foreach (int kind in new[] { 0, 1, 2 }) {
                Texture2D reference = SourceReference(set, kind);
                builder.Append(reference ? (int)reference.filterMode : -1).Append(':').Append(reference ? reference.anisoLevel : -1).Append('|');
            }
            int count = set.LayerCount();
            for (int i = 0; i < count; i++) {
                TsitskiTextureLayer layer = set.textureLayers[i];
                builder.Append(TextureHash(layer?.diffuse)).Append(',')
                    .Append(TextureHash(layer?.normalMap)).Append(',')
                    .Append(TextureHash(layer?.maskMap)).Append(';');
            }

            return builder.ToString();
        }

        private static string TextureHash(Texture texture) {
            if (!texture)
                return "-";
            string path = AssetDatabase.GetAssetPath(texture);
            return string.IsNullOrEmpty(path) ? texture.GetHashCode().ToString() : AssetDatabase.GetAssetDependencyHash(path).ToString();
        }

        public static bool UpToDate(ITextureLayerSet set) {
            int count = Mathf.Max(1, set.LayerCount());
            return set.arrayHash == Hash(set) && set.albedoArray && set.normalArray && set.maskArray &&
                   set.albedoArray.depth >= count && set.normalArray.depth >= count && set.maskArray.depth >= count;
        }

        public static void ApplyFilterModes(ITextureLayerSet set) {
            if (set is not Object asset || !asset)
                return;
            set.InitFilterModes();
            ApplyFilterMode(set.albedoArray, set.arrayFilterMode);
            ApplyFilterMode(set.normalArray, set.arrayFilterMode);
            ApplyFilterMode(set.maskArray, set.maskArrayFilterMode);
        }

        private static void ApplyFilterMode(Texture2DArray array, FilterMode mode) {
            if (!array || array.filterMode == mode)
                return;
            array.filterMode = mode;
            EditorUtility.SetDirty(array);
        }

        public static void Build(ITextureLayerSet set) {
            if (set is not Object asset || !asset)
                return;
            set.InitFilterModes();

            Shader blitShader = Shader.Find(BlitShaderName);
            if (!blitShader) {
                Debug.LogError("tsitski: the texture array blit shader is missing.");
                return;
            }

            Material blit = new(blitShader) { hideFlags = HideFlags.HideAndDontSave };
            int count = Mathf.Max(1, set.LayerCount());
            int resolution = (int)set.arrayResolution;

            try {
                Texture2DArray albedo = BuildArray(set, asset.name, blit, count, resolution, false, 0, "Albedo");
                Texture2DArray normal = BuildArray(set, asset.name, blit, count, resolution, true, 1, "Normal");
                Texture2DArray mask = BuildArray(set, asset.name, blit, count, resolution, true, 2, "Mask");

                string path = AssetDatabase.GetAssetPath(asset);
                foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Texture2DArray>())
                    Object.DestroyImmediate(sub, true);

                AssetDatabase.AddObjectToAsset(albedo, asset);
                AssetDatabase.AddObjectToAsset(normal, asset);
                AssetDatabase.AddObjectToAsset(mask, asset);
                set.albedoArray = albedo;
                set.normalArray = normal;
                set.maskArray = mask;
                set.arrayHash = Hash(set);
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
            }
            finally {
                Object.DestroyImmediate(blit);
                EditorUtility.ClearProgressBar();
            }

            set.NotifyChanged();
        }

        private static Texture2DArray BuildArray(ITextureLayerSet set, string setName, Material blit, int count, int resolution, bool linear, int kind, string label) {
            TextureFormat format = set.arrayCompression switch {
                TextureArrayCompression.Fast => TextureFormat.DXT5,
                TextureArrayCompression.HighQuality => TextureFormat.BC7,
                _ => TextureFormat.RGBA32
            };

            Texture2D reference = SourceReference(set, kind);
            Texture2DArray array = new(resolution, resolution, count, format, true, linear) {
                name = $"{setName} {label}",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = kind == 2 ? set.maskArrayFilterMode : set.arrayFilterMode,
                anisoLevel = reference ? reference.anisoLevel : 4
            };

            for (int slice = 0; slice < count; slice++) {
                EditorUtility.DisplayProgressBar("tsitski", $"Building {label} texture array ({slice + 1}/{count})",
                    (kind * count + slice) / (3f * count));

                TsitskiTextureLayer layer = slice < set.textureLayers.Count ? set.textureLayers[slice] : null;
                Texture source = kind switch {
                    0 => layer?.diffuse,
                    1 => layer?.normalMap,
                    _ => layer?.maskMap
                };
                if (!source)
                    source = null;
                Color fill = kind switch {
                    0 => new Color(0.5f, 0.5f, 0.5f, 1f),
                    1 => new Color(1f, 0.5f, 1f, 0.5f),
                    _ => new Color(0f, 1f, 0.5f, 0f)
                };

                Texture2D texture = RenderSlice(blit, source, resolution, linear, kind == 1 ? 1 : 0, fill);
                if (format != TextureFormat.RGBA32)
                    EditorUtility.CompressTexture(texture, format,
                        format == TextureFormat.BC7 ? TextureCompressionQuality.Normal : TextureCompressionQuality.Fast);

                for (int mip = 0; mip < texture.mipmapCount && mip < array.mipmapCount; mip++)
                    array.SetPixelData(texture.GetPixelData<byte>(mip), mip, slice);

                Object.DestroyImmediate(texture);
            }

            array.Apply(false, false);
            return array;
        }

        private static Texture2D SourceReference(ITextureLayerSet set, int kind) {
            Texture2D fallback = null;
            foreach (TsitskiTextureLayer layer in set.textureLayers) {
                if (layer == null)
                    continue;
                Texture2D texture = kind switch {
                    0 => layer.diffuse,
                    1 => layer.normalMap,
                    _ => layer.maskMap
                };
                if (texture)
                    return texture;
                if (!fallback && layer.diffuse)
                    fallback = layer.diffuse;
            }

            return fallback;
        }

        private static Texture2D RenderSlice(Material blit, Texture source, int resolution, bool linear, int mode, Color fill) {
            RenderTexture previous = RenderTexture.active;
            RenderTexture target = RenderTexture.GetTemporary(resolution, resolution, 0, RenderTextureFormat.ARGB32,
                linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);

            if (source) {
                blit.SetFloat("_Mode", mode);
                Graphics.Blit(source, target, blit);
            }
            else {
                RenderTexture.active = target;
                GL.Clear(false, true, linear ? fill : fill.linear);
            }

            RenderTexture.active = target;
            Texture2D texture = new(resolution, resolution, TextureFormat.RGBA32, true, linear);
            texture.ReadPixels(new Rect(0, 0, resolution, resolution), 0, 0, false);
            texture.Apply(true, false);

            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            return texture;
        }

        public static IEnumerable<ITextureLayerSet> AllSets() {
            foreach (Type type in TypeCache.GetTypesDerivedFrom<ITextureLayerSet>()) {
                if (!typeof(ScriptableObject).IsAssignableFrom(type) || type.IsAbstract)
                    continue;
                foreach (string guid in AssetDatabase.FindAssets($"t:{type.Name}"))
                    if (AssetDatabase.LoadAssetAtPath(AssetDatabase.GUIDToAssetPath(guid), type) is ITextureLayerSet set)
                        yield return set;
            }
        }
    }

    internal class TextureLayerPostprocessor : AssetPostprocessor {
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom) {
            if (imported.Length == 0)
                return;

            HashSet<string> paths = new(imported);
            EditorApplication.delayCall += () => {
                foreach (ITextureLayerSet set in TextureLayerArrays.AllSets().ToList()) {
                    if (!UsesAny(set, paths))
                        continue;

                    if (!TextureLayerArrays.UpToDate(set))
                        TextureLayerArrays.Build(set);
                    else
                        set.NotifyChanged();
                }
            };
        }

        private static bool UsesAny(ITextureLayerSet set, HashSet<string> paths) {
            foreach (TsitskiTextureLayer layer in set.textureLayers) {
                if (layer == null)
                    continue;
                if (layer.diffuse && paths.Contains(AssetDatabase.GetAssetPath(layer.diffuse)) ||
                    layer.normalMap && paths.Contains(AssetDatabase.GetAssetPath(layer.normalMap)) ||
                    layer.maskMap && paths.Contains(AssetDatabase.GetAssetPath(layer.maskMap)))
                    return true;
            }

            return false;
        }
    }
}
