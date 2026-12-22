using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Object = UnityEngine.Object;

namespace Tsitski.Core {
    public class TextureLayerImportWindow : EditorWindow {
        private enum MapType {
            Albedo,
            Normal,
            Mask,
            Metallic,
            Occlusion,
            Roughness,
            Smoothness,
            Height,
            Arm,
            Emission
        }

        private sealed class TokenType {
            public string token;
            public MapType type;
        }

        private sealed class TextureSet {
            public string name;
            public string folder;
            public readonly Dictionary<MapType, Texture2D> maps = new();
            public bool albedoExplicit;
            public bool normalIsDirectX;
            public Vector2 tileSize;
        }

        private const string _folderKey = "tsitski.LayerImport.Folder";
        private const string _renameKey = "tsitski.LayerImport.Rename";
        private const string _packKey = "tsitski.LayerImport.Pack";
        private const string _deleteZipsKey = "tsitski.LayerImport.DeleteZips";
        private const string _tileXKey = "tsitski.LayerImport.TileX";
        private const string _tileYKey = "tsitski.LayerImport.TileY";

        private static readonly TokenType[] Tokens = {
            T("basecolor", MapType.Albedo), T("albedo", MapType.Albedo), T("diffuse", MapType.Albedo), T("diff", MapType.Albedo),
            T("color", MapType.Albedo), T("col", MapType.Albedo),
            T("normal", MapType.Normal), T("norm", MapType.Normal), T("nrm", MapType.Normal), T("nor", MapType.Normal),
            T("maskmap", MapType.Mask), T("mask", MapType.Mask),
            T("metallic", MapType.Metallic), T("metalness", MapType.Metallic), T("metal", MapType.Metallic),
            T("ambientocclusion", MapType.Occlusion), T("occlusion", MapType.Occlusion), T("ao", MapType.Occlusion),
            T("roughness", MapType.Roughness), T("rough", MapType.Roughness),
            T("smoothness", MapType.Smoothness), T("smooth", MapType.Smoothness), T("gloss", MapType.Smoothness),
            T("displacement", MapType.Height), T("height", MapType.Height), T("disp", MapType.Height),
            T("arm", MapType.Arm),
            T("emissive", MapType.Emission), T("emission", MapType.Emission)
        };

        private static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".exr", ".tga", ".tif", ".tiff" };
        private static readonly string[] NoiseTokens = { "png", "jpg", "jpeg", "exr", "tga", "tif", "gl", "dx", "directx", "opengl" };

        private ITextureLayerSet _set;
        private Object _owner;
        private readonly List<TerrainLayer> _layers = new();
        private readonly List<TextureSet> _sets = new();
        private readonly List<string> _archives = new();
        private readonly List<string> _dropped = new();
        private string _folder;
        private bool _rename = true;
        private bool _pack = true;
        private bool _deleteZips = true;
        private Vector2 _tileSize = Vector2.one;
        private Vector2 _scroll;

        private static TokenType T(string token, MapType type) => new() { token = token, type = type };

        public static void Open(ITextureLayerSet set) {
            TextureLayerImportWindow window = GetWindow<TextureLayerImportWindow>(true, "Add Layers");
            window._set = set;
            window._owner = set as Object;
            window.minSize = new Vector2(380f, 320f);
            window.Refresh();
        }

        private void OnEnable() {
            _rename = EditorPrefs.GetBool(_renameKey, true);
            _pack = EditorPrefs.GetBool(_packKey, true);
            _deleteZips = EditorPrefs.GetBool(_deleteZipsKey, true);
            _folder = EditorPrefs.GetString(_folderKey, "");
            _tileSize = new Vector2(EditorPrefs.GetFloat(_tileXKey, 1f), EditorPrefs.GetFloat(_tileYKey, 1f));
            Refresh();
        }

        private void OnSelectionChange() {
            Refresh();
            Repaint();
        }

