using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;
using Unascended.Magic;
using Unity.Mathematics;
using UnityEngine;

namespace Unascended.Tests
{
    /// <summary>
    /// The part of <see cref="FallingTests"/> about drawing what stands as one mesh per section (draw-call slice D4): the same checks as for
    /// fallen bodies in MergedDrawingTests, on the standing tower. The PlayMode tests in MergedDrawingPlayTests look at every frame of the game.
    /// </summary>
    public partial class FallingTests
    {
        private static int SectionMeshes() => Resources.FindObjectsOfTypeAll<Mesh>().Count(m => m.name == "Merged section");

        /// <summary>Objects of what stands that draw something: sections, and chunks by themselves.</summary>
        private int StandingDrawings() => tower.SectionsMergedNow +
            Enumerable.Range(0, tower.Live.Count).Count(i => tower.MergedDrawingOf(tower.Live[i].Id) == null);

        /// <summary>Some hits around the tower that leave most of it standing.</summary>
        private void DamageAround(int hits, int tier = 3)
        {
            for (int i = 0; i < hits; i++)
                Hit(Quaternion.Euler(0f, 67f * i, 0f) * new Vector3(10f, 0f, 0f) + Vector3.up * (5f + 2.3f * i),
                    Quaternion.Euler(0f, 67f * i, 0f) * Vector3.left, tier, 0.75f);
        }

        [Test]
        public void TheStandingTowerIsDrawnAsSectionsAndNothingElseChanges([Values(false, true)] bool damaged)
        {
            if (damaged)
            {
                DamageAround(5);
                tower.FinishBuilding();
                Assert.Greater(tower.Live.Count, 150);
            }
            string saved = spawner.TakeSnapshot(log).ToJson();
            float3[] corners = CornersOf(tower.Live);
            var chunks = Enumerable.Range(0, tower.Live.Count).Select(i => tower.Live[i].Id).ToDictionary(id => id, id =>
            {
                GameObject go = tower.ObjectFor(id);
                return (go, drawn: go.GetComponent<MeshFilter>().sharedMesh, exact: go.GetComponent<MeshCollider>().sharedMesh, at: go.transform.position);
            });
            int children = spawner.TowerRoot.childCount, colliders = host.GetComponentsInChildren<Collider>().Length;
            DebrisCount debris = tower.CountDebris();

            MergeAll();
            DrawnChecks.AssertEachChunkDrawnOnce(tower, new HashSet<Mesh>(), "Merged");
            Assert.AreEqual(10, tower.SectionsMergedNow, "20 m in sections of 2 m");
            Assert.AreEqual(10, StandingDrawings(), "Nothing that stands draws itself");
            int drawn = host.GetComponentsInChildren<MeshRenderer>().Count(r => r.enabled);
            Assert.AreEqual(1 + 10 + tower.Bodies.Count, drawn, "The floor, each section and each body");
            for (int s = 0; s < 10; s++)
                foreach (var c in chunks.Where(c => tower.MergedDrawingOf(c.Key) == tower.MergedSection(s)))
                    Assert.That(tower.transform.InverseTransformPoint(c.Value.at).y, Is.InRange(2f * s, 2f * s + 2f));

            foreach (var c in chunks)
            {
                GameObject go = tower.ObjectFor(c.Key);
                Assert.AreSame(c.Value.go, go);
                Assert.AreSame(c.Value.drawn, go.GetComponent<MeshFilter>().sharedMesh);
                Assert.AreSame(c.Value.exact, go.GetComponent<MeshCollider>().sharedMesh);
                Assert.IsTrue(go.activeInHierarchy && go.GetComponent<MeshCollider>().enabled);
                Assert.AreEqual(c.Value.at, go.transform.position);
            }
            Assert.AreEqual(children, spawner.TowerRoot.childCount, "The tower's children are its chunks and nothing else");
            Assert.AreEqual(colliders, host.GetComponentsInChildren<Collider>().Length);
            Assert.AreEqual(debris, tower.CountDebris());
            CollectionAssert.AreEqual(corners, CornersOf(tower.Live));
            Assert.AreEqual(saved, spawner.TakeSnapshot(log).ToJson(), "A save does not see it");
        }

