using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Unascended.Tests
{
    /// <summary>
    /// Real landings in the real scene, with the game running (Step 4 slice 4c). The sums are checked in the EditMode
    /// test LandingDamageTests. The physics is Unity's, so these check what must always hold, not exact pieces.
    /// </summary>
    public class LandingTests
    {
        private const float Density = 2500f;

        private TowerSpawner spawner;
        private DestructibleStructure tower;
        private HitLog log;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            yield return SceneManager.LoadSceneAsync("BaselineTest");
            yield return null;
            spawner = Object.FindAnyObjectByType<TowerSpawner>();
            Respawn();
        }

        private void Respawn()
        {
            spawner.Spawn();
            tower = spawner.Structure;
            log = new HitLog(1u);
        }

        private static ImpactTarget[] ChunksIn(Rigidbody body) => body.GetComponentsInChildren<ImpactTarget>();

        private double FallenVolume() => Enumerable.Range(0, tower.Fallen.Count).Sum(i => tower.Fallen.VolumeOf(i));

        private float3[] Standing() => tower.Live.Shapes.Corners.AsArray().ToArray();

        /// <summary>Breaks the wall without any shove, and returns the pieces that came loose, the heaviest first.</summary>
        private Rigidbody[] KnockLoose()
        {
            Assert.IsTrue(tower.RaycastStanding(new Vector3(10f, 9f, 0.25f), Vector3.left, 100f, out RaycastHit hit));
            Assert.IsTrue(DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), 1f, 4, hit.point,
                Vector3.left, out _, out _));
            tower.FinishBuilding();
            return tower.Bodies.OrderByDescending(b => b.mass).ToArray();
        }

        /// <summary>Puts a body in the air, not moving, with its lowest point this high above the floor.</summary>
        private static void Hold(Rigidbody body, float x, float z, float height)
        {
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.position = body.transform.position = new Vector3(x, 60f, z);
            Physics.SyncTransforms();
            float lowest = body.GetComponentsInChildren<Collider>().Min(c => c.bounds.min.y);
            body.position = body.transform.position = new Vector3(x, 60f - lowest + height, z);
            Physics.SyncTransforms();
        }

        private static IEnumerator Steps(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
        }

        /// <summary>Drops one body from this high on empty floor, in a fresh tower each time so it is always the same body.</summary>
        private IEnumerator DropHeaviest(float height, List<LandingRecord> result)
        {
            Respawn();
            Rigidbody body = KnockLoose()[0];
            foreach (Rigidbody other in tower.Bodies) if (other != body) other.isKinematic = true;   // out of the way
            Hold(body, 14f, 14f, height);
            int bodies = tower.Bodies.Count;
            yield return Steps(math.sqrt(2f * height / 9.81f) + 1f);
            Assert.AreEqual(bodies + tower.BodiesFromLandings, tower.Bodies.Count, "Every new body came from a landing");
            result.AddRange(tower.Landings);
        }

        [UnityTest]
        public IEnumerator ADropBelowTheLimitNeverBreaks()
        {
            Rigidbody[] loose = KnockLoose();
            int chunks = tower.Fallen.Count;
            Assert.Greater(loose.Length, 20);
            // In a row along two edges of the floor, clear of the tower and each other.
            for (int i = 0; i < loose.Length; i++)
                Hold(loose[i], i % 2 == 0 ? 10f + 3f * (i / 2 % 3) : -10f - 3f * (i / 2 % 3), -18f + 3f * (i / 6), 1.5f);
            yield return Steps(3f);
            Assert.IsTrue(loose.All(b => b != null && b.worldCenterOfMass.y < 1.5f), "All landed");
            Assert.AreEqual(0, tower.Landings.Count);
            Assert.AreEqual(chunks, tower.Fallen.Count);
        }

        [UnityTest]
        public IEnumerator JustBelowTheSizeLimitABodyStaysWholeAndJustAboveItBreaks()
        {
            // The same body twice, with the limit moved to just above and just below its size. In a copy of the data file.
            System.Reflection.FieldInfo Field(System.Type type, string field) =>
                type.GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            float volume = KnockLoose()[0].mass / Density;
            FractureData copy = Object.Instantiate((FractureData)Field(typeof(TowerSpawner), "fracture").GetValue(spawner));
            Field(typeof(TowerSpawner), "fracture").SetValue(spawner, copy);   // the next test loads the scene again
            foreach ((float limit, bool whole) in new[] { (1.01f * volume, true), (0.99f * volume, false) })
            {
                Field(typeof(FractureData), "landingLeastVolume").SetValue(copy, limit);
                var landings = new List<LandingRecord>();
                yield return DropHeaviest(10f, landings);
                Debug.Log($"{volume:0.00} m3 from 10 m, limit {limit:0.00} m3: {landings.Count} breaks");
                if (whole) Assert.AreEqual(0, landings.Count);
                else Assert.Greater(landings.Count, 0);
            }
            Object.Destroy(copy);
        }

        [UnityTest]
        public IEnumerator SmallRubbleLandsWholeFromHighUpAndSpellsStillBreakIt()
        {
            Rigidbody[] all = KnockLoose(), small = all.Where(b => b.mass < Density).ToArray();
            foreach (Rigidbody big in all.Except(small)) big.isKinematic = true;   // out of the way
            Assert.Greater(small.Length, 20);
            for (int i = 0; i < small.Length; i++)
                Hold(small[i], i % 2 == 0 ? 10f + 3f * (i / 2 % 3) : -10f - 3f * (i / 2 % 3), -18f + 3f * (i / 6), 15f);
            int chunks = tower.Fallen.Count;
            yield return Steps(4f);
            Assert.IsTrue(small.All(b => b != null && b.worldCenterOfMass.y < 1.5f), "All landed");
            Assert.AreEqual(0, tower.Landings.Count);
            Assert.AreEqual(chunks, tower.Fallen.Count);

            Rigidbody target = small[0];
            Debug.Log($"{small.Length} pieces landed whole, the biggest {target.mass / Density:0.00} m3");
            Assert.IsTrue(DestructibleStructure.ApplyHit(log, ChunksIn(target)[0], 1f, 4, target.worldCenterOfMass, Vector3.down, out _, out BreakResult result));
            Assert.Greater(result.PieceCount, 1, "A spell breaks it");
            tower.FinishBuilding();
            Assert.AreEqual(all.Length - 1 + result.BodiesNow, tower.Bodies.Count);
        }

        [UnityTest]
        public IEnumerator AHigherDropBreaksDeeperWhereItLands()
        {
            int before = 0;
            foreach (float height in new[] { 1.5f, 4f, 40f })
            {
                var landings = new List<LandingRecord>();
                yield return DropHeaviest(height, landings);
                int depth = landings.Count == 0 ? 0 : landings[0].Depth;
                Debug.Log($"Drop from {height} m: " + (depth == 0 ? "whole"
                    : $"{landings[0].Mass:0} kg at {landings[0].Speed:0.0} m/s, depth {depth}, {landings.Count} breaks, {tower.Bodies.Count} bodies"));
                if (height < 2f) Assert.AreEqual(0, depth);
                else
                {
                    Assert.Greater(depth, before, $"{height} m");
                    Assert.AreEqual(math.sqrt(2f * 9.81f * height), landings[0].Speed, 0.3f, "Speed of a free fall");
                    Assert.IsTrue(tower.Bodies.Where(b => !b.isKinematic).All(b => b.position.x > 5f && b.position.z > 5f), "Nothing flew far");
                }
                before = depth;
            }
        }

        [UnityTest]
        public IEnumerator TheReadoutOnScreenCountsTheDebris()
        {
            var caster = Object.FindAnyObjectByType<BaselineCaster>();
            string Readout() => (string)typeof(BaselineCaster)
                .GetField("readout", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(caster);
            yield return new WaitForSecondsRealtime(0.4f);
            StringAssert.Contains("\nDebris 0 / 300 bodies   (0 moving, 0 chunks)\n", Readout());
            foreach (Rigidbody body in KnockLoose()) body.isKinematic = true;   // so the numbers stay as they are
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.Greater(tower.Bodies.Count, 20);
            StringAssert.Contains($"\nDebris {tower.Bodies.Count} / 300 bodies ", Readout());
            Respawn();
            yield return new WaitForSecondsRealtime(0.4f);
            StringAssert.Contains("\nDebris 0 / 300 bodies ", Readout(), "It finds the new tower");
        }

        [UnityTest]
        public IEnumerator ATurnedBodyBreaksAtTheCornerThatTouches()
        {
            Rigidbody body = KnockLoose()[0];
            foreach (Rigidbody other in tower.Bodies) if (other != body) other.isKinematic = true;
            Quaternion turn = Quaternion.Euler(50f, 20f, 115f);
            body.rotation = body.transform.rotation = turn;
            Hold(body, 14f, 14f, 6f);

            // The lowest corner as it hangs there, looked up among the shapes in the chunk list.
            Vector3 down = Quaternion.Inverse(turn) * Vector3.down;
            var chunks = new HashSet<int>(ChunksIn(body).Select(c => c.SlabId));
            Vector3 lowest = default;
            float best = float.MinValue;
            for (int i = 0; i < tower.Fallen.Count; i++)
            {
                if (!chunks.Contains(tower.Fallen[i].Id)) continue;
                ConvexPiece info = tower.Fallen.Shapes.Pieces[i];
                for (int c = 0; c < info.CornerCount; c++)
                {
                    Vector3 corner = tower.Fallen.Shapes.Corners[info.CornerStart + c];
                    if (Vector3.Dot(corner, down) <= best) continue;
                    best = Vector3.Dot(corner, down);
                    lowest = corner;
                }
            }
            yield return Steps(1.8f);
            Assert.Greater(tower.Landings.Count, 0);
            Assert.Less(Vector3.Distance(lowest, tower.Landings[0].Point), 0.3f, "Metres from the corner that touched");
        }

        [UnityTest]
        public IEnumerator RightAfterABreakLandingBreaksNothing()
        {
            void Throw(Rigidbody body)
            {
                Hold(body, 14f, 14f, 1f);
                body.linearVelocity = Vector3.down * 20f;   // lands after 0.05 s
            }
            Rigidbody first = KnockLoose()[0];
            Throw(first);
            yield return Steps(0.4f);
            Assert.AreEqual(0, tower.Landings.Count, "Within the pause");
            Assert.Less(first.worldCenterOfMass.y, 2.5f, "It did land");
            Throw(first);
            yield return Steps(0.4f);
            Assert.AreEqual(1, tower.Landings.Count, "The pause is over");
        }

        [UnityTest]
        public IEnumerator TheTopSplitsWhereItLandsAndThenComesToRest()
        {
            // A wide floor: which way the large parts roll depends on how the pillars cracked, and over the edge they are removed.
            typeof(TowerSpawner).GetField("floorSize", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(spawner, new Vector2(160f, 160f));   // the next test loads the scene again
            Respawn();
            var cut = new BaseCut(Resources.FindObjectsOfTypeAll<BaselineCasterData>().First());
            cut.Start(tower);
            while (cut.IsRunning || tower.IsBuilding)
            {
                if (cut.TryNextShot(Time.deltaTime, out RaycastHit hit, out Vector3 direction))
                {
                    DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), BaseCut.Power, 4, hit.point,
                        direction, out _, out BreakResult result);
                    cut.Report(result);
                }
                yield return null;
            }
            Rigidbody top = tower.Bodies.OrderByDescending(b => b.mass).First();
            // Left alone it sometimes settles softly on the rubble (about 4 in 10), so drop it beside the rubble.
            Hold(top, 12f, 12f, 10f);
            float whole = top.mass, worst = 0f;
            double volume = FallenVolume();
            float3[] standing = Standing();
            int bodies = tower.Bodies.Count, late = 0;
            double work = 0.0;
            for (float t = 0f; t < 14f; t += Time.deltaTime)
            {
                worst = math.max(worst, Time.unscaledDeltaTime);
                if (tower.LastBreak.LargeParts > 1) work = math.max(work, tower.LastBreak.LongestFrame);
                if (t < 11f) late = tower.Landings.Count;
                yield return null;
            }
            LandingRecord[] ofTop = tower.Landings.Where(l => l.Mass > 0.3f * whole).ToArray();
            // What is left of the body that was the top may have been removed by now, by the cap or over the edge.
            string left = top != null ? $"{top.mass / 1000f:0} t at height {top.worldCenterOfMass.y:0.0} m" : "gone";
            Debug.Log($"Top {whole / 1000f:0} t, now {left}. Landings: {tower.Landings.Count}, of the top {ofTop.Length}: " +
                      $"split: {string.Join(", ", tower.Landings.Where(l => l.Parts > 1).Select(l => $"{l.Mass / 1000f:0} t at {l.Speed:0.0} m/s in {l.Parts}"))}. " +
                      $"Heaviest now: {string.Join(", ", tower.Bodies.OrderByDescending(b => b.mass).Take(8).Select(b => (b.mass / 1000f).ToString("0")))} t. Most break work in a frame {work:0} ms" +
                      $". Per depth: {string.Join(" ", Enumerable.Range(1, 4).Select(d => tower.Landings.Count(l => l.Depth == d)))}. " +
                      $"Bodies {bodies} to {tower.Bodies.Count}. Longest frame {worst * 1000f:0} ms");
            Assert.IsTrue(tower.Landings.All(l => l.Mass >= Density), "Nothing under 1 m3 broke by landing");
            Assert.Greater(ofTop.Length, 0, "The top broke");
            Assert.Greater(ofTop[0].Parts, 1, "Into large parts");
            Assert.Less(tower.Bodies.Max(b => b.mass), 0.9f * whole);
            Assert.GreaterOrEqual(tower.Bodies.Count(b => b.mass > 20000f), 2, "Large parts, not only rubble");
            // Every fallen chunk has its object on some body, and every body its own weight.
            Assert.AreEqual(tower.Fallen.Count, tower.Bodies.Sum(b => ChunksIn(b).Length));
            Assert.AreEqual(FallenVolume() * 2500.0, tower.Bodies.Sum(b => (double)b.mass), 100.0);
            Assert.Less(tower.Landings.Count - late, 5, "No endless chain");
            Assert.LessOrEqual(FallenVolume(), volume * 1.00001, "No stone out of nothing");
            CollectionAssert.AreEqual(standing, Standing(), "What stands is not damaged by what lands on it");
        }
    }
}
