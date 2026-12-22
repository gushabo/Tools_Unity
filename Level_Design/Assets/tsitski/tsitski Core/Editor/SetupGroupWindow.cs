using UnityEditor;
using UnityEngine;

namespace Tsitski.Core {
    public abstract class SetupGroupWindow<TGroup> : EditorWindow where TGroup : ScriptableObject {
        private TGroup _local;
        private TGroup _group;
        private SerializedObject _serialized;

        protected abstract string prefsKey { get; }
        protected abstract string groupName { get; }
        protected abstract string applyLabel { get; }
        protected abstract int targetCount { get; }
        protected abstract string TargetLabel(int count);
        protected abstract void DrawSettings(SerializedObject serialized, TGroup active);
        protected abstract void Apply(TGroup active);

        private string groupKey => prefsKey + ".Group." + Application.dataPath;
        private string localKey => prefsKey + ".Local." + Application.dataPath;

        protected TGroup active => _group ? _group : _local;

        protected virtual void OnEnable() {
            _local = CreateInstance<TGroup>();
            _local.hideFlags = HideFlags.DontSave;

            string json = EditorPrefs.GetString(localKey, "");
            if (!string.IsNullOrEmpty(json))
                EditorJsonUtility.FromJsonOverwrite(json, _local);

            _group = AssetDatabase.LoadAssetAtPath<TGroup>(AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(groupKey, "")));
        }

        protected virtual void OnDisable() {
            if (_local)
                DestroyImmediate(_local);
        }

        private void OnSelectionChange() => Repaint();

        private void OnGUI() {
            int count = targetCount;
            EditorGUILayout.LabelField(TargetLabel(count), EditorStyles.miniLabel);

            DrawGroupField();

            if (_serialized == null || _serialized.targetObject != active)
                _serialized = new SerializedObject(active);

            _serialized.Update();
            EditorGUI.BeginChangeCheck();
            DrawSettings(_serialized, active);
            bool changed = EditorGUI.EndChangeCheck();
            _serialized.ApplyModifiedProperties();

            if (changed && !_group)
                EditorPrefs.SetString(localKey, EditorJsonUtility.ToJson(_local));

            GUILayout.FlexibleSpace();

            using (new EditorGUI.DisabledScope(count == 0)) {
                if (GUILayout.Button(applyLabel, GUILayout.Height(24)))
                    Apply(active);
            }
        }

        private void DrawGroupField() {
            using (new EditorGUILayout.HorizontalScope()) {
                EditorGUI.BeginChangeCheck();
                TGroup group = (TGroup)EditorGUILayout.ObjectField(
                    new GUIContent("Group", $"{groupName} asset to edit and use. Empty uses the window's own saved settings."),
                    _group, typeof(TGroup), false);

                if (EditorGUI.EndChangeCheck())
                    SetGroup(group);

                if (GUILayout.Button(new GUIContent("Save As", $"Save the current settings as a new {groupName} asset."), GUILayout.Width(64)))
                    SaveAs();
            }
        }

        private void SetGroup(TGroup group) {
            _group = group;
            EditorPrefs.SetString(groupKey, group ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(group)) : "");
        }

        private void SaveAs() {
            string path = StatsSavePanel.Show($"Save {groupName}", groupName, $"Save these settings as a {groupName}");
            if (string.IsNullOrEmpty(path))
                return;

            TGroup asset = Instantiate(active);
            asset.hideFlags = HideFlags.None;
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            SetGroup(asset);
        }
    }
}
