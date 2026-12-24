using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;

namespace Unascended.Tests
{
    /// <summary>Checks the rule for which debris goes first (Step 5 slice 5b). Removing it is checked in FallingTests.</summary>
    public class DebrisCapTests
    {
        private static int[] Choose(int most, params CapCandidate[] candidates)
        {
            var remove = new List<int> { 99 };   // left over from the last time
            DebrisCap.Choose(candidates.ToList(), most, 8.0, remove);
            return remove.ToArray();
        }

        private static CapCandidate Old(int number, double volume) => new CapCandidate(number, volume, false);
        private static CapCandidate New(int number, double volume) => new CapCandidate(number, volume, true);

        [Test]
        public void NothingGoesWhileAllFit()
        {
            Assert.IsEmpty(Choose(3));
            Assert.IsEmpty(Choose(3, Old(1, 1.0), Old(2, 1.0), New(3, 0.1)));
        }

        [Test]
        public void TheOldestGoFirstWhateverTheirSizeOrOrder()
        {
            CollectionAssert.AreEqual(new[] { 2, 4 }, Choose(3, Old(9, 0.1), New(12, 0.01), Old(4, 5.0), Old(7, 0.2), Old(2, 7.9)));
        }

        [Test]
        public void BigBodiesGoLast()
        {
            CapCandidate[] all = { Old(1, 8.0), Old(2, 200.0), Old(3, 0.5), New(4, 0.5), New(5, 9.0), Old(6, 1.0) };
            CollectionAssert.AreEqual(new[] { 3, 6, 4, 1, 2, 5 }, Choose(0, all));
            CollectionAssert.AreEqual(new[] { 3, 6 }, Choose(4, all));
        }

        [Test]
        public void WhenOneBreakMakesTooManyTheSmallestNewPiecesGo()
        {
            CollectionAssert.AreEqual(new[] { 1, 5, 2, 4 }, Choose(2, Old(1, 1.0), New(2, 0.3), New(3, 0.5), New(4, 0.3), New(5, 0.1), New(6, 0.4)));
        }
    }
}
