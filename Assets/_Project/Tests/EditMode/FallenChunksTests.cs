using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks the list of fallen chunks (Step 4 slice 4b): they break by the same rules as the structure, only within
    /// their own body, their attachments show when a body splits, and the structure they came from is left alone.
    /// No scene, no physics.
    /// </summary>
    public class FallenChunksTests
    {
        private const float LeastArea = 0.05f;
        private static readonly FractureAmounts Tier4 = new FractureAmounts(2.5f, 30, 1);

        private LiveChunks live, fallen;
        private Attachments holds, fallenHolds;
        private NativeList<int> ids, broken;
        private NativeList<int2> groups;

        [SetUp]
        public void SetUp()
        {
            live = new LiveChunks();
            fallen = LiveChunks.ForFallen();
            holds = new Attachments(LeastArea);
            fallenHolds = new Attachments(LeastArea);
            ids = new NativeList<int>(Allocator.Persistent);
            broken = new NativeList<int>(Allocator.Persistent);
            groups = new NativeList<int2>(Allocator.Persistent);
        }

        [TearDown]
        public void TearDown()
        {
            live.Dispose();
            fallen.Dispose();
            holds.Dispose();
            fallenHolds.Dispose();
            ids.Dispose();
            broken.Dispose();
            groups.Dispose();
        }

        private static void Build(LiveChunks into)
        {
            var slabs = new NativeList<Chunk>(Allocator.Temp);
            var corners = new NativeList<float3>(Allocator.Temp);
            var data = AssetDatabase.LoadAssetAtPath<TowerData>("Assets/_Project/Data/Towers/BaselineTower.asset");
            TowerBuilder.Build(TowerShape.FromData(data), slabs, corners);
            for (int i = 0; i < slabs.Length; i++) into.AddSlab(slabs[i], corners.AsArray());
        }

        private void AddBox(float3 min, float3 max)
        {
            NativeArray<float3> corners = PieceChecks.Box(min, max);
            live.AddSlab(new Chunk { Id = live.NextId, ParentId = Chunk.NoParent, Anchored = true, CornerCount = 8 }, corners);
            corners.Dispose();
        }

        private void Take(int body, IEnumerable<int> chunks)
        {
            holds.Update(live);
            foreach (int id in chunks.ToArray()) fallen.TakeFrom(live, id, body);
            fallenHolds.TakeFrom(holds, fallen);
        }

        private static float3[] Shape(LiveChunks list, int id)
        {
            ConvexPiece info = list.Shapes.Pieces[list.IndexOf(id)];
            return list.Shapes.Corners.AsArray().GetSubArray(info.CornerStart, info.CornerCount).ToArray();
        }

        private static string Text(Attachments a) =>
            string.Join(";", a.All.ToArray().OrderBy(x => x.A).ThenBy(x => x.B).Select(x => $"{x.A}-{x.B}:{x.Area}"));

        /// <summary>The attachments kept so far must be what looking at every pair again gives.</summary>
        private void AssertHoldsAreRight()
        {
            using var fresh = new Attachments(LeastArea);
            fresh.Update(fallen);
            Assert.AreEqual(Text(fresh), Text(fallenHolds));
        }

        [Test]
        public void TakenChunksKeepNumberAndShapeAndAreFoundInAnyOrder()
        {
            Build(live);
            float3[] shape = Shape(live, 5);
            Take(1, new[] { 170, 5, 90 });
            Take(2, new[] { 3, 171 });
            Assert.AreEqual(175, live.Count);
            Assert.AreEqual(-1, live.IndexOf(5));
            CollectionAssert.AreEqual(shape, Shape(fallen, 5));
            CollectionAssert.AreEqual(new[] { 170, 5, 90, 3, 171 }, Enumerable.Range(0, 5).Select(i => fallen[i].Id));
            foreach (int id in new[] { 170, 5, 90, 3, 171 }) Assert.AreEqual(id, fallen[fallen.IndexOf(id)].Id);
            Assert.AreEqual(-1, fallen.IndexOf(6));
            Assert.IsTrue(Enumerable.Range(0, 5).All(i => !fallen[i].Anchored), "Nothing that fell stands on the floor");
            Assert.AreEqual(2, fallen[fallen.IndexOf(3)].Body);
            Assert.Throws<ArgumentException>(() => fallen.TakeFrom(live, 5, 1), "Taken already");
            Assert.Throws<InvalidOperationException>(() => live.TakeFrom(live, 6, 1));

            fallen.Remove(new NativeArray<int>(new[] { 5, 3 }, Allocator.Temp));
            Assert.AreEqual(-1, fallen.IndexOf(5));
            Assert.AreEqual(2, fallen.IndexOf(171), "The others moved up");
        }

        [Test]
        public void ManyChunksTakenOutTogetherLeaveTheSameAsOneByOne()
        {
            Build(live);
            using var other = new LiveChunks();
            using var otherFallen = LiveChunks.ForFallen();
            Build(other);
            // Pieces of different sizes too, not only slabs.
            foreach (LiveChunks list in new[] { live, other }) list.BreakAround(40, new float3(0f, 5f, 3f), Tier4, 0.05f, 0.5f, 3u, broken);
            int[] some = Enumerable.Range(0, live.Count).Where(i => i % 3 != 1).Select(i => live[i].Id).Reverse().ToArray();
            using var all = new NativeArray<int>(some, Allocator.Temp);
            using var bodies = new NativeArray<int>(some.Select(id => 1 + id % 4).ToArray(), Allocator.Temp);
            fallen.TakeFrom(live, all, bodies);
            for (int i = 0; i < some.Length; i++) otherFallen.TakeFrom(other, some[i], bodies[i]);
            Assert.AreEqual(Everything(other), Everything(live));
            Assert.AreEqual(Everything(otherFallen), Everything(fallen));

            using var gone = new NativeArray<int>(some.Where((_, i) => i % 5 < 3).ToArray(), Allocator.Temp);
            fallen.Remove(gone);
            foreach (int id in gone)
            {
                using var one = new NativeArray<int>(new[] { id }, Allocator.Temp);
                otherFallen.Remove(one);
            }
            Assert.AreEqual(some.Length - gone.Length, fallen.Count);
            Assert.AreEqual(Everything(otherFallen), Everything(fallen));

            string before = Everything(live);
            using var wrong = new NativeArray<int>(new[] { live[0].Id, live[1].Id, live[2].Id, live[3].Id, live[4].Id, some[0] }, Allocator.Temp);
            Assert.Throws<ArgumentException>(() => live.Remove(wrong));
            Assert.AreEqual(before, Everything(live), "A wrong number changes nothing");
        }

        /// <summary>The whole list as text: numbers, bodies, order and every shape with its faces.</summary>
        private static string Everything(LiveChunks list) => string.Join("\n", Enumerable.Range(0, list.Count).Select(i =>
        {
            ConvexPiece p = list.Shapes.Pieces[i];
            return $"{list[i].Id} {list[i].ParentId} {list[i].Body} {list[i].Anchored} {list.OrderOf(i)} {p.CornerStart} {p.FaceStart} " +
                   string.Join(" ", Enumerable.Range(0, p.CornerCount).Select(c => math.asuint(list.Shapes.Corners[p.CornerStart + c]))) + " " +
                   string.Join(" ", Enumerable.Range(0, p.FaceCount).Select(f => list.Shapes.Faces[p.FaceStart + f]).Select(f =>
                       $"{f.Normal} {f.LoopStart}: " + string.Join(",", Enumerable.Range(0, f.LoopCount).Select(k => list.Shapes.Loops[f.LoopStart + k]))));
        }));

        [Test]
        public void AFallenBodyBreaksExactlyLikeTheWallAndUsesNoNumbersOfTheStructure()
        {
            Build(live);
            var hit = new float3(0f, 9f, 3f);
            using var same = new LiveChunks();
            Build(same);
            int expected = same.BreakAround(50, hit, Tier4, 0.05f, 0.5f, 77u, broken);
            int[] expectedBroken = broken.AsArray().ToArray();

            Take(1, Enumerable.Range(0, 180));
            Assert.AreEqual(expected, fallen.BreakAround(50, hit, Tier4, 0.05f, 0.5f, 77u, broken));
            CollectionAssert.AreEqual(expectedBroken, broken.AsArray().ToArray());
            CollectionAssert.AreEqual(same.Shapes.Corners.AsArray().ToArray(), fallen.Shapes.Corners.AsArray().ToArray());
            for (int i = 0; i < expected; i++)
            {
                LiveChunk a = same[same.Count - expected + i], b = fallen[fallen.Count - expected + i];
                Assert.AreEqual(180 + i, a.Id);
                Assert.AreEqual(LiveChunks.FirstFallenId + i, b.Id);
                Assert.AreEqual((a.Loose, a.PartOfWall, a.Level, a.ParentId, 1), (b.Loose, b.PartOfWall, b.Level, b.ParentId, b.Body));
            }
            Assert.AreEqual(180, live.NextId);
            fallenHolds.Update(fallen);
            AssertHoldsAreRight();
        }

        [Test]
        public void AHitBreaksOnlyItsOwnBody()
        {
            // The hit is on slab 50. Its neighbours are in another body, so they are somewhere else in the scene.
            // Put apart by hand here (in the game attached chunks always fall together), so nothing is taken over.
            Build(live);
            for (int i = 0; i < 180; i++) fallen.TakeFrom(live, i, i == 50 ? 1 : 2);
            fallenHolds.Update(fallen);
            Assert.IsFalse(fallenHolds.All.ToArray().Any(a => a.A == 50 || a.B == 50), "Bodies do not hold on to each other");
            fallen.BreakAround(50, new float3(0f, 9f, 3f), Tier4, 0.05f, 0.5f, 77u, broken);
            CollectionAssert.AreEqual(new[] { 50 }, broken.AsArray().ToArray());
            Assert.AreEqual(179, Enumerable.Range(0, fallen.Count).Count(i => fallen[i].Body == 2));
            fallenHolds.Update(fallen);
            AssertHoldsAreRight();
            fallenHolds.FindFalling(fallen, ids, groups, 2);
            Assert.AreEqual(1, groups.Length);
            Assert.AreEqual(179, ids.Length);
        }

        [Test]
        public void CuttingABeamInTheMiddleSplitsItAndKeepsTheVolume()
        {
            for (int i = 0; i < 9; i++) AddBox(new float3(i, 0f, 0f), new float3(i + 1, 1f, 1f));
            Take(1, Enumerable.Range(0, 9));
            fallenHolds.FindFalling(fallen, ids, groups, 1);
            Assert.AreEqual(1, groups.Length, "One beam");

            fallen.BreakAround(4, new float3(4.5f, 1f, 0.5f), new FractureAmounts(1.5f, 16, 1), 0.05f, 0.5f, 5u, broken);
            fallenHolds.Update(fallen);
            AssertHoldsAreRight();
            Assert.AreEqual(9.0, PieceChecks.TotalVolume(fallen.Shapes), 1e-3);
            fallenHolds.FindFalling(fallen, ids, groups, 1);
            Assert.AreEqual(fallen.Count, ids.Length, "Every chunk is in a group");

            // Each group becomes a body. The two ends are no longer connected.
            int body = 2;
            foreach (int2 g in groups)
            {
                for (int i = 0; i < g.y; i++) fallen.SetBody(ids[g.x + i], body);
                body++;
            }
            int left = fallen[fallen.IndexOf(0)].Body, right = fallen[fallen.IndexOf(8)].Body;
            Assert.AreNotEqual(left, right);
            Assert.AreEqual(left, fallen[fallen.IndexOf(1)].Body);
            Assert.Greater(groups.Length, 5, "The small pieces in the middle came loose");
            AssertHoldsAreRight();
            fallenHolds.FindFalling(fallen, ids, groups, left);
            Assert.AreEqual(1, groups.Length);
        }
    }
}