        private string DefaultFolder() {
            if (!string.IsNullOrEmpty(_folder) && AssetDatabase.IsValidFolder(_folder))
                return _folder;
            string statsPath = _owner ? AssetDatabase.GetAssetPath(_owner) : "";
            string folder = string.IsNullOrEmpty(statsPath) ? "Assets" : Path.GetDirectoryName(statsPath)?.Replace('\\', '/');
            return $"{folder}/Layers";
        }

        private void OnGUI() {
            if (!_owner || _set == null) {
                EditorGUILayout.HelpBox("Open this from a layer list's Add From Assets button.", MessageType.Info);
                return;
            }

            EditorGUILayout.HelpBox("Select Terrain Layers, textures, zip files (Poly Haven, ambientCG) or folders of them in the Project window, " +
                                    "or drag image and zip files from Explorer onto this window.", MessageType.None);

            EditorGUI.BeginChangeCheck();
            _rename = EditorGUILayout.Toggle(new GUIContent("Rename Textures", "Rename textures to \"<Set>\", \"<Set> Normal\" and \"<Set> Mask\"."), _rename);
            _pack = EditorGUILayout.Toggle(new GUIContent("Pack Mask",
                "Pack metallic, occlusion, height and roughness (or smoothness) maps into one mask: R metallic, G occlusion, B height, A smoothness."), _pack);
            Vector2 previousTileSize = _tileSize;
            _tileSize = Vector2.Max(Vector2.one * 0.01f, EditorGUILayout.Vector2Field(new GUIContent("Tile Size",
                "Size in meters one repeat of the textures covers, given to every added texture set. Each set below can change its own. Terrain Layers keep their own tiling."), _tileSize));
            if (_tileSize != previousTileSize)
                foreach (TextureSet set in _sets)
                    if (set.tileSize == previousTileSize)
                        set.tileSize = _tileSize;
            _deleteZips = EditorGUILayout.Toggle(new GUIContent("Delete Zips After Extracting", "Move each zip to the trash once its images are extracted."), _deleteZips);
            using (new EditorGUILayout.HorizontalScope()) {
                EditorGUILayout.TextField(new GUIContent("Dropped Files Folder", "Where files dragged in from outside the project are copied to."), DefaultFolder());
                if (GUILayout.Button("…", GUILayout.Width(24f))) {
                    string picked = EditorUtility.OpenFolderPanel("Dropped Files Folder", DefaultFolder(), "");
                    if (!string.IsNullOrEmpty(picked) && picked.Replace('\\', '/').StartsWith(Application.dataPath)) {
                        _folder = "Assets" + picked.Replace('\\', '/').Substring(Application.dataPath.Length);
                    }
                }
            }

            if (EditorGUI.EndChangeCheck()) {
                EditorPrefs.SetBool(_renameKey, _rename);
                EditorPrefs.SetBool(_packKey, _pack);
                EditorPrefs.SetBool(_deleteZipsKey, _deleteZips);
                EditorPrefs.SetString(_folderKey, _folder ?? "");
                EditorPrefs.SetFloat(_tileXKey, _tileSize.x);
                EditorPrefs.SetFloat(_tileYKey, _tileSize.y);
            }

            HandleDrop();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (TerrainLayer layer in _layers)
                EditorGUILayout.LabelField(layer.name, "Terrain Layer");
            foreach (string archive in _archives)
                EditorGUILayout.LabelField(Path.GetFileName(archive), "Zip, extracted when added");
            foreach (TextureSet set in _sets) {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox)) {
                    set.name = EditorGUILayout.TextField("Layer Name", set.name);
                    set.tileSize = Vector2.Max(Vector2.one * 0.01f, EditorGUILayout.Vector2Field(new GUIContent("Tile Size", "Size in meters one repeat of this layer's textures covers."), set.tileSize));
                    EditorGUILayout.LabelField(" ", string.Join(", ", set.maps.Keys.Select(type => type == MapType.Arm ? "ARM" : type.ToString())), EditorStyles.miniLabel);
                }
            }

            if (_layers.Count + _sets.Count + _archives.Count == 0)
                EditorGUILayout.HelpBox("Nothing selected yet.", MessageType.Info);
            EditorGUILayout.EndScrollView();

            int free = _set.maxTextureLayers - _set.textureLayers.Count;
            int incoming = _layers.Count + _sets.Count + _archives.Count;
            if (incoming > free)
                EditorGUILayout.HelpBox($"The stats have room for {free} more layers ({_set.maxTextureLayers} at most). Only the first {free} are added.", MessageType.Warning);

            using (new EditorGUI.DisabledScope(incoming == 0 || free <= 0)) {
                if (GUILayout.Button(incoming > 0 ? $"Add {Mathf.Min(incoming, free)} Layers" : "Add Layers", GUILayout.Height(28f)))
                    Import();
            }
        }

        private void HandleDrop() {
            Event current = Event.current;
            if (current.type is not (EventType.DragUpdated or EventType.DragPerform))
                return;

            string[] paths = DragAndDrop.paths.Where(path => !path.Replace('\\', '/').StartsWith("Assets/") && File.Exists(path) &&
                                                             (IsImage(path) || IsArchive(path))).ToArray();
            if (paths.Length == 0)
                return;

            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (current.type == EventType.DragPerform) {
                DragAndDrop.AcceptDrag();
                CopyDropped(paths);
            }

            current.Use();
        }

        private void CopyDropped(string[] paths) {
            string folder = DefaultFolder();
            EnsureFolder(folder);
            List<Object> imported = new();
            foreach (string path in paths) {
                string destination = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{Path.GetFileName(path)}");
                File.Copy(path, destination);
                _dropped.Add(destination);
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (string path in _dropped)
                if (AssetDatabase.LoadMainAssetAtPath(path) is { } asset)
                    imported.Add(asset);
            _dropped.Clear();

            Selection.objects = Selection.objects.Concat(imported).Distinct().ToArray();
            Refresh();
        }

        private static void EnsureFolder(string folder) {
            if (AssetDatabase.IsValidFolder(folder))
                return;
            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        private void Refresh() {
            _layers.Clear();
            _sets.Clear();
            _archives.Clear();

            List<Texture2D> textures = new();
            foreach (Object selected in Selection.GetFiltered<Object>(SelectionMode.Assets)) {
                string path = AssetDatabase.GetAssetPath(selected);
                if (AssetDatabase.IsValidFolder(path)) {
                    _layers.AddRange(AssetDatabase.FindAssets("t:TerrainLayer", new[] { path })
                        .Select(guid => AssetDatabase.LoadAssetAtPath<TerrainLayer>(AssetDatabase.GUIDToAssetPath(guid))));
                    textures.AddRange(AssetDatabase.FindAssets("t:Texture2D", new[] { path })
                        .Select(guid => AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guid))));
                    _archives.AddRange(Directory.GetFiles(path, "*.zip", SearchOption.AllDirectories).Select(file => file.Replace('\\', '/')));
                }
                else if (selected is TerrainLayer layer)
                    _layers.Add(layer);
                else if (selected is Texture2D texture)
                    textures.Add(texture);
                else if (IsArchive(path))
                    _archives.Add(path);
            }

            _layers.RemoveAll(layer => !layer);
            textures = textures.Where(texture => texture).Distinct().OrderBy(texture => texture.name, StringComparer.OrdinalIgnoreCase).ToList();
            _archives.RemoveAll(archive => AssetDatabase.IsValidFolder(ExtractFolder(archive)));
            _sets.AddRange(GroupSets(textures));
            foreach (TextureSet set in _sets)
                set.tileSize = _tileSize;
        }

        private static List<TextureSet> GroupSets(List<Texture2D> textures) {
            List<TextureSet> sets = new();
            foreach (Texture2D texture in textures) {
                SplitName(texture.name, out string setName, out MapType type, out bool directX, out bool explicitType);
                string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(texture))?.Replace('\\', '/');
                TextureSet set = sets.FirstOrDefault(existing => existing.name == setName && existing.folder == folder);
                if (set == null) {
                    set = new TextureSet { name = setName, folder = folder };
                    sets.Add(set);
                }

                if (type == MapType.Albedo) {
                    if (set.maps.ContainsKey(MapType.Albedo) && (set.albedoExplicit || !explicitType))
                        continue;
                    set.maps[MapType.Albedo] = texture;
                    set.albedoExplicit = explicitType;
                    continue;
                }

                if (type == MapType.Normal) {
                    if (set.maps.ContainsKey(MapType.Normal) && (directX || !set.normalIsDirectX))
                        continue;
                    set.maps[MapType.Normal] = texture;
                    set.normalIsDirectX = directX;
                    continue;
                }

                set.maps.TryAdd(type, texture);
            }

            sets.RemoveAll(set => !set.maps.ContainsKey(MapType.Albedo));
            return sets;
        }

        private void Import() {
            List<TsitskiTextureLayer> created = new();
            created.AddRange(_layers.Select(TsitskiTextureLayer.From));

            List<string> extracted = new();
            List<string> extractedArchives = new();
            foreach (string archive in _archives)
                if (Extract(archive) is { } folder) {
                    extracted.Add(folder);
                    extractedArchives.Add(archive);
                }
            if (extracted.Count > 0)
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            if (_deleteZips)
                foreach (string archive in extractedArchives)
                    AssetDatabase.MoveAssetToTrash(archive);

            List<TextureSet> sets = new(_sets);
            foreach (string folder in extracted)
                foreach (TextureSet set in GroupSets(AssetDatabase.FindAssets("t:Texture2D", new[] { folder })
                             .Select(guid => AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guid)))
                             .OrderBy(texture => texture.name, StringComparer.OrdinalIgnoreCase).ToList())) {
                    set.tileSize = _tileSize;
                    sets.Add(set);
                }

            try {
                for (int i = 0; i < sets.Count; i++) {
                    EditorUtility.DisplayProgressBar("Add Layers", sets[i].name, i / (float)sets.Count);
                    created.Add(BuildLayer(sets[i]));
                }
            }
            finally {
                EditorUtility.ClearProgressBar();
            }

            int free = _set.maxTextureLayers - _set.textureLayers.Count;
            Undo.RecordObject(_owner, "Add Layers");
            foreach (TsitskiTextureLayer layer in created.Take(Mathf.Max(0, free)))
                _set.textureLayers.Add(layer);
            EditorUtility.SetDirty(_owner);
            AssetDatabase.SaveAssetIfDirty(_owner);
            _set.NotifyChanged();
            Close();
        }

        private static string ExtractFolder(string archive) =>
            $"{Path.GetDirectoryName(archive)?.Replace('\\', '/')}/{Path.GetFileNameWithoutExtension(archive)}";

        private static string Extract(string archive) {
            string folder = ExtractFolder(archive);
            try {
                using ZipArchive zip = ZipFile.OpenRead(archive);
                List<ZipArchiveEntry> images = zip.Entries.Where(entry => IsImage(entry.Name)).ToList();
                if (images.Count == 0)
                    return null;

                EnsureFolder(folder);
                foreach (ZipArchiveEntry entry in images) {
                    string destination = $"{folder}/{entry.Name}";
                    if (!File.Exists(destination))
                        entry.ExtractToFile(destination);
                }
            }
            catch (Exception exception) {
                Debug.LogError($"Could not extract {archive}: {exception.Message}");
                return null;
            }

            return folder;
        }

        private TsitskiTextureLayer BuildLayer(TextureSet set) {
            Texture2D albedo = set.maps.GetValueOrDefault(MapType.Albedo);
            Texture2D normal = set.maps.GetValueOrDefault(MapType.Normal);
            Texture2D mask = set.maps.GetValueOrDefault(MapType.Mask);

            if (normal)
                SetNormalImport(normal, set.normalIsDirectX);
            if (_pack && !mask)
                mask = PackMask(set);

            if (_rename) {
                Rename(albedo, set.name);
                Rename(normal, $"{set.name} Normal");
                Rename(mask, $"{set.name} Mask");
            }

            TsitskiTextureLayer layer = new() {
                name = set.name,
                diffuse = albedo,
                normalMap = normal,
                maskMap = mask,
                tileSize = set.tileSize
            };
            if (!mask && set.maps.TryGetValue(MapType.Roughness, out _))
                layer.smoothness = 0.3f;
            return layer;
        }

        private static void Rename(Texture2D texture, string name) {
            if (!texture || texture.name == name)
                return;
            string error = AssetDatabase.RenameAsset(AssetDatabase.GetAssetPath(texture), Sanitize(name));
            if (!string.IsNullOrEmpty(error))
                Debug.LogWarning($"Could not rename {texture.name} to {name}: {error}", texture);
        }

        private static string Sanitize(string name) {
            foreach (char invalid in Path.GetInvalidFileNameChars())
                name = name.Replace(invalid, ' ');
            return name.Trim();
        }

        private static void SetNormalImport(Texture2D texture, bool directX) {
            if (AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture)) is not TextureImporter importer)
                return;
