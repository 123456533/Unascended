using System.Collections.Generic;
using NUnit.Framework;
using Unascended.Destruction;

namespace Unascended.Tests
{
    /// <summary>
    /// Pins the hit seed formula (Step 2 slice 4b). The expected numbers were worked out outside
    /// Unity by a separate script. If one of these fails, the formula changed: undo that change.
    /// </summary>
    public class HitSeedTests
    {
        [TestCase(12345u, 0, 1667532479u)]
        [TestCase(12345u, 1, 645339372u)]
        [TestCase(12345u, 2, 3209483079u)]
        [TestCase(12345u, 49, 1027011282u)]
        [TestCase(12345u, int.MaxValue, 3234629471u)]
        [TestCase(1u, 0, 804215951u)]
        [TestCase(uint.MaxValue, 7, 429889131u)]
        public void SeedIsExactlyThePinnedValue(uint saveSeed, int hitNumber, uint expected)
        {
            Assert.AreEqual(expected, HitSeed.For(saveSeed, hitNumber));
            Assert.AreEqual(expected, HitSeed.For(saveSeed, hitNumber), "Asking again gives the same seed");
        }

        [Test]
        public void MixMatchesItsPublishedValue()
        {
            Assert.AreEqual(0x514E28B7u, HitSeed.Mix(1u));
        }

        [Test]
        public void DifferentHitNumbersGiveDifferentSeeds()
        {
            var seen = new HashSet<uint>();
            for (int i = 0; i < 100000; i++)
                Assert.IsTrue(seen.Add(HitSeed.For(12345u, i)), $"Hit {i} repeats an earlier seed");
        }
    }
}
