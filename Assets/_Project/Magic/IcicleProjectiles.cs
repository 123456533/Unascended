using System;
using System.Collections.Generic;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unascended.Magic
{
    /// <summary>
    /// One icicle hit found during a frame (Step 2 slice 4a). The hit record with seed and
    /// tower-relative values comes in slice 4b.
    /// </summary>
    public readonly struct IcicleImpact
    {
        /// <summary>Where the tip met the surface, in world coordinates.</summary>
        public readonly Vector3 Point;

        /// <summary>The surface's outward direction at the hit point.</summary>
        public readonly Vector3 Normal;

        /// <summary>The icicle's direction of travel (length 1).</summary>
        public readonly Vector3 Direction;

        /// <summary>The slab or floor label of the collider hit, or null if it had none.</summary>
        public readonly ImpactTarget Target;

        public IcicleImpact(Vector3 point, Vector3 normal, Vector3 direction, ImpactTarget target)
        {
            Point = point;
            Normal = normal;
            Direction = direction;
            Target = target;
        }

        /// <summary>True when the floor was hit (no hit record for floor hits).</summary>
        public bool IsFloor => Target != null && Target.IsFloor;
    }

    /// <summary>
    /// Draws the baseline test's icicles in the scene (Step 2 slice 3b): the one growing during a
    /// cast, and the ones flying after it fires. Owned by BaselineCaster.
    ///
    /// One 1 m icicle mesh is built once (IcicleMesher) and every icicle object shares it, scaled
    /// by its length. Width is a fixed fraction of length, so scaling gives exactly the right shape
    /// (see IcicleMesherTests). Each object's position is the icicle's back end and its forward
    /// (+Z) is where the tip points.
    ///
    /// Flying icicles follow IcicleFlight and are hidden and kept for reuse when their lifetime
    /// runs out, so no objects are made or destroyed per frame once enough exist.
    ///
    /// Slice 4a: each frame, a raycast checks the stretch the tip covered since the last frame
    /// (IcicleFlight.SweepFor). On a hit the icicle is hidden and put away, and the hit is listed in
    /// <see cref="Impacts"/> for that frame. Known limit (docs/decisions.md): only the tip's line is
    /// checked, so a wide icicle whose side grazes a slab can pass by it.
    /// </summary>
    public sealed class IcicleProjectiles : IDisposable
    {
        private struct Flying
        {
            public GameObject Go;
            public IcicleFlight Flight;
            public float Length;
            public float Age;
        }

        private readonly IcicleSpellData spell;
        private readonly Material material;
        private readonly Transform parent;
        private readonly Mesh unitMesh;
        private readonly GameObject growing;
        private readonly List<Flying> flying = new List<Flying>();
        private readonly Stack<GameObject> spare = new Stack<GameObject>();
        private readonly List<IcicleImpact> impacts = new List<IcicleImpact>();
        private int made;

        public IcicleProjectiles(IcicleSpellData spell, Material material, Transform parent)
        {
            this.spell = spell != null ? spell : throw new ArgumentNullException(nameof(spell));
            this.material = material;
            this.parent = parent;
            unitMesh = BuildUnitMesh(spell);
            growing = MakeObject("Icicle (growing)");
        }

        /// <summary>Number of icicles in flight now.</summary>
        public int FlyingCount => flying.Count;

        /// <summary>Hits found by the last <see cref="Tick"/>, in no particular order. Emptied at the start of each Tick.</summary>
        public IReadOnlyList<IcicleImpact> Impacts => impacts;

        /// <summary>
        /// Shows the growing icicle with its back end <see cref="IcicleSpellData.SpawnDistance"/>
        /// along the aim and its tip pointing along the aim. A length of 0 hides it.
        /// </summary>
        public void ShowGrowing(Ray aim, float length)
        {
            if (!(length > 0f))
            {
                HideGrowing();
                return;
            }
            Place(growing.transform, SpawnPoint(aim), aim.direction, length);
            if (!growing.activeSelf) growing.SetActive(true);
        }

        public void HideGrowing()
        {
            if (growing.activeSelf) growing.SetActive(false);
        }

        /// <summary>
        /// Fires a full-size icicle from the spawn point along the aim. Hides the growing one, which
        /// this replaces.
        /// </summary>
        public void Fire(Ray aim, float length)
        {
            HideGrowing();
            if (!(length > 0f)) return;

            GameObject go = spare.Count > 0 ? spare.Pop() : MakeObject($"Icicle (flying) {made}");
            var flight = new IcicleFlight(SpawnPoint(aim), aim.direction, spell.FlightSpeed, spell.LifetimeSeconds);
            Place(go.transform, flight.Origin, aim.direction, length);
            go.SetActive(true);
            flying.Add(new Flying { Go = go, Flight = flight, Length = length, Age = 0f });
        }

        /// <summary>
        /// Moves every flying icicle on by one frame. First checks the stretch its tip covered for a
        /// hit (the icicle stops there and is listed in <see cref="Impacts"/>), then puts away the
        /// ones whose time is up.
        /// </summary>
        public void Tick(float deltaSeconds)
        {
            impacts.Clear();
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                Flying f = flying[i];
                float before = f.Age;
                f.Age += deltaSeconds;

                f.Flight.SweepFor(before, f.Age, f.Length, out float3 start, out float3 end);
                if (TrySweep(start, end, out RaycastHit hit))
                {
                    hit.collider.TryGetComponent(out ImpactTarget target);
                    impacts.Add(new IcicleImpact(hit.point, hit.normal, f.Flight.Direction, target));
                    PutAway(i);
                    continue;
                }

                if (f.Flight.IsExpired(f.Age))
                {
                    PutAway(i);
                    continue;
                }
                f.Go.transform.position = f.Flight.PositionAt(f.Age);
                flying[i] = f;
            }
        }

        private void PutAway(int index)
        {
            GameObject go = flying[index].Go;
            go.SetActive(false);
            spare.Push(go);
            // Swap with the last one and drop the end: no list shuffling, order does not matter.
            flying[index] = flying[flying.Count - 1];
            flying.RemoveAt(flying.Count - 1);
        }

        /// <summary>First collider along the line from start to end (trigger colliders ignored).</summary>
        private static bool TrySweep(Vector3 start, Vector3 end, out RaycastHit hit)
        {
            Vector3 along = end - start;
            float distance = along.magnitude;
            if (!(distance > 0f))
            {
                hit = default;
                return false;
            }
            return Physics.Raycast(start, along / distance, out hit, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Destroys every icicle object and the shared mesh.</summary>
        public void Dispose()
        {
            DestroySafely(growing);
            for (int i = 0; i < flying.Count; i++) DestroySafely(flying[i].Go);
            while (spare.Count > 0) DestroySafely(spare.Pop());
            flying.Clear();
            DestroySafely(unitMesh);
        }

        private Vector3 SpawnPoint(Ray aim) => aim.origin + aim.direction * spell.SpawnDistance;

        private static void Place(Transform t, Vector3 backEnd, Vector3 direction, float length)
        {
            t.SetPositionAndRotation(backEnd, Quaternion.LookRotation(direction));
            t.localScale = new Vector3(length, length, length);
        }

        private GameObject MakeObject(string objectName)
        {
            made++;
            var go = new GameObject(objectName);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = unitMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            go.SetActive(false);
            return go;
        }

        private static Mesh BuildUnitMesh(IcicleSpellData spell)
        {
            int vertexCount = IcicleMesher.VertexCount(spell.Sides);
            var vertices = new NativeList<float3>(vertexCount, Allocator.Temp);
            var normals = new NativeList<float3>(vertexCount, Allocator.Temp);
            var triangles = new NativeList<int>(IcicleMesher.TriangleCount(spell.Sides) * 3, Allocator.Temp);
            try
            {
                IcicleMesher.Append(1f, spell.BaseWidthPerLength, spell.Sides, vertices, normals, triangles);
                var mesh = new Mesh { name = "Icicle (1 m)" };
                mesh.SetVertices(vertices.AsArray());
                mesh.SetNormals(normals.AsArray());
                mesh.SetIndices(triangles.AsArray(), MeshTopology.Triangles, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
            finally
            {
                vertices.Dispose();
                normals.Dispose();
                triangles.Dispose();
            }
        }

        private static void DestroySafely(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Object.Destroy(target);
            else Object.DestroyImmediate(target);
        }
    }
}
