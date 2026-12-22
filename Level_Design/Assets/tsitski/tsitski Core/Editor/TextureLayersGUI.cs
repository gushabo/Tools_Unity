using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Tsitski.Core {
    public sealed class TextureLayersGUI {
        private SerializedObject _serializedSet;
        private bool _showLayerSettings = true;
        private readonly HashSet<int> _selection = new();

        public IReadOnlyCollection<int> selection => _selection;

        public Action<ITextureLayerSet, int> extraButtons;
        public Action<ITextureLayerSet, int> beforeRemove;
        public Action<ITextureLayerSet, int> afterRemove;
        public string removeMessage = "Remove {0}? Where it was painted the first layer shows instead.";

        public int Draw(ITextureLayerSet set, string layersProperty, int layer) {
            Object owner = (Object)set;
            int count = set.textureLayers.Count;
            if (set.SyncLayerNames())
                EditorUtility.SetDirty(owner);

            if (count > 0) {
                GUIContent[] contents = new GUIContent[count];
                for (int i = 0; i < count; i++) {
                    Texture2D diffuse = set.textureLayers[i]?.diffuse;
                    Texture thumbnail = diffuse ? AssetPreview.GetAssetPreview(diffuse) ?? diffuse : null;
                    string text = i < set.maxTextureLayers ? set.textureLayers[i]?.name : $"{set.textureLayers[i]?.name} (unused)";
                    contents[i] = thumbnail ? new GUIContent(thumbnail, text) : new GUIContent(text, text);
                }

                layer = Mathf.Clamp(layer, 0, count - 1);
                _selection.RemoveWhere(index => index >= count);
                _selection.Add(layer);
                layer = ThumbnailGrid.Draw(layer, _selection, contents, true);
            }
            else
                EditorGUILayout.HelpBox("Add layers to paint with.", MessageType.Info);

            using (new EditorGUILayout.HorizontalScope()) {
                using (new EditorGUI.DisabledScope(count >= set.maxTextureLayers)) {
                    if (GUILayout.Button(new GUIContent("Add Layer", "Add an empty layer to the stats."))) {
                        Undo.RecordObject(owner, "Add Layer");
                        set.textureLayers.Add(new TsitskiTextureLayer());
                        EditorUtility.SetDirty(owner);
                        set.NotifyChanged();
                        layer = set.textureLayers.Count - 1;
                    }

                    if (GUILayout.Button(new GUIContent("Add From Assets…",
                            "Add layers from Terrain Layers, textures, or Poly Haven and ambientCG zip files, with the textures renamed and the mask packed.")))
                        TextureLayerImportWindow.Open(set);
                }

                using (new EditorGUI.DisabledScope(count == 0)) {
                    extraButtons?.Invoke(set, layer);

                    List<int> removing = _selection.Where(index => index < count).OrderByDescending(index => index).ToList();
                    string names = removing.Count == 1 ? set.textureLayers[removing[0]]?.name : $"{removing.Count} layers";
                    if (GUILayout.Button(new GUIContent("Remove", "Remove the selected layers."), GUILayout.Width(60f)) &&
                        EditorUtility.DisplayDialog("Remove Layer", string.Format(removeMessage, names), "Remove", "Cancel")) {
                        foreach (int index in removing)
                            beforeRemove?.Invoke(set, index);
                        Undo.RecordObject(owner, "Remove Layer");
                        foreach (int index in removing)
                            set.textureLayers.RemoveAt(index);
                        EditorUtility.SetDirty(owner);
                        set.NotifyChanged();
                        foreach (int index in removing)
                            afterRemove?.Invoke(set, index);
                        layer = Mathf.Clamp(removing.Last() - 1, 0, Mathf.Max(0, set.textureLayers.Count - 1));
                        _selection.Clear();
                        GUIUtility.ExitGUI();
                    }
                }
            }

            if (layer >= 0 && layer < set.textureLayers.Count) {
                if (_serializedSet == null || _serializedSet.targetObject != owner)
                    _serializedSet = new SerializedObject(owner);
                _serializedSet.Update();

                SerializedProperty list = _serializedSet.FindProperty(layersProperty);
                List<int> edited = _selection.Where(index => index < list.arraySize && index != layer).Prepend(layer).ToList();
                SerializedProperty entry = list.GetArrayElementAtIndex(layer);
                bool hasMask = set.textureLayers[layer]?.maskMap;
                bool many = edited.Count > 1;
                _showLayerSettings = EditorGUILayout.Foldout(_showLayerSettings, many ? $"Layer Settings ({edited.Count} layers)" : "Layer Settings", true);
                if (_showLayerSettings) {
                    bool changed = false;
                    using (new EditorGUI.IndentLevelScope()) {
                        SerializedProperty property = entry.Copy();
                        SerializedProperty end = entry.GetEndProperty();
                        for (bool enter = true; property.NextVisible(enter) && !SerializedProperty.EqualContents(property, end); enter = false) {
                            bool maskOnly = property.name is nameof(TsitskiTextureLayer.maskRemapMin) or nameof(TsitskiTextureLayer.maskRemapMax);
                            bool noMaskOnly = property.name is nameof(TsitskiTextureLayer.metallic) or nameof(TsitskiTextureLayer.smoothness);
                            bool named = property.name == nameof(TsitskiTextureLayer.name) && (many || set.textureLayers[layer]?.diffuse);
                            if (maskOnly && !hasMask || noMaskOnly && hasMask || named)
                                continue;

                            string relative = property.propertyPath.Substring(entry.propertyPath.Length + 1);
                            bool mixed = false;
                            for (int i = 1; i < edited.Count && !mixed; i++)
                                mixed = !SerializedProperty.DataEquals(property, list.GetArrayElementAtIndex(edited[i]).FindPropertyRelative(relative));

                            EditorGUI.showMixedValue = mixed;
                            EditorGUI.BeginChangeCheck();
                            EditorGUILayout.PropertyField(property, true);
                            EditorGUI.showMixedValue = false;
                            if (!EditorGUI.EndChangeCheck())
                                continue;

                            changed = true;
                            for (int i = 1; i < edited.Count; i++)
                                CopyValue(property, list.GetArrayElementAtIndex(edited[i]).FindPropertyRelative(relative));
                        }
                    }

                    if (changed) {
                        _serializedSet.ApplyModifiedProperties();
                        set.NotifyChanged();
                    }
                }
            }

            ArraysGUI(set);
            return layer;
        }

        private static void CopyValue(SerializedProperty from, SerializedProperty to) {
#if UNITY_2022_2_OR_NEWER
            to.boxedValue = from.boxedValue;
#else
            // No boxedValue in 2021.3: covers every field type a TsitskiTextureLayer has
            switch (from.propertyType) {
                case SerializedPropertyType.Float: to.floatValue = from.floatValue; break;
                case SerializedPropertyType.Integer: to.intValue = from.intValue; break;
                case SerializedPropertyType.Boolean: to.boolValue = from.boolValue; break;
                case SerializedPropertyType.String: to.stringValue = from.stringValue; break;
                case SerializedPropertyType.Color: to.colorValue = from.colorValue; break;
                case SerializedPropertyType.Vector2: to.vector2Value = from.vector2Value; break;
                case SerializedPropertyType.Vector4: to.vector4Value = from.vector4Value; break;
                case SerializedPropertyType.ObjectReference: to.objectReferenceValue = from.objectReferenceValue; break;
                default: Debug.LogWarning($"Can't copy {from.displayName} to the other selected layers in this Unity version."); break;
            }
#endif
        }

        public static void ArraysGUI(ITextureLayerSet set) {
            GUILayout.Space(4f);
            bool upToDate = TextureLayerArrays.UpToDate(set);
            using (new EditorGUILayout.HorizontalScope()) {
                string state = upToDate ? $"Texture arrays: {set.LayerCount()} layers at {(int)set.arrayResolution}" : "Texture arrays are out of date";
                EditorGUILayout.LabelField(state, upToDate ? EditorStyles.miniLabel : EditorStyles.boldLabel);
                if (GUILayout.Button(upToDate ? "Rebuild" : "Build Now", EditorStyles.miniButton, GUILayout.Width(80f)))
                    TextureLayerArrays.Build(set);
            }
        }
    }
}
