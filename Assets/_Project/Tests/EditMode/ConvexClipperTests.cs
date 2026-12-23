using NUnit.Framework;
using Unascended.Destruction;
using Unity.Collections;
using Unity.Mathematics;

namespace Unascended.Tests
{
    /// <summary>Checks cutting a convex shape with a plane (Step 3 slice 3a), on a 1 m cube from 0 to 1.</summary>
    public class ConvexClipperTests
    {
        private ConvexShape cube;
        private ConvexShape result;
        private ConvexClipper clipper;
        private ConvexPieces pieces;

        [SetUp]
        public void SetUp()
        {
            cube = new ConvexShape(Allocator.Persistent);
            result = new ConvexShape(Allocator.Persistent);
            clipper = new ConvexClipper(Allocator.Persistent);
            pieces = new ConvexPieces(Allocator.Persistent);
            NativeArray<float3> box = PieceChecks.Box(0f, 1f);
            cube.SetFromSlab(box, 0);
            box.Dispose();
        }

        [TearDown]
        public void TearDown()
        {
            cube.Dispose();
            result.Dispose();
            clipper.Dispose();
            pieces.Dispose();
        }

        private bool Cut(double3 normal, double3 through)
        {
            normal = math.normalize(normal);
            return clipper.Clip(cube, normal, math.dot(normal, through), ref result);
        }

        /// <summary>Checks the result is a closed convex solid and returns its volume.</summary>
        private double CheckedVolume()
        {
            pieces.Clear();
            pieces.Add(result);
            Assert.IsNull(PieceChecks.Problem(pieces, 0));
            return PieceChecks.Volume(pieces, 0);
        }

        private int InteriorFaces()
        {
            int count = 0;
            foreach (ConvexFace f in result.Faces.AsArray()) if (f.Interior) count++;
            return count;
        }

        [Test]
        public void CubeFromSlabIsAClosedSolidWithNoInteriorFaces()
        {
            result.CopyFrom(cube);
            Assert.AreEqual(1.0, CheckedVolume(), 1e-9);
            Assert.AreEqual(6, result.Faces.Length);
            Assert.AreEqual(0, InteriorFaces());
        }

        [Test]
        public void CuttingInHalfKeepsTheRightHalfWithOneInteriorFace()
        {
            Assert.IsTrue(Cut(new double3(1, 0, 0), 0.5));
            Assert.AreEqual(0.5, CheckedVolume(), 1e-9);
            Assert.AreEqual(8, result.Corners.Length);
            Assert.AreEqual(6, result.Faces.Length);
            Assert.AreEqual(1, InteriorFaces());
            foreach (double3 c in result.Corners.AsArray()) Assert.LessOrEqual(c.x, 0.5 + 1e-9);
        }

        [Test]
        public void CuttingOffACornerLeavesATriangle()
        {
            Assert.IsTrue(Cut(1.0, new double3(1, 1, 0.5)));
            Assert.AreEqual(1.0 - 0.125 / 6.0, CheckedVolume(), 1e-7);
            Assert.AreEqual(10, result.Corners.Length);
            Assert.AreEqual(7, result.Faces.Length);
        }

        [Test]
        public void KeepingOnlyACornerLeavesAFourCorneredSolid()
        {
            Assert.IsTrue(Cut(-1.0, new double3(1, 1, 0.5)));
            Assert.AreEqual(0.125 / 6.0, CheckedVolume(), 1e-7);
            Assert.AreEqual(4, result.Corners.Length);
        }

        [Test]
        public void CutExactlyThroughEdgesMakesAWedge()
        {
            Assert.IsTrue(Cut(new double3(1, 1, 0), new double3(1, 0, 0)));
            Assert.AreEqual(0.5, CheckedVolume(), 1e-7);
            Assert.AreEqual(6, result.Corners.Length);
            Assert.AreEqual(5, result.Faces.Length);
        }

        [Test]
        public void CutExactlyThroughThreeCorners()
        {
            Assert.IsTrue(Cut(1.0, new double3(1, 1, 0)));
            Assert.AreEqual(5.0 / 6.0, CheckedVolume(), 1e-7);
            Assert.AreEqual(7, result.Corners.Length);
        }

        [Test]
        public void PlaneThatMissesOrOnlyTouchesChangesNothing()
        {
            foreach (double x in new[] { 1.0, 2.0 })
            {
                Assert.IsTrue(Cut(new double3(1, 0, 0), new double3(x, 0, 0)));
                Assert.AreEqual(1.0, CheckedVolume(), 1e-9);
                Assert.AreEqual(0, InteriorFaces(), "The outside surface stays outside");
            }
        }

        [Test]
        public void NothingLeftReturnsFalse()
        {
            foreach (double x in new[] { 0.0, -1.0 })
            {
                Assert.IsFalse(Cut(new double3(1, 0, 0), new double3(x, 0, 0)));
                Assert.AreEqual(0, result.Faces.Length);
            }
        }

        [Test]
        public void ThousandsOfRandomCutsStayClosedAndLoseNothing()
        {
            // Every other plane goes through three existing corners, the hardest case for rounding.
            var random = new HitRandom(7u);
            var rest = new ConvexShape(Allocator.Persistent);
            var other = new ConvexShape(Allocator.Persistent);
            int cuts = 0;
            try
            {
                for (int run = 0; run < 400; run++)
                {
                    rest.CopyFrom(cube);
                    double volume = 1.0;
                    for (int i = 0; i < 12 && volume > 1e-3; i++)
                    {
                        double3 a = Pick(ref random, rest, i), b = Pick(ref random, rest, i), c = Pick(ref random, rest, i);
                        double3 normal = math.cross(b - a, c - a);
                        if (math.length(normal) < 1e-3) continue;
                        normal = math.normalize(normal);
                        double offset = math.dot(normal, a);

                        double kept = clipper.Clip(rest, normal, offset, ref result) ? CheckedVolume() : 0.0;
                        other.CopyFrom(result);
                        double lost = clipper.Clip(rest, -normal, -offset, ref result) ? CheckedVolume() : 0.0;
                        Assert.AreEqual(volume, kept + lost, 1e-5, $"Run {run}, cut {i}");

                        rest.CopyFrom(kept > lost ? other : result);
                        volume = math.max(kept, lost);
                        cuts++;
                    }
                }
            }
            finally
            {
                rest.Dispose();
                other.Dispose();
            }
            Assert.Greater(cuts, 2000);
        }

        private static double3 Pick(ref HitRandom random, in ConvexShape shape, int cut)
        {
            if (cut % 2 == 1) return shape.Corners[(int)(random.NextDouble() * shape.Corners.Length)];
            return new double3(random.NextDouble(), random.NextDouble(), random.NextDouble());
        }
    }
}
