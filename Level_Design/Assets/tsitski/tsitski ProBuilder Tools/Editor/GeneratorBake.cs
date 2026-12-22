using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Tsitski.Core;
using UnityEditor;
using UnityEditor.ProBuilder;
using UnityEngine;
using UnityEngine.ProBuilder;
using Object = UnityEngine.Object;

namespace Tsitski.ProBuilderTools {
    internal static class GeneratorBake {
        private const string GeneratorTooltip = "Remove the generator and keep its mesh as a plain ProBuilder mesh, with any cuts baked in.";
        private const string CutterTooltip = "Bake this cutter's holes permanently into every mesh it cuts, then delete the cutter. Generators it cuts are baked too.";
        private const string BakeGeneratorsMenu = "Tools/tsitski/ProBuilder/Bake Generators";
        private const string BakeProBuilderMenu = "Tools/tsitski/ProBuilder/Bake ProBuilder";

        private static readonly MethodInfo StripMethod = typeof(ProBuilderEditor).Assembly
            .GetType("UnityEditor.ProBuilder.Actions.StripProBuilderScripts")
            ?.GetMethod("DoStrip", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        [MenuItem(BakeGeneratorsMenu, false, 950)]
        private static void BakeSelectedGenerators() => BakeSelection("Bake Generators", false);

        [MenuItem(BakeGeneratorsMenu, true)]
        private static bool BakeSelectedGeneratorsValidate() =>
            InSelection<IBakeable>().Any() || InSelection<TsitskiProBuilderCutter>().Any() || InSelection<TsitskiProBuilderCutTarget>().Any();

        [MenuItem(BakeProBuilderMenu, false, 951)]
        private static void BakeSelectedProBuilder() => BakeSelection("Bake ProBuilder", true);

        [MenuItem(BakeProBuilderMenu, true)]
        private static bool BakeSelectedProBuilderValidate() => InSelection<ProBuilderMesh>().Any();

        private static List<T> InSelection<T>() =>
            Selection.gameObjects.Where(g => !UnityEditor.EditorUtility.IsPersistent(g))
                .SelectMany(g => g.GetComponentsInChildren<T>(true))
                .Distinct()
                .ToList();

        private static void BakeSelection(string undoName, bool stripProBuilder) {
            List<TsitskiProBuilderCutter> cutters = InSelection<TsitskiProBuilderCutter>();
            List<Component> generators = InSelection<IBakeable>().OfType<Component>().ToList();
            List<Component> outside = AffectedGenerators(cutters).Except(generators).ToList();
            if (outside.Count > 0 && !ConfirmBakingGenerators(outside))
                return;
            generators.AddRange(outside);
            List<TsitskiProBuilderCutTarget> targets = InSelection<TsitskiProBuilderCutTarget>();

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(undoName);
            int group = Undo.GetCurrentGroup();

            HashSet<TsitskiProBuilderCutTarget> bakedTargets = new();
            BakeGenerators(generators, bakedTargets);

            foreach (TsitskiProBuilderCutTarget target in targets) {
                if (!target || !bakedTargets.Add(target))
                    continue;
                ProBuilderMesh baked = target.Bake();
                if (baked)
                    baked.Optimize();
            }

            BakeCutterObjects(cutters, bakedTargets);

            int stripped = 0;
            if (stripProBuilder)
                foreach (ProBuilderMesh mesh in InSelection<ProBuilderMesh>())
                    if (mesh && Strip(mesh))
                        stripped++;

            Undo.CollapseUndoOperations(group);

            string message = $"[tsitski] {undoName}: baked {generators.Count(g => !g)} generator(s), {cutters.Count(c => !c)} cutter(s)";
            Debug.Log(stripProBuilder ? $"{message}, {stripped} ProBuilder mesh(es) into regular meshes." : $"{message}.");
        }

        private static bool Strip(ProBuilderMesh mesh) {
            if (StripMethod == null) {
                Debug.LogError("[tsitski] Bake ProBuilder: this ProBuilder version has no StripProBuilderScripts.DoStrip.");
                return false;
            }

            GameObject gameObject = mesh.gameObject;
            foreach (MonoBehaviour dependent in gameObject.GetComponents<MonoBehaviour>())
                if (dependent && dependent != mesh && RequiresProBuilderMesh(dependent.GetType()) &&
                    dependent.GetType().Namespace?.StartsWith("Tsitski") == true)
                    Undo.DestroyObjectImmediate(dependent);

            MeshCollider meshCollider = gameObject.GetComponent<MeshCollider>();
            Mesh colliderMesh = meshCollider ? meshCollider.sharedMesh : null;
            MeshFilter filter = gameObject.GetComponent<MeshFilter>();
            bool customCollider = colliderMesh && (!filter || colliderMesh != filter.sharedMesh);

            StripMethod.Invoke(null, new object[] { mesh, true });

            if (customCollider && meshCollider && meshCollider.sharedMesh != colliderMesh) {
                Undo.RecordObject(meshCollider, "Bake ProBuilder");
                meshCollider.sharedMesh = colliderMesh;
            }

            return !mesh;
        }

        private static bool RequiresProBuilderMesh(Type type) =>
            type.GetCustomAttributes<RequireComponent>(true).Any(attribute =>
                attribute.m_Type0 == typeof(ProBuilderMesh) || attribute.m_Type1 == typeof(ProBuilderMesh) ||
                attribute.m_Type2 == typeof(ProBuilderMesh));

        public static void Button(Object[] targets) {
            if (!GUILayout.Button(new GUIContent("Bake", GeneratorTooltip)))
                return;
            Bake(targets.OfType<Component>().ToList());
            GUIUtility.ExitGUI();
        }

        public static void CutterButton(Object[] targets) {
            if (!GUILayout.Button(new GUIContent("Bake", CutterTooltip)))
                return;
            List<TsitskiProBuilderCutter> cutters = targets.OfType<TsitskiProBuilderCutter>().ToList();
            List<Component> generators = AffectedGenerators(cutters);

            if (generators.Count == 0 || ConfirmBakingGenerators(generators))
                BakeCutters(cutters, generators);

            GUIUtility.ExitGUI();
        }

        public static void Bake(List<Component> generators) {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Bake Generator");
            int group = Undo.GetCurrentGroup();

            BakeGenerators(generators, new HashSet<TsitskiProBuilderCutTarget>());

            Undo.CollapseUndoOperations(group);
        }

        private static void BakeGenerators(IEnumerable<Component> generators, HashSet<TsitskiProBuilderCutTarget> bakedTargets) {
            foreach (Component generator in generators) {
                if (!generator)
                    continue;

                if (generator.TryGetComponent(out TsitskiProBuilderCutTarget cuts) && bakedTargets.Add(cuts)) {
                    ProBuilderMesh baked = cuts.Bake();
                    if (baked)
                        baked.Optimize();
                }

                Undo.DestroyObjectImmediate(generator);
            }
        }

        // A cut generator rebuilds its mesh from its own inputs, so once the cutter is gone it would lose the baked
        // holes - every IBakeable generator a cutter cuts has to be baked with it.
        public static List<Component> AffectedGenerators(IEnumerable<TsitskiProBuilderCutter> cutters) {
            HashSet<TsitskiProBuilderCutter> baking = new(cutters.Where(c => c));

            return UnityCompat.FindAll<TsitskiProBuilderCutTarget>()
                .Where(target => target && target.appliedCutters.Any(baking.Contains))
                .SelectMany(target => target.GetComponents<IBakeable>())
                .OfType<Component>()
                .Distinct()
                .ToList();
        }

        private static bool ConfirmBakingGenerators(List<Component> generators) {
            IEnumerable<string> lines = generators.Select(generator =>
                $"- {generator.name} ({ObjectNames.NicifyVariableName(generator.GetType().Name.Replace("TsitskiProBuilder", ""))})");

            return UnityEditor.EditorUtility.DisplayDialog("Bake Cutter",
                "This will bake the following generators:\n\n" + string.Join("\n", lines), "Bake", "Cancel");
        }

        public static void BakeCutters(List<TsitskiProBuilderCutter> cutters) {
            BakeCutters(cutters, AffectedGenerators(cutters));
        }

        public static void BakeCutters(List<TsitskiProBuilderCutter> cutters, List<Component> generators) {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Bake Cutter");
            int group = Undo.GetCurrentGroup();

            HashSet<TsitskiProBuilderCutTarget> bakedTargets = new();
            BakeGenerators(generators, bakedTargets);
            BakeCutterObjects(cutters, bakedTargets);

            Undo.CollapseUndoOperations(group);
        }

        private static void BakeCutterObjects(List<TsitskiProBuilderCutter> cutters, HashSet<TsitskiProBuilderCutTarget> bakedTargets) {
            HashSet<TsitskiProBuilderCutter> baking = new(cutters.Where(c => c));
            foreach (TsitskiProBuilderCutTarget target in UnityCompat.FindAll<TsitskiProBuilderCutTarget>()) {
                if (!target || bakedTargets.Contains(target) || !target.appliedCutters.Any(baking.Contains))
                    continue;
                ProBuilderMesh baked = target.Bake();
                if (baked)
                    baked.Optimize();
            }

            foreach (TsitskiProBuilderCutter cutter in baking) {
                if (!cutter)
                    continue;

                MeshFilter faces = cutter.generatedFaces;
                if (faces && faces.sharedMesh && faces.sharedMesh.vertexCount > 0) {
                    Undo.SetTransformParent(faces.transform, cutter.transform.parent, "Bake Cutter");
                    Undo.RecordObject(faces.gameObject, "Bake Cutter");
                    faces.gameObject.name = $"{cutter.name} Faces";
                    foreach (Component part in faces.GetComponents<Component>()) {
                        Undo.RecordObject(part, "Bake Cutter");
                        part.hideFlags = HideFlags.None;
                    }
                }
                else if (faces)
                    Undo.DestroyObjectImmediate(faces.gameObject);

                bool onlyCutter = cutter.GetComponents<Component>().All(c => c is Transform || c == cutter) && cutter.transform.childCount == 0;
                if (onlyCutter)
                    Undo.DestroyObjectImmediate(cutter.gameObject);
                else
                    Undo.DestroyObjectImmediate(cutter);
            }
        }
    }
}
