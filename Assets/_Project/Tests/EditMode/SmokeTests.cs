using NUnit.Framework;

namespace Unascended.Tests
{
    /// <summary>
    /// Proves the test pipeline works: Unity compiles this assembly, finds the test and reports it.
    /// </summary>
    public class SmokeTests
    {
        [Test]
        public void TestPipelineRuns()
        {
            Assert.AreEqual(4, 2 + 2);
        }
    }
}
