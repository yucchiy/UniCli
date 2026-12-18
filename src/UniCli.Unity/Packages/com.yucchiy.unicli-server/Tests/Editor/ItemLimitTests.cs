using NUnit.Framework;
using UniCli.Server.Editor.Handlers;

namespace UniCli.Server.Editor.Tests
{
    [TestFixture]
    public class ItemLimitTests
    {
        private static readonly int[] Items = { 1, 2, 3, 4, 5 };

        [Test]
        public void Take_FewerItemsThanMax_ReturnsAllWithoutTruncation()
        {
            var result = ItemLimit.Take(Items, 10, out var truncated);

            Assert.AreEqual(Items, result);
            Assert.IsFalse(truncated);
        }

        [Test]
        public void Take_ExactlyMax_ReturnsAllWithoutTruncation()
        {
            var result = ItemLimit.Take(Items, 5, out var truncated);

            Assert.AreEqual(Items, result);
            Assert.IsFalse(truncated);
        }

        [Test]
        public void Take_MoreItemsThanMax_ReturnsFirstItemsAndTruncates()
        {
            var result = ItemLimit.Take(Items, 2, out var truncated);

            Assert.AreEqual(new[] { 1, 2 }, result);
            Assert.IsTrue(truncated);
        }

        [Test]
        public void Take_Zero_ReturnsNothingAndTruncates()
        {
            var result = ItemLimit.Take(Items, 0, out var truncated);

            Assert.IsEmpty(result);
            Assert.IsTrue(truncated);
        }

        [Test]
        public void Take_Negative_ReturnsAll()
        {
            var result = ItemLimit.Take(Items, -1, out var truncated);

            Assert.AreEqual(Items, result);
            Assert.IsFalse(truncated);
        }

        [Test]
        public void Take_Empty_ReturnsEmptyWithoutTruncation()
        {
            var result = ItemLimit.Take(new int[0], 0, out var truncated);

            Assert.IsEmpty(result);
            Assert.IsFalse(truncated);
        }
    }
}
