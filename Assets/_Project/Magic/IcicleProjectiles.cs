using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unascended.Magic
{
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
    /// No impact detection yet (slice 4): icicles pass through the tower.
    /// </summary>
    public sealed class IcicleProjectiles : IDisposable
    {
        private struct Flying
        {
            public GameObject Go;
            public IcicleFlight Flight;
            public float Age;
        }

        private readonly IcicleSpellData spell;
        private readonly Material material;
        private readonly Transform parent;
        private readonly Mesh unitMesh;
        private readonly GameObject growing;
        private readonly List<Flying> flying = new List<Flying>();
        private readonly Stack<GameObject> spare = new Stack<GameObject>();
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
            flying.Add(new Flying { Go = go, Flight = flight, Age = 0f });
        }

        /// <summary>Moves every flying icicle on by one frame and puts away the ones whose time is up.</summary>
        public void Tick(float deltaSeconds)
        {
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                Flying f = flying[i];
                f.Age += deltaSeconds;
                if (f.Flight.IsExpired(f.Age))
                {
                    f.Go.SetActive(false);
                    spare.Push(f.Go);
                    // Swap with the last one and drop the end: no list shuffling, order does not matter.
                    flying[i] = flying[flying.Count - 1];
                    flying.RemoveAt(flying.Count - 1);
                    continue;
                }
                f.Go.transform.position = f.Flight.PositionAt(f.Age);
                flying[i] = f;
            }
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