#if UNITY_2022_2_OR_NEWER
            if (importer.textureType == TextureImporterType.NormalMap && importer.flipGreenChannel == directX)
                return;
#else
            if (directX)
                Debug.LogWarning($"{texture.name} is a DirectX normal map, which this Unity version can't flip on import. Use the OpenGL version, or its bumps look inverted.", texture);
            if (importer.textureType == TextureImporterType.NormalMap)
                return;
#endif

            importer.textureType = TextureImporterType.NormalMap;
            importer.convertToNormalmap = false;
#if UNITY_2022_2_OR_NEWER
            importer.flipGreenChannel = directX;
#endif
            importer.SaveAndReimport();
        }

        private static Texture2D PackMask(TextureSet set) {
            Texture2D arm = set.maps.GetValueOrDefault(MapType.Arm);
            Texture2D metallic = set.maps.GetValueOrDefault(MapType.Metallic);
            Texture2D occlusion = set.maps.GetValueOrDefault(MapType.Occlusion);
            Texture2D height = set.maps.GetValueOrDefault(MapType.Height);
            Texture2D roughness = set.maps.GetValueOrDefault(MapType.Roughness);
            Texture2D smoothness = set.maps.GetValueOrDefault(MapType.Smoothness);
            Texture2D[] inputs = { arm, metallic, occlusion, height, roughness, smoothness };
            if (inputs.All(input => !input))
                return null;

            int width = 1;
            int heightPixels = 1;
            foreach (Texture2D input in inputs)
                if (input) {
                    width = Mathf.Max(width, input.width);
                    heightPixels = Mathf.Max(heightPixels, input.height);
                }

            Color[] armPixels = Read(arm, width, heightPixels);
            Color[] metallicPixels = Read(metallic, width, heightPixels);
            Color[] occlusionPixels = Read(occlusion, width, heightPixels);
            Color[] heightValues = Read(height, width, heightPixels);
            Color[] roughnessPixels = Read(roughness, width, heightPixels);
            Color[] smoothnessPixels = Read(smoothness, width, heightPixels);

            Color[] mask = new Color[width * heightPixels];
            for (int i = 0; i < mask.Length; i++) {
                float metal = metallicPixels?[i].r ?? armPixels?[i].b ?? 0f;
                float ao = occlusionPixels?[i].r ?? armPixels?[i].r ?? 1f;
                float h = heightValues?[i].r ?? 0.5f;
                float smooth = smoothnessPixels != null ? smoothnessPixels[i].r
                    : roughnessPixels != null ? 1f - roughnessPixels[i].r
                    : armPixels != null ? 1f - armPixels[i].g : 0.5f;
                mask[i] = new Color(metal, ao, h, smooth);
            }

            Texture2D packed = new(width, heightPixels, TextureFormat.RGBA32, false, true);
            packed.SetPixels(mask);
            packed.Apply();
            string path = AssetDatabase.GenerateUniqueAssetPath($"{set.folder}/{Sanitize(set.name)} Mask.png");
            File.WriteAllBytes(path, packed.EncodeToPNG());
            DestroyImmediate(packed);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(path) is TextureImporter importer) {
                importer.sRGBTexture = false;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = false;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Color[] Read(Texture2D texture, int width, int height) {
            if (!texture)
                return null;

            RenderTexture previous = RenderTexture.active;
#if UNITY_2022_2_OR_NEWER
            bool srgb = texture.isDataSRGB;
#else
            bool srgb = GraphicsFormatUtility.IsSRGBFormat(texture.graphicsFormat);
#endif
            RenderTexture target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32,
                srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
            Graphics.Blit(texture, target);
            RenderTexture.active = target;
            Texture2D read = new(width, height, TextureFormat.RGBA32, false, true);
            read.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
            read.Apply(false);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);

            Color[] pixels = read.GetPixels();
            DestroyImmediate(read);
            return pixels;
        }

        private static bool IsImage(string path) => ImageExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

        private static bool IsArchive(string path) => path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

        private static void SplitName(string fileName, out string setName, out MapType type, out bool directX, out bool explicitType) {
            type = MapType.Albedo;
            explicitType = false;
            List<string> words = SplitWords(fileName);
            directX = words.Any(word => word.Equals("dx", StringComparison.OrdinalIgnoreCase) || word.Equals("directx", StringComparison.OrdinalIgnoreCase));

            List<string> nameWords = new();
            bool checkedType = false;
            for (int i = words.Count - 1; i >= 0; i--) {
                string word = words[i];
                if (IsNoise(word))
                    continue;

                if (!checkedType) {
                    checkedType = true;
                    if (i > 0 && TryGetType(words[i - 1] + word, out MapType pairType)) {
                        type = pairType;
                        explicitType = true;
                        i--;
                        continue;
                    }

                    if (TryGetType(word, out MapType wordType)) {
                        type = wordType;
                        explicitType = true;
                        continue;
                    }
                }

                nameWords.Insert(0, word);
            }

            setName = string.Join(" ", nameWords.Select(word => word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word.Substring(1)));
            if (string.IsNullOrEmpty(setName))
                setName = "Layer";
        }

        private static List<string> SplitWords(string fileName) {
            List<string> words = new();
            string current = "";
            for (int i = 0; i < fileName.Length; i++) {
                char character = fileName[i];
                bool separator = character is '_' or ' ' or '-' or '.';
                bool camelBreak = current.Length > 0 &&
                                  (char.IsUpper(character) && !char.IsUpper(current[^1]) && !IsResolutionSuffix(fileName, i) ||
                                   char.IsDigit(character) && char.IsLetter(current[^1]));

                if (separator || camelBreak) {
                    if (current.Length > 0)
                        words.Add(current);
                    current = separator ? "" : character.ToString();
                    continue;
                }

                current += character;
            }

            if (current.Length > 0)
                words.Add(current);
            return words;
        }

        private static bool IsResolutionSuffix(string fileName, int index) {
            bool afterDigit = index > 0 && char.IsDigit(fileName[index - 1]);
            bool endsWord = index + 1 >= fileName.Length || !char.IsLetterOrDigit(fileName[index + 1]);
            return fileName[index] is 'K' or 'k' && afterDigit && endsWord;
        }

        private static bool IsNoise(string word) {
            string lower = word.ToLowerInvariant();
            if (lower.Length <= 5 && lower.EndsWith("k") && int.TryParse(lower.Substring(0, lower.Length - 1), out _))
                return true;
            return NoiseTokens.Contains(lower);
        }

        private static bool TryGetType(string word, out MapType type) {
            string lower = word.ToLowerInvariant();
            foreach (TokenType token in Tokens)
                if (lower == token.token) {
                    type = token.type;
                    return true;
                }

            type = MapType.Albedo;
            return false;
        }
    }
}
