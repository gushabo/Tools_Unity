using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Tsitski.Core {
    public static class BuildingClassifier {
        private const float FloorDot = 0.7f;
        private const float RoofUndersideDot = -0.1f;
        private const float RayOffset = 0.02f;
        private const float ContactDistance = 0.3f;
        private const int _samplesPerFace = 4;
        private const int _samplesPerPiece = 8;
        private const int _hemisphereRays = 40;
        private const float _minRayDot = 0.15f;
        private const float _escapeFraction = 0.3f;
        private const float _lowestRayY = -0.2f;
        private const float _wallMinHitDistance = 0.5f;
        private const float _buriedCheckDistance = 2f;
        private const float _hostBehind = 0.15f;
        private const float _levelEscapeFraction = 0.6f;
        private const int _ringRays = 16;
        private const float _weldPrecision = 1000f;

        private static readonly RaycastHit[] HitBuffer = new RaycastHit[32];
        private static readonly Vector3[] Hemisphere = BuildHemisphere();
        private static readonly Vector3[] Ring = BuildRing();
        private static readonly Vector3[] Level = BuildLevel();
        private static readonly List<Vector3> Directions = new();

        public static BuildingSlot[] ClassifyFaces(Transform transform, IList<Vector3> positions, IList<IReadOnlyList<int>> faces, IBuildingPart part, float distance,
            bool ignorePrefabs = true) {
            BuildingSlot[] slots = new BuildingSlot[faces.Count];
            part ??= PartOf(transform);

            if (part is { buildingWallDetail: true }) {
                if (part.generatedInterior.HasValue) {
                    Array.Fill(slots, part.generatedInterior.Value ? BuildingSlot.InsideTrim : BuildingSlot.OutsideTrim);
                    return slots;
                }

                HashSet<Collider> own = new(transform.GetComponentsInChildren<Collider>(true));
                Func<Collider, bool> ownExcluded = Filter(transform, own, ignorePrefabs);
                Func<Collider, bool> solid = collider => !own.Contains(collider);
                foreach (List<int> piece in Pieces(positions, faces)) {
                    BuildingSlot slot = MostlyInside(transform, positions, faces, piece, distance, ownExcluded, solid) ? BuildingSlot.InsideTrim : BuildingSlot.OutsideTrim;
                    foreach (int face in piece)
                        slots[face] = slot;
                }

                return slots;
            }

            bool roof = part is { buildingRoof: true };
            IBuildingFaceSlots fixedSlots = Owned<IBuildingFaceSlots>(transform);
            Func<Collider, bool> counts = Filter(transform, null, ignorePrefabs);
            for (int i = 0; i < faces.Count; i++)
                slots[i] = fixedSlots?.FaceSlot(i, faces.Count, FaceNormal(transform, positions, faces[i]))
                           ?? Classify(transform, positions, faces[i], roof, distance, counts);

            return slots;
        }

        public static IBuildingPart PartOf(Transform transform) => Owned<IBuildingPart>(transform);

        public sealed class UncutScope : IDisposable {
            private readonly List<Collider> _colliders = new();
            private readonly List<bool> _wasEnabled = new();

            public UncutScope() {
                foreach (ICutSource source in UnityCompat.FindAll<MonoBehaviour>().OfType<ICutSource>()) {
                    Collider uncut = source.uncutCollider;
                    if (!uncut || uncut is MeshCollider { sharedMesh: null })
                        continue;
                    Set(uncut, true);
                    Set(source.cutCollider, false);
                }

                Physics.SyncTransforms();
            }

            private void Set(Collider collider, bool enabled) {
                if (!collider || collider.enabled == enabled)
                    return;
                _colliders.Add(collider);
                _wasEnabled.Add(collider.enabled);
                collider.enabled = enabled;
            }

            public void Dispose() {
                for (int i = 0; i < _colliders.Count; i++)
                    if (_colliders[i])
                        _colliders[i].enabled = _wasEnabled[i];
                Physics.SyncTransforms();
            }
        }

        private static T Owned<T>(Transform transform) where T : class {
            if (transform.TryGetComponent(out T own))
                return own;
            return transform.parent && transform.parent.TryGetComponent(out T owner) ? owner : null;
        }

        public static Vector3 FaceNormal(Transform transform, IList<Vector3> positions, IReadOnlyList<int> triangles) {
            Vector3 sum = Vector3.zero;
            for (int i = 0; i + 2 < triangles.Count; i += 3)
                sum += Vector3.Cross(positions[triangles[i + 1]] - positions[triangles[i]], positions[triangles[i + 2]] - positions[triangles[i]]);
            return transform.TransformDirection(sum).normalized;
        }

        private static BuildingSlot Classify(Transform transform, IList<Vector3> positions, IReadOnlyList<int> triangles, bool roof, float distance, Func<Collider, bool> counts) {
            Vector3 normal = FaceNormal(transform, positions, triangles);

            if (roof)
                return normal.y < RoofUndersideDot ? BuildingSlot.InsideRoof : BuildingSlot.OutsideRoof;

            bool covered = MostlyCovered(transform, positions, triangles, normal, distance, counts, Owned<ICutSource>(transform)?.uncutCollider);

            if (normal.y > FloorDot)
                return covered ? BuildingSlot.InsideFloor : BuildingSlot.OutsideFloor;

            if (normal.y < -FloorDot)
                return covered ? BuildingSlot.InsideRoof : BuildingSlot.OutsideRoof;

            return covered ? BuildingSlot.InsideWall : BuildingSlot.OutsideWall;
        }

        private static List<List<int>> Pieces(IList<Vector3> positions, IList<IReadOnlyList<int>> faces) {
            int[] parent = Enumerable.Range(0, faces.Count).ToArray();
            int Find(int f) {
                while (parent[f] != f)
                    f = parent[f] = parent[parent[f]];
                return f;
            }

            Dictionary<Vector3Int, int> firstFace = new();
            for (int f = 0; f < faces.Count; f++)
                foreach (int index in faces[f]) {
                    Vector3Int key = Vector3Int.RoundToInt(positions[index] * _weldPrecision);
                    if (firstFace.TryGetValue(key, out int other))
                        parent[Find(f)] = Find(other);
                    else
                        firstFace[key] = f;
                }

            Dictionary<int, List<int>> pieces = new();
            for (int f = 0; f < faces.Count; f++) {
                int root = Find(f);
                if (!pieces.TryGetValue(root, out List<int> piece))
                    pieces[root] = piece = new List<int>();
                piece.Add(f);
            }

            return pieces.Values.ToList();
        }

        private static bool MostlyInside(Transform transform, IList<Vector3> positions, IList<IReadOnlyList<int>> faces, List<int> piece, float distance,
            Func<Collider, bool> counts, Func<Collider, bool> solid) {
            float inside = 0, total = 0, hostInside = 0, hostTotal = 0;
            int step = Mathf.Max(1, Mathf.CeilToInt(piece.Count / (float)_samplesPerPiece));

            for (int p = 0; p < piece.Count; p += step) {
                IReadOnlyList<int> face = faces[piece[p]];
                Vector3 normal = FaceNormal(transform, positions, face);
                float area = FaceArea(transform, positions, face);
                if (area <= 0)
                    continue;

                Vector3 point = FaceCenter(transform, positions, face) + normal * RayOffset;
                if (Host(point, normal, counts, out RaycastHit host)) {
                    hostTotal += area;
                    hostInside += Covered(host.point + host.normal * RayOffset, host.normal, distance, counts) ? area : 0;
                    continue;
                }

                if (Hits(point + normal * ContactDistance, -normal, ContactDistance, solid))
                    continue;

                total += area;
                inside += Covered(point, normal, distance, counts) ? area : 0;
            }

            return hostTotal > 0 ? hostInside * 2 > hostTotal : inside * 2 > total;
        }

        private static bool Host(Vector3 point, Vector3 normal, Func<Collider, bool> counts, out RaycastHit host) {
            Vector3 origin = point - normal * _hostBehind;
            int hits = Physics.RaycastNonAlloc(origin, normal, HitBuffer, _hostBehind + ContactDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            host = default;
            float nearest = float.MaxValue;
            for (int i = 0; i < hits; i++) {
                RaycastHit hit = HitBuffer[i];
                if (hit.distance >= nearest || Vector3.Dot(hit.normal, normal) > -0.5f || !counts(hit.collider))
                    continue;
                nearest = hit.distance;
                host = hit;
            }

            return nearest < float.MaxValue;
        }

        private static float FaceArea(Transform transform, IList<Vector3> positions, IReadOnlyList<int> triangles) {
            float area = 0;
            for (int i = 0; i + 2 < triangles.Count; i += 3) {
                Vector3 a = transform.TransformPoint(positions[triangles[i]]);
                Vector3 b = transform.TransformPoint(positions[triangles[i + 1]]);
                Vector3 c = transform.TransformPoint(positions[triangles[i + 2]]);
                area += Vector3.Cross(b - a, c - a).magnitude * 0.5f;
            }

            return area;
        }

        private static Vector3 FaceCenter(Transform transform, IList<Vector3> positions, IReadOnlyList<int> triangles) {
            Vector3 center = Vector3.zero;
            int count = 0;
            foreach (int index in triangles.Distinct()) {
                center += positions[index];
                count++;
            }

            return transform.TransformPoint(center / Mathf.Max(1, count));
        }

        private static Transform Building(Transform transform) {
            Transform building = transform;
            while (building.parent && building.parent.parent)
                building = building.parent;
            return building;
        }

        private static Func<Collider, bool> Filter(Transform transform, HashSet<Collider> ignore, bool ignorePrefabs) {
            Transform root = Building(transform);
            bool sameBuilding = root != transform;
            GameObject ownPrefab = PrefabUtility.GetOutermostPrefabInstanceRoot(transform.gameObject);
            Dictionary<Collider, bool> known = new();
            return collider => {
                if (known.TryGetValue(collider, out bool counts))
                    return counts;
                counts = (ignore == null || !ignore.Contains(collider)) && (!sameBuilding || collider.transform.IsChildOf(root))
                    && PartOf(collider.transform) is not { buildingWallDetail: true }
                    && (!ignorePrefabs || !PrefabUtility.IsPartOfPrefabInstance(collider) || PrefabUtility.GetOutermostPrefabInstanceRoot(collider.gameObject) == ownPrefab);
                known[collider] = counts;
                return counts;
            };
        }

        private static bool MostlyCovered(Transform transform, IList<Vector3> positions, IReadOnlyList<int> triangles, Vector3 normal, float distance,
            Func<Collider, bool> counts, Collider uncut) {
            float covered = 0, total = 0;
            bool uncutActive = uncut && uncut.enabled;
            int count = triangles.Count / 3;
            int step = Mathf.Max(1, Mathf.CeilToInt(count / (float)_samplesPerFace));

            for (int t = 0; t < count; t += step) {
                int i = t * 3;
                Vector3 a = transform.TransformPoint(positions[triangles[i]]);
                Vector3 b = transform.TransformPoint(positions[triangles[i + 1]]);
                Vector3 c = transform.TransformPoint(positions[triangles[i + 2]]);
                float area = Vector3.Cross(b - a, c - a).magnitude;
                Vector3 point = (a + b + c) / 3f + normal * RayOffset;
                if (area <= 0 || uncutActive && Buried(uncut, point, normal))
                    continue;
                total += area;
                if (Covered(point, normal, distance, counts))
                    covered += area;
            }

            return total > 0
                ? covered * 2 > total
                : Covered(FaceCenter(transform, positions, triangles) + normal * RayOffset, normal, distance, counts);
        }

        private static bool Buried(Collider uncut, Vector3 point, Vector3 normal) =>
            uncut.Raycast(new Ray(point + normal * _buriedCheckDistance, -normal), out RaycastHit _, _buriedCheckDistance - RayOffset);

        private static bool Covered(Vector3 origin, Vector3 normal, float distance, Func<Collider, bool> counts) {
            List<Vector3> directions = Directions;
            directions.Clear();
            if (normal.y < -FloorDot)
                directions.AddRange(Ring);
            else {
                Quaternion toNormal = Quaternion.FromToRotation(Vector3.forward, normal);
                foreach (Vector3 local in Hemisphere) {
                    Vector3 direction = toNormal * local;
                    if (direction.y >= _lowestRayY)
                        directions.Add(direction);
                }
            }

            bool wall = Mathf.Abs(normal.y) < FloorDot;
            float minDistance = wall ? _wallMinHitDistance : 0f;
            if (wall && OpenAtLevel(origin, normal, distance, counts, minDistance))
                return false;

            int allowed = Mathf.FloorToInt(directions.Count * _escapeFraction);
            int escaped = 0;
            foreach (Vector3 direction in directions)
                if (!Hits(origin, direction, distance, counts) && ++escaped > allowed)
                    return false;

            return true;
        }

        private static bool OpenAtLevel(Vector3 origin, Vector3 normal, float distance, Func<Collider, bool> counts, float minDistance) {
            Vector3 flat = new Vector3(normal.x, 0f, normal.z).normalized;
            Quaternion toNormal = Quaternion.LookRotation(flat, Vector3.up);
            int needed = Mathf.FloorToInt(Level.Length * _levelEscapeFraction) + 1;
            int escaped = 0, hit = 0;
            foreach (Vector3 local in Level) {
                if (Hits(origin, toNormal * local, distance, counts, minDistance)) {
                    if (++hit > Level.Length - needed)
                        return false;
                }
                else if (++escaped >= needed)
                    return true;
            }

            return false;
        }

        private static Vector3[] BuildLevel() {
            float[] yaws = { -70f, -35f, 0f, 35f, 70f };
            float[] heights = { 0.03f, -0.07f, -0.17f };
            List<Vector3> directions = new();
            foreach (float height in heights)
                foreach (float yaw in yaws)
                    directions.Add((Quaternion.Euler(0f, yaw, 0f) * Vector3.forward + Vector3.up * height).normalized);
            return directions.ToArray();
        }

        private static Vector3[] BuildRing() {
            Vector3[] directions = new Vector3[_ringRays];
            for (int i = 0; i < _ringRays; i++) {
                float angle = Mathf.PI * 2f * i / _ringRays;
                directions[i] = new Vector3(Mathf.Cos(angle), _lowestRayY * 0.5f, Mathf.Sin(angle)).normalized;
            }

            return directions;
        }

        private static Vector3[] BuildHemisphere() {
            Vector3[] directions = new Vector3[_hemisphereRays];
            float golden = Mathf.PI * (3f - Mathf.Sqrt(5f));
            for (int i = 0; i < _hemisphereRays; i++) {
                float z = Mathf.Lerp(1f, _minRayDot, (i + 0.5f) / _hemisphereRays);
                float radius = Mathf.Sqrt(1f - z * z);
                float angle = golden * i;
                directions[i] = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, z);
            }

            return directions;
        }

        private static bool Hits(Vector3 origin, Vector3 direction, float distance, Func<Collider, bool> counts, float minDistance = 0f) {
            int hits = Physics.RaycastNonAlloc(origin, direction, HitBuffer, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
                if (HitBuffer[i].distance >= minDistance && counts(HitBuffer[i].collider))
                    return true;

            return false;
        }
    }
}
