using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Tsitski.Core {
    [Serializable]
    public class BrushSettings {
        public float size = 10f;
        public float strength = 0.5f;
        public float hardness = 0.3f;
        public float rotation;
        public string maskGuid = "";

        public Texture2D mask {
            get => string.IsNullOrEmpty(maskGuid) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(maskGuid));
            set => maskGuid = value ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(value)) : "";
        }

        public TsitskiBrush Brush(Vector3 center, Vector3 normal, float strength, float scale = 1f) => new() {
            center = center,
            normal = normal,
            radius = size * 0.5f * scale,
            strength = strength,
            hardness = hardness,
            mask = mask,
            rotation = rotation
        };
    }

    public delegate bool BrushSurfaceProjector(Ray ray, float distance, out Vector3 point);

    public static class BrushGUI {
        public const float MinSize = 0.25f;

        public static void Draw(BrushSettings brush, Action extra = null, float maxSize = 200f, float minSize = MinSize) {
            brush.size = EditorGUILayout.Slider(new GUIContent("Brush Size", "Brush diameter in meters. [ and ] change it in the Scene view."), brush.size, minSize, maxSize);
            brush.strength = EditorGUILayout.Slider(new GUIContent("Strength", "How quickly the brush works."), brush.strength, 0f, 1f);
            brush.hardness = EditorGUILayout.Slider(new GUIContent("Hardness", "Share of the radius at full strength before the edge falls off."), brush.hardness, 0f, 1f);
            extra?.Invoke();
            Texture2D mask = (Texture2D)EditorGUILayout.ObjectField(new GUIContent("Brush Mask", "Optional greyscale or alpha texture shaping the brush, projected along the surface normal."),
                brush.mask, typeof(Texture2D), false, GUILayout.Height(EditorGUIUtility.singleLineHeight));
            if (mask != brush.mask)
                brush.mask = mask;
            if (brush.mask)
                brush.rotation = EditorGUILayout.Slider(new GUIContent("Mask Rotation", "Rotation of the brush mask in degrees."), brush.rotation, -180f, 180f);
        }

        public static bool ResizeKeys(Event current, BrushSettings brush, float maxSize = 200f, float minSize = MinSize) {
            if (current.type != EventType.KeyDown || current.keyCode is not (KeyCode.LeftBracket or KeyCode.RightBracket))
                return false;

            float factor = current.keyCode == KeyCode.LeftBracket ? 1f / 1.15f : 1.15f;
            brush.size = Mathf.Clamp(brush.size * factor, minSize, maxSize);
            current.Use();
            HandleUtility.Repaint();
            return true;
        }
    }

    public static class BrushPreview {
        private static readonly Vector3[] Points = new Vector3[65];

        public static void Ring(Vector3 center, float radius, float hardness, Color color, Transform frame, BrushSurfaceProjector project) {
            Vector3 up = frame ? frame.up : Vector3.up;
            Vector3 right = frame ? frame.right : Vector3.right;
            Vector3 forward = frame ? frame.forward : Vector3.forward;

            DrawProjected(center, radius, up, right, forward, color, 3f, project);
            if (hardness > 0.02f && hardness < 0.98f)
                DrawProjected(center, radius * hardness, up, right, forward, HandleTheme.Faded(color, 0.5f), 2f, project);
            Handles.color = color;
            Handles.DrawLine(center, center + up * Mathf.Min(radius * 0.5f, 2f));
        }

        private static void DrawProjected(Vector3 center, float radius, Vector3 up, Vector3 right, Vector3 forward, Color color, float width, BrushSurfaceProjector project) {
            for (int i = 0; i < Points.Length; i++) {
                float angle = i / (float)(Points.Length - 1) * Mathf.PI * 2f;
                Vector3 point = center + (right * Mathf.Cos(angle) + forward * Mathf.Sin(angle)) * radius;
                Ray ray = new(point + up * (radius + 2f), -up);
                Points[i] = project != null && project(ray, radius * 2f + 4f, out Vector3 hit) ? hit + up * 0.05f : point;
            }

            Handles.color = color;
            Handles.DrawAAPolyLine(width, Points);
        }

        public static void Sphere(Vector3 center, Vector3 normal, float radius, float hardness, Color color) {
            Handles.color = color;
            Handles.DrawWireDisc(center, normal, radius, 2.5f);
            Camera camera = SceneView.currentDrawingSceneView ? SceneView.currentDrawingSceneView.camera : null;
            if (camera)
                Handles.DrawWireDisc(center, camera.transform.forward, radius, 1.5f);
            if (hardness > 0.02f && hardness < 0.98f) {
                Handles.color = HandleTheme.Faded(color, 0.5f);
                Handles.DrawWireDisc(center, normal, radius * hardness, 1.5f);
            }

            Handles.color = color;
            Handles.DrawLine(center, center + normal * Mathf.Min(radius * 0.5f, 2f));
        }
    }

    public static class ThumbnailGrid {
        public static int Draw(int selectedIndex, GUIContent[] contents, bool showNames = false) => Draw(selectedIndex, null, contents, showNames);

        public static int Draw(int selectedIndex, HashSet<int> selection, GUIContent[] contents, bool showNames = false) {
            const float size = 64f;
            const float gap = 6f;
            const float outline = 3f;
            float nameHeight = showNames ? 14f : 0f;
            float width = EditorGUIUtility.currentViewWidth - 40f;
            int columns = Mathf.Max(1, Mathf.FloorToInt(width / (size + gap)));
            int rows = Mathf.CeilToInt(contents.Length / (float)columns);
            GUIStyle nameStyle = new(EditorStyles.miniLabel) { alignment = TextAnchor.UpperCenter, clipping = TextClipping.Clip };
            GUIStyle style = new(GUI.skin.button) {
                wordWrap = true,
                fontSize = 9,
                padding = new RectOffset(2, 2, 2, 2),
                imagePosition = ImagePosition.ImageOnly
            };
            GUIStyle textStyle = new(style) { imagePosition = ImagePosition.TextOnly };

            Rect area = GUILayoutUtility.GetRect(columns * (size + gap), rows * (size + gap + nameHeight));
            Color highlight = EditorGUIUtility.isProSkin ? new Color(0.3f, 0.6f, 1f) : new Color(0.1f, 0.4f, 0.9f);
            int[] order = Alphabetical(contents);
            for (int position = 0; position < order.Length; position++) {
                int i = order[position];
                Rect cell = new(area.x + position % columns * (size + gap) + gap * 0.5f, area.y + position / columns * (size + gap + nameHeight) + gap * 0.5f, size, size);
                if (i == selectedIndex || selection != null && selection.Contains(i))
                    EditorGUI.DrawRect(new Rect(cell.x - outline, cell.y - outline, cell.width + outline * 2f, cell.height + outline * 2f),
                        i == selectedIndex ? highlight : HandleTheme.Faded(highlight, 0.5f));
                if (GUI.Button(cell, contents[i], contents[i].image ? style : textStyle))
                    selectedIndex = Select(i, selectedIndex, selection, order);
                if (showNames && contents[i].image)
                    GUI.Label(new Rect(cell.x - gap * 0.5f, cell.yMax + 1f, size + gap, nameHeight),
                        new GUIContent(Fit(contents[i].tooltip, nameStyle, size + gap), contents[i].tooltip), nameStyle);
            }

            return selectedIndex;
        }

        private static int[] Alphabetical(GUIContent[] contents) =>
            Enumerable.Range(0, contents.Length)
                .OrderBy(i => contents[i].tooltip ?? contents[i].text ?? "", StringComparer.OrdinalIgnoreCase)
                .ToArray();

        private static int Select(int clicked, int primary, HashSet<int> selection, int[] order) {
            if (selection == null)
                return clicked;

            Event current = Event.current;
            int from = Array.IndexOf(order, primary);
            if (current.shift && from >= 0) {
                int to = Array.IndexOf(order, clicked);
                for (int position = Mathf.Min(from, to); position <= Mathf.Max(from, to); position++)
                    selection.Add(order[position]);
                return clicked;
            }

            if (current.control || current.command) {
                if (selection.Contains(clicked) && selection.Count > 1) {
                    selection.Remove(clicked);
                    return clicked == primary ? selection.First() : primary;
                }
                selection.Add(clicked);
                return clicked;
            }

            selection.Clear();
            selection.Add(clicked);
            return clicked;
        }

        private static string Fit(string text, GUIStyle style, float width) {
            if (string.IsNullOrEmpty(text) || style.CalcSize(new GUIContent(text)).x <= width)
                return text;
            for (int length = text.Length - 1; length > 0; length--) {
                string shortened = text.Substring(0, length).TrimEnd() + "…";
                if (style.CalcSize(new GUIContent(shortened)).x <= width)
                    return shortened;
            }
            return "…";
        }
    }
}
