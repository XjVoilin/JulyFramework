using July.TalentTree.UI;
using NUnit.Framework;
using UnityEngine;

namespace July.TalentTree.Tests
{
    [TestFixture]
    public sealed class TalentLayoutJsonTests
    {
        [Test]
        public void ToJsonAndFromJson_RoundTripsAllEntries()
        {
            var original = new TalentTreeLayoutData();
            original.SetPosition(1, new Vector2(0f, 0f));
            original.SetPosition(2, new Vector2(-140.5f, 220.25f));
            original.SetPosition(3, new Vector2(140.5f, 220.25f));

            string json = original.ToJson(prettyPrint: true);
            var parsed = TalentTreeLayoutData.FromJson(json);

            Assert.AreEqual(TalentTreeLayoutData.CurrentVersion, parsed.version);
            Assert.AreEqual(3, parsed.nodes.Count);
            Assert.IsTrue(parsed.TryGetPosition(2, out var p2));
            Assert.AreEqual(-140.5f, p2.x, 0.001f);
            Assert.AreEqual(220.25f, p2.y, 0.001f);
        }

        [Test]
        public void FromJson_EmptyOrMalformedInput_ReturnsSafeEmptyLayout()
        {
            var fromNull = TalentTreeLayoutData.FromJson(null);
            Assert.NotNull(fromNull);
            Assert.AreEqual(0, fromNull.nodes.Count);

            var fromEmpty = TalentTreeLayoutData.FromJson("   ");
            Assert.NotNull(fromEmpty);
            Assert.AreEqual(0, fromEmpty.nodes.Count);

            var fromGarbage = TalentTreeLayoutData.FromJson("not-json-at-all");
            Assert.NotNull(fromGarbage);
            Assert.AreEqual(0, fromGarbage.nodes.Count);

            var fromBroken = TalentTreeLayoutData.FromJson("{ \"version\": 1, \"nodes\": [ broken ");
            Assert.NotNull(fromBroken);
            Assert.AreEqual(0, fromBroken.nodes.Count);

            var fromNaN = TalentTreeLayoutData.FromJson("{ \"version\": 1, \"nodes\": [ { \"id\": 1, \"x\": NaN, \"y\": Infinity } ] }");
            Assert.NotNull(fromNaN);
            if (fromNaN.TryGetPosition(1, out var pos))
            {
                Assert.IsFalse(float.IsNaN(pos.x));
                Assert.IsFalse(float.IsInfinity(pos.y));
            }
        }
    }
}
