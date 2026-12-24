using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// The part of <see cref="FallingTests"/> about single pieces under the smallest size (Step 5 slice 5d): they dissolve
    /// as they break off and never become bodies, and no stone is lost. How particles move: PlayMode DissolveTests.
    /// </summary>
    public partial class FallingTests
    {
        private static float SmallestSize => Load<DestructionBudgets>("Budgets/BaselineBudgets").MinChunkSize;

        private void AssertNoBodyIsTooSmall()
        {
            foreach (Rigidbody body in tower.Bodies)
            {
                ImpactTarget[] chunks = ChunksIn(body);
                if (chunks.Length == 1)
                    Assert.GreaterOrEqual(tower.Fallen.SizeOf(tower.Fallen.IndexOf(chunks[0].SlabId)), SmallestSize, body.name);
            }
        }

        [Test]
        public void SinglePiecesUnderTheSmallestSizeDissolveAndNoStoneIsLost()
        {
            Assert.AreEqual(0.25f, SmallestSize);
            tower.MostBodies = 10000;   // so only the size decides what dissolves
            double whole = Volume(tower.Live), evaporated = 0.0;
            int tooSmall = 0;
            void Check(BreakResult result, string when)
            {
                tooSmall += result.TooSmallCount;
                evaporated += result.EvaporatedVolume;
                tower.FinishBuilding();
                AssertBodiesMatchTheList();
                AssertNoBodyIsTooSmall();
                Assert.AreEqual(tooSmall, tower.Dissolved.Chunks, when);
                Assert.AreEqual(whole, Volume(tower.Live) + Volume(tower.Fallen) + evaporated + tower.Dissolved.Volume, whole * 1e-5, when);
            }

            // The wall, whole and broken, at every strength.
            for (int n = 0; n < 24; n++)
            {
                Vector3 way = Quaternion.Euler(0f, 60f * (n / 8), 0f) * Vector3.left;
                Vector3 from = new Vector3(0f, 5f + 0.4f * (n % 8), 0.25f) - 20f * way;
                if (!tower.RaycastStanding(from, way, 40f, out RaycastHit hit)) continue;
                Assert.IsTrue(DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), 1f, 1 + n % 4, hit.point,
                    way, out _, out BreakResult result, 0f, 0f, new Evaporation(n % 2, 0.3f)));
                Check(result, $"Hit {n} on the wall");
            }
            int ofTheWall = tooSmall;
            Assert.Greater(ofTheWall, 0, "Otherwise this checks nothing");

            // What fell, while it moves.
            int hits = 0;
            for (int n = 0; n < 40; n++)
            {
                Rigidbody body = tower.Bodies.OrderByDescending(b => b.mass).ElementAt(n % 10);
                Vector3 way = Quaternion.Euler(0f, 77f * n, 0f) * Vector3.forward;
                if (!HitBody(body, Vector3.zero, way, 1 + n % 4, out _, out _, out BreakResult result)) continue;
                hits++;
                Check(result, $"Hit {n} on what fell");
                for (int i = 0; i < 3; i++) StepPhysics();
            }
            TestContext.WriteLine($"{ofTheWall} too small from the wall, {tooSmall - ofTheWall} from {hits} hits on what fell, " +
                                  $"{tower.Dissolved.Volume:0.0000} m3 together, {tower.Bodies.Count} bodies");
            Assert.Greater(tooSmall, ofTheWall);
        }
    }
}
