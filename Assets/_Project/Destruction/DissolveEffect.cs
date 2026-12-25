using System;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unascended.Destruction
{
    /// <summary>
    /// Draws stone that dissolves (Step 4 slice 4e, owner's look 2026-12-24): each piece breaks into many small faceted
    /// particles, which shrink and fade to nothing. Used by spells and for removed debris (Step 5 slice 5d), each with
    /// its own <see cref="DissolveLook"/>. Without a material it draws nothing, so the pieces are simply gone.
    ///
    /// The stone itself is already gone when this draws. Particles touch nothing and are never saved. One particle
    /// system draws them all, and the oldest effects end by themselves.
    /// </summary>
    public sealed class DissolveEffect : IDisposable
    {
        private const int MostParticles = 5000;

        /// <summary>Volume of the 1 m particle shape, to make the particles together about as big as the piece.</summary>
        private const float ShapeVolume = 1f / 6f;

        private readonly DissolveLook look;
        private readonly GameObject go;
        private readonly Mesh shard;
        private readonly ParticleSystem particles;
        private readonly DissolveSplitter splitter;   // null when this look never splits anything
        private uint shown;

        public DissolveEffect(string name, DissolveLook look, Transform parent)
        {
            this.look = look;
            if (look.Material == null) return;
            go = new GameObject(name);
            go.transform.SetParent(parent, false);
            particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = particles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.maxParticles = MostParticles;
            ParticleSystem.EmissionModule emission = particles.emission;
            emission.enabled = false;   // only what Show asks for
            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = false;
            ParticleSystem.SizeOverLifetimeModule size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            ParticleSystem.ColorOverLifetimeModule colour = particles.colorOverLifetime;
            colour.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            colour.color = fade;

            shard = BuildShard();
            var drawn = go.GetComponent<ParticleSystemRenderer>();
            drawn.renderMode = ParticleSystemRenderMode.Mesh;
            drawn.mesh = shard;
            drawn.alignment = ParticleSystemRenderSpace.World;
            drawn.sharedMaterial = look.Material;
            drawn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (look.Split.Rounds > 0) splitter = new DissolveSplitter(look.Split, look.Drift, Emit);
        }

        /// <summary>Large pieces that are still splitting (<see cref="DissolveSplitter"/>).</summary>
        public int SplittingCount => splitter != null ? splitter.Count : 0;

        /// <summary>Moves on and draws the large pieces that are still splitting. Call once per frame if the look splits any.</summary>
        public void Tick(float seconds, Material outside, Material interior)
        {
            if (splitter == null || splitter.Count == 0) return;
            using var timing = BreakMarkers.Particles.Auto();
            splitter.Tick(seconds);
            splitter.Draw(outside, interior);
        }

        /// <summary>Particles drawn now.</summary>
        public int Count => particles != null ? particles.particleCount : 0;

        /// <summary>
        /// Practises once, so the first real hit does not wait for the code to be compiled (Step 4 slice 4f). If the look
        /// splits large chunks, that too, through all its rounds (Step 5 slice 5f). Leaves nothing.
        /// </summary>
        public void WarmUp()
        {
            if (particles == null) return;
            Practise(1f);
            if (splitter != null)
            {
                Practise(2f * look.Split.WholeSize);
                for (int round = 0; round < look.Split.Rounds; round++)
                {
                    splitter.Draw(null, null);   // builds the meshes. Without materials nothing shows up in the first picture
                    splitter.Tick(look.Split.RoundSeconds);
                }
            }
            particles.Clear();
        }

        /// <summary>Dissolves a cube of this size.</summary>
        private void Practise(float size)
        {
            var box = new ConvexShape(Allocator.Temp);
            var corners = new NativeArray<float3>(SlabGeometry.CornerCount, Allocator.Temp);
            for (int i = 0; i < 4; i++)
            {
                corners[i] = new float3(i == 1 || i == 2 ? 1f : 0f, 0f, i > 1 ? 1f : 0f) * size;
                corners[i + 4] = corners[i] + math.up() * size;
            }
            box.SetFromSlab(corners, 0);
            var one = new ConvexPieces(Allocator.Temp);
            one.Add(box);
            Show(one, Pose.identity);
            one.Dispose();
            corners.Dispose();
            box.Dispose();
        }

        /// <summary>Breaks these pieces into particles. Large ones split first, if the look says so.</summary>
        /// <param name="pose">Where the pieces' coordinates are in the world.</param>
        /// <param name="motion">How the pieces moved, which the particles go on doing. Leave out for pieces at rest.</param>
        public void Show(in ConvexPieces pieces, Pose pose, DissolveMotion motion = default)
        {
            if (particles == null) return;
            using var timing = BreakMarkers.Particles.Auto();
            for (int i = 0; i < pieces.Count; i++)
                if (splitter == null || !splitter.TryAdd(pieces, i, pose, motion)) Emit(pieces, i, 1, pose, motion);
        }

        private void Emit(ConvexPieces pieces, Pose pose, DissolveMotion motion) => Emit(pieces, 0, pieces.Count, pose, motion);

        private void Emit(in ConvexPieces pieces, int first, int count, Pose pose, DissolveMotion motion)
        {
            var shape = new ConvexShape(Allocator.Temp);
            var points = new NativeList<double3>(look.Particles, Allocator.Temp);
            for (int i = first; i < first + count; i++)
            {
                pieces.CopyTo(i, ref shape);
                // Only for the look, so any seed will do.
                uint seed = HitSeed.Mix(++shown);
                VoronoiFracture.ScatterEvenly(shape, look.Particles, seed, points);
                double3 middle = shape.Centre();
                float full = Mathf.Pow((float)SeamJoiner.Volume(shape) / points.Length / ShapeVolume, 1f / 3f);
                var random = new HitRandom(seed);
                foreach (double3 p in points)
                {
                    float Next(float low, float high) => Mathf.Lerp(low, high, (float)random.NextDouble());
                    Vector3 away = pose.rotation * (Vector3)(float3)(p - middle), at = pose.position + pose.rotation * (Vector3)(float3)p;
                    var one = new ParticleSystem.EmitParams
                    {
                        position = at,
                        velocity = away.normalized * look.Drift + motion.At(at),
                        startSize = full * Next(0.7f, 1.3f),
                        startLifetime = look.Seconds,
                        startColor = Color.white,
                        rotation3D = new Vector3(Next(0f, 360f), Next(0f, 360f), Next(0f, 360f)),
                    };
                    particles.Emit(one, 1);
                }
            }
            points.Dispose();
            shape.Dispose();
        }

        public void Dispose()
        {
            splitter?.Dispose();
            DestroySafely(go);
            DestroySafely(shard);
        }

        /// <summary>Eight flat triangles, 1 m from tip to tip. Every triangle has its own corners, so it is flat-shaded.</summary>
        private static Mesh BuildShard()
        {
            var vertices = new Vector3[24];
            var normals = new Vector3[24];
            var triangles = new int[24];
            for (int f = 0; f < 8; f++)
            {
                var x = new Vector3((f & 1) == 0 ? 0.5f : -0.5f, 0f, 0f);
                var y = new Vector3(0f, (f & 2) == 0 ? 0.5f : -0.5f, 0f);
                var z = new Vector3(0f, 0f, (f & 4) == 0 ? 0.5f : -0.5f);
                Vector3 outward = (x + y + z).normalized;
                if (Vector3.Dot(Vector3.Cross(y - x, z - x), outward) < 0f) (y, z) = (z, y);
                vertices[3 * f] = x;
                vertices[3 * f + 1] = y;
                vertices[3 * f + 2] = z;
                for (int k = 0; k < 3; k++)
                {
                    normals[3 * f + k] = outward;
                    triangles[3 * f + k] = 3 * f + k;
                }
            }
            return new Mesh { name = "Dissolve particle (1 m)", vertices = vertices, normals = normals, triangles = triangles };
        }

        private static void DestroySafely(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Object.Destroy(target);
            else Object.DestroyImmediate(target);
        }
    }
}
