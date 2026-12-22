using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.ProBuilder;
using Tsitski.Core;

namespace Tsitski.ProBuilderTools {
    internal static class MaterialSetup {
        [MenuItem("Tools/tsitski/ProBuilder/Setup Materials")]
        private static void Open() => MaterialSetupWindow.Open();

        [MenuItem("Tools/tsitski/ProBuilder/Setup Materials", true)]
        private static bool CanOpen() => Selection.gameObjects.Length > 0;

        public static List<ProBuilderMesh> SelectedMeshes() =>
            Selection.gameObjects.SelectMany(root => root.GetComponentsInChildren<ProBuilderMesh>(true)).Distinct().ToList();

        public static void Apply(BuildingMaterialGroup group, List<ProBuilderMesh> meshes) {
            Undo.SetCurrentGroupName("Setup Materials");
            int undoGroup = Undo.GetCurrentGroup();

            if (group.setupType == BuildingSetupType.Complex)
                Physics.SyncTransforms();

            List<ProBuilderMesh> results = meshes.Where(TsitskiProBuilderCutTarget.IsResult).ToList();
            List<ProBuilderMesh> sources = meshes.Except(results).ToList();

            int changed;
            using (Uncut(group))
                changed = ApplyTo(group, sources);
            ProBuilderCutSystem.RebuildNow(sources.Where(mesh => mesh.GetComponent<TsitskiProBuilderCutTarget>()));
            using (Uncut(group))
                changed += ApplyTo(group, results.Where(mesh => mesh).ToList());

            Undo.CollapseUndoOperations(undoGroup);
            Debug.Log($"Materials set on {changed} of {meshes.Count} ProBuilder mesh{(meshes.Count == 1 ? "" : "es")}.");
        }

        private static BuildingClassifier.UncutScope Uncut(BuildingMaterialGroup group) =>
            group.setupType == BuildingSetupType.Complex ? new BuildingClassifier.UncutScope() : null;

        private static int ApplyTo(BuildingMaterialGroup group, List<ProBuilderMesh> meshes) {
            int changed = 0;

            foreach (ProBuilderMesh mesh in meshes) {
                if (ForcedMaterials.Locked(mesh).Count > 0)
                    continue;

                Dictionary<Material, List<Face>> faces = group.setupType == BuildingSetupType.Simple
                    ? SimpleFaces(group, mesh)
                    : ComplexFaces(group, mesh);

                if (faces.Count == 0)
                    continue;

                Undo.RegisterCompleteObjectUndo(new Object[] { mesh, mesh.GetComponent<MeshRenderer>() }, "Setup Materials");

                foreach (KeyValuePair<Material, List<Face>> pair in faces)
                    mesh.SetMaterial(pair.Value, pair.Key);

                LightmapUvs.ToMeshKeeping(mesh);
                mesh.Refresh();
                PrefabUtility.RecordPrefabInstancePropertyModifications(mesh);
                changed++;
            }

            return changed;
        }

        private static Dictionary<Material, List<Face>> SimpleFaces(BuildingMaterialGroup group, ProBuilderMesh mesh) {
            Dictionary<Material, List<Face>> faces = new();
            if (group.material)
                faces[group.material] = mesh.faces.ToList();

            return faces;
        }

        private static Dictionary<Material, List<Face>> ComplexFaces(BuildingMaterialGroup group, ProBuilderMesh mesh) {
            Dictionary<Material, List<Face>> faces = new();
            IList<Face> meshFaces = mesh.faces;
            BuildingSlot[] slots = BuildingClassifier.ClassifyFaces(mesh.transform, mesh.positions,
                meshFaces.Select(face => (IReadOnlyList<int>)face.indexes).ToList(), mesh.GetComponent<IBuildingPart>(), group.insideDistance, group.ignorePrefabs);

            for (int i = 0; i < meshFaces.Count; i++) {
                Material material = MaterialFor(group, slots[i]);
                if (!material)
                    continue;

                if (!faces.TryGetValue(material, out List<Face> list))
                    faces[material] = list = new List<Face>();

                list.Add(meshFaces[i]);
            }

            return faces;
        }

        private static Material MaterialFor(BuildingMaterialGroup group, BuildingSlot slot) => slot switch {
            BuildingSlot.InsideWall => group.insideWall,
            BuildingSlot.OutsideWall => group.outsideWall,
            BuildingSlot.InsideFloor => group.insideFloor,
            BuildingSlot.OutsideFloor => group.outsideFloor,
            BuildingSlot.InsideRoof => group.insideRoof,
            BuildingSlot.InsideTrim => group.insideTrim ? group.insideTrim : group.insideWall,
            BuildingSlot.OutsideTrim => group.outsideTrim ? group.outsideTrim : group.outsideWall,
            _ => group.outsideRoof
        };
    }

    internal class MaterialSetupWindow : SetupGroupWindow<BuildingMaterialGroup> {
        protected override string prefsKey => "Tsitski.ProBuilderTools.MaterialSetup";
        protected override string groupName => "Building Material Group";
        protected override string applyLabel => "Setup Materials";
        protected override int targetCount => MaterialSetup.SelectedMeshes().Count;

        public static void Open() {
            MaterialSetupWindow window = GetWindow<MaterialSetupWindow>(true, "Setup Materials", true);
            window.minSize = new Vector2(460, 190);
        }

        protected override string TargetLabel(int count) => $"{count} ProBuilder mesh{(count == 1 ? "" : "es")} selected";

        protected override void DrawSettings(SerializedObject serialized, BuildingMaterialGroup group) {
            SerializedProperty setupType = serialized.FindProperty(nameof(BuildingMaterialGroup.setupType));
            EditorGUILayout.PropertyField(setupType);

            if ((BuildingSetupType)setupType.enumValueIndex == BuildingSetupType.Simple) {
                EditorGUILayout.PropertyField(serialized.FindProperty(nameof(BuildingMaterialGroup.material)));
                return;
            }

            foreach (string field in new[] {
                         nameof(BuildingMaterialGroup.insideWall), nameof(BuildingMaterialGroup.outsideWall),
                         nameof(BuildingMaterialGroup.insideFloor), nameof(BuildingMaterialGroup.outsideFloor),
                         nameof(BuildingMaterialGroup.insideRoof), nameof(BuildingMaterialGroup.outsideRoof),
                         nameof(BuildingMaterialGroup.insideTrim), nameof(BuildingMaterialGroup.outsideTrim)
                     })
                EditorGUILayout.PropertyField(serialized.FindProperty(field));

            EditorGUILayout.PropertyField(serialized.FindProperty(nameof(BuildingMaterialGroup.insideDistance)));
            EditorGUILayout.PropertyField(serialized.FindProperty(nameof(BuildingMaterialGroup.ignorePrefabs)));
        }

        protected override void Apply(BuildingMaterialGroup group) => MaterialSetup.Apply(group, MaterialSetup.SelectedMeshes());
    }
}
