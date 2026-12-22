using UnityEditor;
using UnityEngine;

namespace Tsitski.Core {
    // Hides Unity's transform tool while points are selected, and while the mouse is over a point the tool covers.
    // Editors and this class can run in either order in a Scene view pass, so both write the same combined value.
    [InitializeOnLoad]
    public static class GizmoHover {
        private static bool _hovering;
        private static Vector2 _point;
        private static bool _hoveredBefore;
        private static Vector2 _pointBefore;
        private static bool _hiding;
        private static bool _toolHidden;
        private static bool _wanted;
        private static int _wantedPass = -10;
        private static int _pass;

        static GizmoHover() {
            SceneView.beforeSceneGui += _ => {
                _hoveredBefore = _hovering;
                _pointBefore = _point;
                _hovering = false;
                _pass++;
            };
            SceneView.duringSceneGui += HideUnityTool;
            Selection.selectionChanged += () => _wantedPass = -10;
        }

        // Whether the editor's own state (points selected) wants the tool hidden this pass
        public static bool toolWanted => _wanted && _pass - _wantedPass <= 1;

        public static void HideTool(bool wanted) {
            _wanted = wanted;
            _wantedPass = _pass;
            Apply();
        }

        public static void Track(Vector3 position, float pickSize) {
            if (GUIUtility.hotControl != 0 || HandleUtility.DistanceToCircle(position, pickSize) > 0f)
                return;
            _hovering = true;
            _point = HandleUtility.WorldToGUIPoint(position);
        }

        public static bool Hides(Vector3 pivot) {
            if (GUIUtility.hotControl != 0)
                return _hiding;
            bool hides = Covers(pivot);
            if (hides != _hiding) {
                _hiding = hides;
                HandleUtility.Repaint();
            }

            return hides;
        }

        private static void HideUnityTool(SceneView view) {
            bool wasHidden = Tools.hidden;
            Apply();
            if (Tools.hidden != wasHidden)
                view.Repaint();
        }

        private static void Apply() {
            bool managed = _pass - _wantedPass <= 1;
            if (GUIUtility.hotControl != 0) {
                if (_toolHidden || managed && _wanted)
                    Tools.hidden = true;
                return;
            }

            bool covers = Covers(Tools.handlePosition);
            // Leave the tool alone for anything else that hides it, like brushes
            if (!managed && !covers && !_toolHidden)
                return;

            Tools.hidden = managed && _wanted || covers;
            _toolHidden = covers;
        }

        private static bool Covers(Vector3 pivot) {
            bool hovering = _hovering || _hoveredBefore;
            if (!hovering || GUIUtility.hotControl != 0 || !Camera.current)
                return false;
            Vector2 point = _hovering ? _point : _pointBefore;
            Vector2 centre = HandleUtility.WorldToGUIPoint(pivot);
            Vector3 side = Handles.inverseMatrix.MultiplyVector(Camera.current.transform.right).normalized;
            float radius = (HandleUtility.WorldToGUIPoint(pivot + side * HandleUtility.GetHandleSize(pivot)) - centre).magnitude * 1.15f;
            return (point - centre).magnitude <= radius;
        }
    }
}
