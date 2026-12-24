using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>The particles of dissolving stone themselves (Step 5 slice 5d). They only exist while the game runs.</summary>
    public class DissolveEffectTests
    {
        private GameObject host;

        [SetUp]
        public void SetUp() => host = new GameObject("DissolveEffectTests");

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(host);

        private static IcicleSpellData Icicle =>
            AssetDatabase.LoadAssetAtPath<IcicleSpellData>("Assets/_Project/Data/Spells/Icicle.asset");

        /// <summary>One box of 1 x 2 x 0.5 m with a corner at (3, 4, 5).</summary>
        private static ConvexPieces Box()
        {
            var box = new ConvexShape(Allocator.Temp);
            var corners = new NativeArray<float3>(SlabGeometry.CornerCount, Allocator.Temp);
            for (int i = 0; i < 4; i++)
            {
                corners[i] = new float3(3f + (i == 1 || i == 2 ? 1f : 0f), 4f, 5f + (i > 1 ? 0.5f : 0f));
                corners[i + 4] = corners[i] + 2f * math.up();
            }
            box.SetFromSlab(corners, 0);
            var pieces = new ConvexPieces(Allocator.Temp);
            pieces.Add(box);
            corners.Dispose();
            box.Dispose();
            return pieces;
        }

        private ParticleSystem.Particle[] Drawn(string name)
        {
            var system = host.GetComponentsInChildren<ParticleSystem>().Single(p => p.name == name);
            var all = new ParticleSystem.Particle[system.particleCount];
            system.GetParticles(all);
            return all;
        }

        private static readonly Pose Turned = new Pose(new Vector3(10f, 0f, -2f), Quaternion.Euler(0f, 90f, 0f));

        [Test]
        public void TheIciclesLookIsUnchanged()
        {
            using var effect = new DissolveEffect("Dissolving stone", Icicle.DissolveLook, host.transform);
            ConvexPieces box = Box();
            effect.Show(box, Turned);
            box.Dispose();
            var all = Drawn("Dissolving stone");
            Assert.AreEqual(30, all.Length);
            // Taken from the code before the effect was moved and shared with debris.
            Check(all[0], new Vector3(15.48902f, 4.42522f, -5.93486f), new Vector3(0.15738f, -0.37847f, -0.28634f), 0.59870f, new Vector3(84.175f, 260.011f, 84.448f));
            Check(all[1], new Vector3(15.13973f, 5.89016f, -5.59920f), new Vector3(-0.06110f, 0.49320f, -0.05496f), 0.73361f, new Vector3(251.549f, 89.886f, 102.137f));
            Check(all[29], new Vector3(15.14205f, 4.04878f, -5.78939f), new Vector3(-0.05397f, -0.47556f, -0.14468f), 0.74954f, new Vector3(170.963f, 146.872f, 281.673f));
            Vector3 middle = all.Aggregate(Vector3.zero, (s, p) => s + p.position / all.Length);
            Assert.Less(Vector3.Distance(new Vector3(15.26570f, 4.89427f, -5.47020f), middle), 1e-4f);
            Assert.AreEqual(18.2227f, all.Sum(p => p.startSize), 1e-3f);
            Assert.AreEqual("DissolvingStone", host.GetComponentInChildren<ParticleSystemRenderer>().sharedMaterial.name);
        }

        private static void Check(ParticleSystem.Particle p, Vector3 position, Vector3 velocity, float size, Vector3 rotation)
        {
            Assert.Less(Vector3.Distance(position, p.position), 1e-4f);
            Assert.Less(Vector3.Distance(velocity, p.velocity), 1e-4f);
            Assert.AreEqual(size, p.startSize, 1e-4f);
            Assert.Less(Vector3.Distance(rotation, p.rotation3D), 1e-2f);
            Assert.AreEqual(0.4f, p.startLifetime, 1e-6f);
            Assert.AreEqual(new Color32(255, 255, 255, 255), p.startColor);
        }
    }
}
