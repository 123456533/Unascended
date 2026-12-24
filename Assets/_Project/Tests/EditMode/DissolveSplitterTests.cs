using System.Collections.Generic;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>Large removed chunks split a few times before they dissolve (Step 5 slice 5d). Drawing: checked by eye in Play mode.</summary>
    public class DissolveSplitterTests
    {
        private const float Drift = 0.5f;
        private readonly List<(double volume, float size, Vector3 middle, Vector3 speed)> dissolved = new List<(double, float, Vector3, Vector3)>();
        private DissolveSplitter splitter;

        [SetUp]
        public void SetUp() => dissolved.Clear();

        [TearDown]
        public void TearDown() => splitter?.Dispose();

        private void Make(int rounds = 3, int most = 200, float wholeSize = 2f) =>
            splitter = new DissolveSplitter(new DissolveSplit(wholeSize, 4, rounds, 0.15f, most), Drift, (shapes, pose, motion) =>
            {
                Vector3 middle = Vector3.zero;
                float3 lo = float.MaxValue, hi = float.MinValue;
                foreach (float3 c in shapes.Corners)
                {
                    middle += (Vector3)c / shapes.Corners.Length;
                    lo = math.min(lo, c);
                    hi = math.max(hi, c);
                }
                middle = pose.position + pose.rotation * middle;
                dissolved.Add((PieceChecks.TotalVolume(shapes), math.cmax(hi - lo), middle, motion.At(middle)));
            });

        private bool Add(float size, Pose pose, DissolveMotion motion)
        {
            var box = new ConvexShape(Allocator.Temp);
            NativeArray<float3> corners = PieceChecks.Box(new float3(1f, 2f, 3f), new float3(1f, 2f, 3f) + size);
            box.SetFromSlab(corners, 0);
            var pieces = new ConvexPieces(Allocator.Temp);
            pieces.Add(box);
            bool added = splitter.TryAdd(pieces, 0, pose, motion);
            pieces.Dispose();
            corners.Dispose();
            box.Dispose();
            return added;
        }

        [Test]
        public void AHugeChunkSplitsThreeTimesAndThenDissolvesWithoutLosingStone()
        {
            Make();
            Assert.IsTrue(Add(20f, Pose.identity, default));
            foreach (int expected in new[] { 4, 16, 64 })
            {
                Assert.AreEqual(expected, splitter.Count);
                Assert.AreEqual(8000.0, splitter.Volume(), 0.1);
                Assert.AreEqual(0, dissolved.Count);
                splitter.Tick(0.1f);
                Assert.AreEqual(expected, splitter.Count, "Too soon");
                splitter.Tick(0.06f);
            }
            Assert.AreEqual(0, splitter.Count);
            Assert.AreEqual(64, dissolved.Count, "Whatever their size");
            double volume = 0.0;
            foreach (var d in dissolved) volume += d.volume;
            Assert.AreEqual(8000.0, volume, 0.1);
        }

        [Test]
        public void SmallChunksAndSmallPartsDissolveRightAway()
        {
            Make();
            Assert.IsFalse(Add(2f, Pose.identity, default), "At the limit");
            Assert.AreEqual(0, splitter.Count);
            Assert.IsTrue(Add(2.6f, Pose.identity, default), "Above it");
            for (int i = 0; i < 3; i++) splitter.Tick(0.16f);
            Assert.AreEqual(0, splitter.Count);
            int small = 0;
            foreach (var d in dissolved) if (d.size <= 2f) small++;
            Assert.Greater(small, 0);
            Assert.Less(dissolved.Count, 64, "Small parts did not split again");
        }

        [Test]
        public void WithoutRoundsNothingSplits()
        {
            Make(rounds: 0);
            Assert.IsFalse(Add(20f, Pose.identity, default));
        }

        [Test]
        public void NeverMorePiecesThanTheLimit()
        {
            Make(most: 30);
            int added = 0;
            for (int i = 0; i < 20; i++) if (Add(20f, Pose.identity, default)) added++;
            Assert.AreEqual(7, added, "The others dissolve right away");
            for (int i = 0; i < 40; i++)
            {
                Assert.LessOrEqual(splitter.Count, 30);
                splitter.Tick(0.02f);
            }
            Assert.AreEqual(0, splitter.Count);
            double volume = 0.0;
            foreach (var d in dissolved) volume += d.volume;
            Assert.AreEqual(7 * 8000.0, volume, 1.0);
        }

        [Test]
        public void ThePartsStartWhereTheChunkIsAndKeepItsSpeedAndSpin()
        {
            Make(rounds: 1);
            var pose = new Pose(new Vector3(50f, 10f, -4f), Quaternion.Euler(20f, 130f, -50f));
            Vector3 middle = pose.position + pose.rotation * new Vector3(6f, 7f, 8f);   // of a 10 m box
            Vector3 speed = new Vector3(3f, -8f, 2f), turning = new Vector3(0f, 1f, 0.5f);
            Assert.IsTrue(Add(10f, pose, new DissolveMotion(speed, turning, middle)));
            const float step = 0.001f;
            for (int i = 0; i < 151; i++) splitter.Tick(step);
            Assert.AreEqual(4, dissolved.Count);
            foreach (var d in dissolved)
            {
                // Back to where it began, in the chunk's own directions: inside the chunk.
                Vector3 start = Quaternion.Inverse(pose.rotation) * (d.middle - d.speed * 0.151f - middle);
                Assert.Less(math.cmax(math.abs((float3)start)), 5f);
                Vector3 drift = d.speed - speed - Vector3.Cross(turning, pose.rotation * start);
                Assert.AreEqual(Drift, drift.magnitude, 0.05f);
            }
        }
    }
}
