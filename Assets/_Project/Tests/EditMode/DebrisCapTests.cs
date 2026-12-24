using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unascended.Destruction;

namespace Unascended.Tests
{
    /// <summary>Checks the rule for which debris goes first (Step 5 slice 5b). Removing it is checked in FallingTests.</summary>
    public class DebrisCapTests
    {
        private static int[] Choose(int most, params (int number, float size)[] bodies)
        {
            var remove = new List<int> { 99 };   // left over from the last time
            DebrisCap.Choose(bodies.Select(b => new CapCandidate(b.number, b.size)).ToList(), most, remove);
            return remove.ToArray();
        }

        [Test]
        public void NothingGoesWhileAllFit()
        {
            Assert.IsEmpty(Choose(3));
            Assert.IsEmpty(Choose(3, (1, 1f), (2, 1f), (3, 0.1f)));
        }

        [Test]
        public void TheSmallestGoFirstAndTheBiggestLastWhateverTheirAge()
        {
            (int, float)[] all = { (1, 200f), (2, 0.5f), (3, 9f), (4, 0.1f), (5, 300f), (6, 1f) };
            CollectionAssert.AreEqual(new[] { 4, 2, 6, 3, 1, 5 }, Choose(0, all));
            CollectionAssert.AreEqual(new[] { 4, 2 }, Choose(4, all));
        }

        [Test]
        public void EqualSizesAlwaysGoInTheSameOrder()
        {
            CollectionAssert.AreEqual(new[] { 1, 2 }, Choose(1, (3, 1f), (1, 1f), (2, 1f)));
            CollectionAssert.AreEqual(new[] { 1, 2 }, Choose(1, (2, 1f), (3, 1f), (1, 1f)));
        }
    }
}