        /// <summary>
        /// Compared with the exact shapes in the chunk list, not with the chunks' own drawn meshes: parts of the wall at full size, small
        /// pieces at 98% around their middle. Also after loading a save, which must keep the mark. By the rules of breaking every small
        /// piece comes loose and falls, so none stands. To see some anyway, the save is changed: every second part of the wall becomes a small piece.
        /// </summary>
        [Test]
        public void SectionsShowPartsOfTheWallAtFullSizeAndSmallPiecesSmaller([Values(false, true)] bool loaded)
        {
            DamageAround(6, tier: 1);
            tower.FinishBuilding();
            if (loaded)
            {
                StructureSnapshot save = StructureSnapshot.FromJson(spawner.TakeSnapshot(log).ToJson());
                int marked = 0;
                for (int i = 0; i < save.chunks.Length; i++)
                    if (save.chunks[i].wall && marked++ % 2 == 0) save.chunks[i].wall = false;
                spawner.Load(save);
                tower = spawner.Structure;
            }
            MergeAll();
            DrawnChecks.AssertEachChunkDrawnOnce(tower, new HashSet<Mesh>(), "Merged");
            Assert.AreEqual(10, tower.SectionsMergedNow);

            var places = new Dictionary<GameObject, Vector3[]>();
            int parts = 0, small = 0;
            for (int i = 0; i < tower.Live.Count; i++)
            {
                LiveChunk chunk = tower.Live[i];
                GameObject drawing = tower.MergedDrawingOf(chunk.Id);
                if (!places.TryGetValue(drawing, out Vector3[] drawn))
                    places.Add(drawing, drawn = drawing.GetComponent<MeshFilter>().sharedMesh.vertices.Distinct().ToArray());
                ConvexPiece info = tower.Live.Shapes.Pieces[i];
                Vector3[] exact = Enumerable.Range(info.CornerStart, info.CornerCount).Select(c => (Vector3)tower.Live.Shapes.Corners[c]).ToArray();
                Vector3 middle = exact.Aggregate(Vector3.zero, (sum, c) => sum + c) / exact.Length;
                bool full = chunk.PartOfWall || chunk.Level == ChunkLevel.Slab;
                if (!full) small++;
                else if (chunk.PartOfWall) parts++;
                foreach (Vector3 corner in exact)
                {
                    Vector3 expected = full ? corner : middle + 0.98f * (corner - middle);
                    Assert.Less(drawn.Min(d => (d - expected).sqrMagnitude), 1e-8f, $"Chunk {chunk.Id}, {(full ? "full size" : "98%")}");
                }
            }
            TestContext.WriteLine($"{tower.Live.Count} chunks, {parts} parts of the wall, {small} small pieces");
            Assert.Greater(parts, 3);
            if (loaded) Assert.Greater(small, 3);
        }

        [Test]
        public void AHitSwitchesOnlyTheSectionsItChangesBackAtOnceAndTheyMergeAgainWhenQuiet()
        {
            Assert.IsFalse(tower.MergeNext(Time.frameCount + 5000, Time.time), "A new tower waits a moment too");
            MergeAll();
            GameObject[] before = Enumerable.Range(0, 10).Select(tower.MergedSection).ToArray();

            // Too weak to break anything: the section that was hit, and only that one.
            Assert.AreEqual(0, Hit(Front, Vector3.left, 0).PieceCount);
            Assert.AreEqual(9, tower.SectionsMergedNow);
            Assert.IsNull(tower.MergedSection(4), "Hit at a height of 9 m");
            DrawnChecks.AssertEachChunkDrawnOnce(tower, new HashSet<Mesh>(), "After a weak hit");
            Assert.IsFalse(tower.MergeNext(Time.frameCount + 5000, Time.time), "Not right away again");
            MergeAll();
            Assert.AreEqual(10, tower.SectionsMergedNow);

            // A strong one: all it reaches, before any piece has its object. Checked after every step of building.
            var compared = new HashSet<Mesh>();
            BreakResult result = Hit(Front, Vector3.left, 4, 1f);
            Assert.Greater(result.PieceCount, 10);
            Assert.IsNull(tower.MergedSection(4));
            Assert.Less(tower.SectionsMergedNow, 9);
            foreach (int far in new[] { 0, 1, 8, 9 }) Assert.AreSame(before[far], tower.MergedSection(far), "Untouched sections stay as they are");
            DrawnChecks.AssertEachChunkDrawnOnce(tower, compared, "Right after a strong hit");
            int steps = 0;
            for (; tower.IsBuilding; steps++)
            {
                Assert.IsFalse(tower.MergeNext(Time.frameCount + 5000, float.MaxValue), "Not while a break is being built");
                // The limit per frame is used up at once, so each call does as little as one frame can.
                tower.ContinueBuilding(Time.frameCount + 100 + steps);
                DrawnChecks.AssertEachChunkDrawnOnce(tower, compared, $"Building, step {steps}");
            }
            Assert.Greater(steps, 1, "Spread over frames");
            Assert.IsFalse(tower.MergeNext(Time.frameCount + 99 + steps, float.MaxValue), "Not in the frame of the breaking work");
            MergeAll();
            Assert.AreEqual(10, tower.SectionsMergedNow);
            Assert.AreEqual(10, StandingDrawings());
            DrawnChecks.AssertEachChunkDrawnOnce(tower, compared, "Merged again");
        }

