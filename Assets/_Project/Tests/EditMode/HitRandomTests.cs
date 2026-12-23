using NUnit.Framework;
using Unascended.Destruction;

namespace Unascended.Tests
{
    /// <summary>
    /// Pins the random number stream made from a hit's seed (Step 3 slice 3a). The expected numbers
    /// were worked out outside Unity by a separate script. If one fails, undo the formula change.
    /// </summary>
    public class HitRandomTests
    {
        [TestCase(0u, 2462723854u, 1020716019u, 454327756u, 1275600319u)]
        [TestCase(1u, 1348811757u, 3428229867u, 2634278455u, 325254931u)]
        [TestCase(1667532479u, 3159833021u, 3511694744u, 940017996u, 4263275482u)]
        [TestCase(uint.MaxValue, 3689333187u, 1146870401u, 247175239u, 838936948u)]
        public void StreamIsExactlyThePinnedValues(uint seed, uint a, uint b, uint c, uint d)
        {
            var random = new HitRandom(seed);
            Assert.AreEqual(a, random.NextUInt());
            Assert.AreEqual(b, random.NextUInt());
            Assert.AreEqual(c, random.NextUInt());
            Assert.AreEqual(d, random.NextUInt());
        }

        [Test]
        public void DecimalsStayBelowOneAndAverageAHalf()
        {
            var random = new HitRandom(12345u);
            double sum = 0.0;
            for (int i = 0; i < 100000; i++)
            {
                double x = random.NextDouble();
                Assert.IsTrue(x >= 0.0 && x < 1.0, $"Number {i} is {x}");
                sum += x;
            }
            Assert.AreEqual(0.5, sum / 100000, 0.01);
        }
    }
}
