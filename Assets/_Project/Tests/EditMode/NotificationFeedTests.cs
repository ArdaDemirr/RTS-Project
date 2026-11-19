using Emberfront.Core;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class NotificationFeedTests
    {
        private GameObject _go;
        private NotificationFeedUI _feed;

        [SetUp]
        public void SetUp()
        {
            GameAuthority.LocalSlot = PlayerSlot.P1;
            _go = new GameObject("FeedTest");
            _feed = _go.AddComponent<NotificationFeedUI>();
            _feed.NowOverride = 10f;
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
        }

        [Test]
        public void Model_MergesRepeatsWithCount()
        {
            var m = new NotificationFeedModel();
            m.Post("unit:archer", "Okçu eğitildi.", Color.white, 1f);
            m.Post("unit:archer", "Okçu eğitildi.", Color.white, 2f);
            m.Post("unit:archer", "Okçu eğitildi.", Color.white, 3f);
            Assert.AreEqual(1, m.Entries.Count);
            Assert.AreEqual("Okçu eğitildi. (x3)", m.Entries[0].Display);
        }

        [Test]
        public void Model_DropWithin_DropsRepeat_ThenAllowsAfterWindow()
        {
            var m = new NotificationFeedModel();
            Assert.IsTrue(m.Post("popcap", "x", Color.red, 0f, 30f));
            Assert.IsFalse(m.Post("popcap", "x", Color.red, 10f, 30f));
            Assert.AreEqual(1, m.Entries[0].Count);
            Assert.IsTrue(m.Post("popcap", "x", Color.red, 31f, 30f));
        }

        [Test]
        public void Model_CapsVisibleLines_DropsOldest()
        {
            var m = new NotificationFeedModel();
            for (int i = 0; i < NotificationFeedModel.MaxVisible + 3; i++) m.Post("k" + i, "t" + i, Color.white, i);
            Assert.AreEqual(NotificationFeedModel.MaxVisible, m.Entries.Count);
            Assert.AreEqual("t3", m.Entries[0].Text);
        }

        [Test]
        public void Model_ExpiresAndFades()
        {
            var m = new NotificationFeedModel();
            m.Post("a", "a", Color.white, 0f);
            Assert.AreEqual(1f, NotificationFeedModel.Alpha(m.Entries[0], 1f), 0.001f);
            Assert.Less(NotificationFeedModel.Alpha(m.Entries[0], NotificationFeedModel.Lifetime - 0.5f), 1f);
            m.Tick(NotificationFeedModel.Lifetime + 0.1f);
            Assert.AreEqual(0, m.Entries.Count);
        }

        [Test]
        public void BuildingCompleted_PostsTurkishText()
        {
            _feed.OnBuildingCompleted("barracks", "Barracks");
            Assert.AreEqual("Kışla inşası tamamlandı.", _feed.Model.Entries[0].Display);
        }

        [Test]
        public void UnitsTrained_AreMerged()
        {
            _feed.OnUnitTrained("archer", "Archer");
            _feed.OnUnitTrained("archer", "Archer");
            Assert.AreEqual(1, _feed.Model.Entries.Count);
            Assert.AreEqual("Okçu eğitildi. (x2)", _feed.Model.Entries[0].Display);
        }

        [Test]
        public void PopCap_PostsOnceOnTransition_AndIgnoresOtherPlayer()
        {
            _feed.HandlePopulation(PlayerSlot.P2, 10, 10);
            Assert.AreEqual(0, _feed.Model.Entries.Count);
            _feed.HandlePopulation(PlayerSlot.P1, 9, 10);
            Assert.AreEqual(0, _feed.Model.Entries.Count);
            _feed.HandlePopulation(PlayerSlot.P1, 10, 10);
            _feed.HandlePopulation(PlayerSlot.P1, 10, 10);
            Assert.AreEqual(1, _feed.Model.Entries.Count);
            Assert.AreEqual("Daha fazla birim için Ev inşa edin!", _feed.Model.Entries[0].Display);
        }

        [Test]
        public void PopCap_AtHardCeiling_DoesNotNag()
        {
            _feed.HandlePopulation(PlayerSlot.P1, 50, 50);
            Assert.AreEqual(0, _feed.Model.Entries.Count);
        }

        [Test]
        public void Age_PostsOnlyOnIncrease()
        {
            _feed.HandleAge(PlayerSlot.P1, 1);
            Assert.AreEqual(0, _feed.Model.Entries.Count);
            _feed.HandleAge(PlayerSlot.P1, 2);
            _feed.HandleAge(PlayerSlot.P1, 2);
            Assert.AreEqual(1, _feed.Model.Entries.Count);
            StringAssert.Contains("2. Çağ", _feed.Model.Entries[0].Display);
        }

        [Test]
        public void ShortageText_ListsOnlyMissingResources()
        {
            string t = NotificationFeedUI.ShortageText("Okçu", new ResourceBag(25, 0, 45), new ResourceBag(100, 0, 20), false);
            StringAssert.Contains("Okçu üretmek için ek 25 ", t);
            StringAssert.Contains("Altın", t);
            StringAssert.DoesNotContain("Odun", t);
            Assert.IsNull(NotificationFeedUI.ShortageText("Ev", new ResourceBag(50, 0, 0), new ResourceBag(50, 0, 0), true));
            StringAssert.Contains("inşa etmek için", NotificationFeedUI.ShortageText("Ev", new ResourceBag(50, 0, 0), ResourceBag.Zero, true));
        }

        [Test]
        public void ShortageNotice_MergesPerDefinition()
        {
            _feed.NotifyShortage("archer", new ResourceBag(0, 50, 0), ResourceBag.Zero, false);
            _feed.NotifyShortage("archer", new ResourceBag(0, 50, 0), ResourceBag.Zero, false);
            Assert.AreEqual(1, _feed.Model.Entries.Count);
            Assert.AreEqual(2, _feed.Model.Entries[0].Count);
        }

        [Test]
        public void PartialTrainReject_ReportsShortfallOfOneUnit()
        {
            // 5 ordered, 3 accepted: 2 remain in the bank vs unit cost 3 food -> missing 1, not 5x or 2x the cost
            string t = NotificationFeedUI.ShortageText("Okçu", new ResourceBag(0, 3, 0), new ResourceBag(0, 2, 0), false);
            StringAssert.Contains("ek 1 ", t);
        }

        [Test]
        public void Layout_StaysBelowChat_AndLinesDoNotOverlap()
        {
            // ChatPanel occupies y in [+50, +350] around screen middle; the feed top must be below its bottom edge
            Assert.Less(NotificationFeedUI.FeedTopY, 50f);
            Assert.GreaterOrEqual(NotificationFeedUI.LinePosition(0).y - NotificationFeedUI.LinePosition(1).y,
                NotificationFeedUI.LineHeight);
            Assert.Greater(NotificationFeedUI.FeedHeight(NotificationFeedModel.MaxVisible), 0f);
        }

        [Test]
        public void McpTalkDuration_FollowsTextLength_Clamped()
        {
            Assert.AreEqual(1.6f, McpViewportUI.TalkDurationFor(""), 0.001f);
            Assert.Greater(McpViewportUI.TalkDurationFor(new string('a', 80)), McpViewportUI.TalkDurationFor("kısa"));
            Assert.AreEqual(7f, McpViewportUI.TalkDurationFor(new string('a', 500)), 0.001f);
        }
    }
}