        /// <summary>The same hits and base cut with merging in every step and without: the same chunks, attachments and hit counters.</summary>
        [Test]
        public void TheSameHitsLeaveTheSameTowerWithAndWithoutMergedSections()
        {
            string[] Play(bool merge)
            {
                Respawn(77u);
                var saves = new List<string>();
                var compared = new HashSet<Mesh>();
                for (int i = 0; i < 12; i++)
                {
                    if (merge) MergeAll();
                    float turn = i < 6 ? 80f * i : 12f * i;   // around the tower, then along one side until it is too weak
                    float height = i < 6 ? 6f + 2f * i : 1.2f;
                    Quaternion around = Quaternion.Euler(0f, turn, 0f);
                    if (!tower.RaycastStanding(around * new Vector3(10f, 0f, 0f) + height * Vector3.up, around * Vector3.left, 100f, out RaycastHit hit)) continue;
                    Assert.IsTrue(DestructibleStructure.ApplyHit(log, hit.collider.GetComponent<ImpactTarget>(), 1f, 4, hit.point, around * Vector3.left, out _, out _));
                    if (merge) DrawnChecks.AssertEachChunkDrawnOnce(tower, compared, $"hit {i}");
                    tower.FinishBuilding();
                    saves.Add(spawner.TakeSnapshot(log).ToJson());
                }
                if (merge) Assert.Greater(tower.SectionMergesSoFar, 20);
                else Assert.AreEqual(0, tower.SectionMergesSoFar);
                return saves.ToArray();
            }
            string[] without = Play(false);
            Assert.Greater(without.Length, 6);
            CollectionAssert.AreEqual(without, Play(true));
        }

        [Test]
        public void WhenTheTopComesOffNoSectionStaysBehind()
        {
            MergeAll();
            Cut(60, out _);
            DrawnChecks.AssertEachChunkDrawnOnce(tower, new HashSet<Mesh>(), "After the cut");
            MergeAll();
            DrawnChecks.AssertEachChunkDrawnOnce(tower, new HashSet<Mesh>(), "Merged again");
            Assert.AreEqual(tower.SectionsMergedNow, SectionMeshes(), "No mesh left behind");

            Respawn(1u);
            Assert.AreEqual(0, SectionMeshes());
            Assert.AreEqual(0, tower.SectionsMergedNow);
            MergeAll();
            Assert.AreEqual(10, SectionMeshes());
            Respawn(1u);
            Assert.AreEqual(0, SectionMeshes());
            Assert.AreEqual(2, host.transform.childCount, "Tower and floor");
        }

        [Test]
        public void WarmUpAlsoPractisesMergingSections()
        {
            spawner.PractiseChecks(out _, out _);
            Assert.Greater(tower.SectionMergesSoFar, 0);
            Assert.AreEqual(0, tower.SectionsMergedNow);
            DrawnChecks.AssertEachChunkDrawnOnce(tower, new HashSet<Mesh>(), "After the practice");
        }
    }
}
