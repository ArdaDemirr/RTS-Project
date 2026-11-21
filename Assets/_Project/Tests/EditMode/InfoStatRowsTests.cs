using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class InfoStatRowsTests
    {
        [Test]
        public void StanceLabel_IsTurkish()
        {
            Assert.AreEqual("Saldırgan", InfoStatRows.StanceLabel(UnitStance.Aggressive));
            Assert.AreEqual("Pasif", InfoStatRows.StanceLabel(UnitStance.Passive));
        }

        [Test]
        public void AttackRow_ShowsDamageRangeInterval()
        {
            Assert.AreEqual("Saldırı: 9   |   Menzil: 9m   |   Aralık: 1.4s", InfoStatRows.AttackRow(9, 9f, 1.4f));
            Assert.AreEqual("Saldırı: 3   |   Menzil: 1.5m", InfoStatRows.AttackRow(3, 1.5f, 0f));
        }

        [Test]
        public void DefenceRow_OmitsVisionWhenZero()
        {
            Assert.AreEqual("Zırh: 1   |   Hız: 4.8   |   Görüş: 18m", InfoStatRows.DefenceRow(1, 4.8f, 18f));
            Assert.AreEqual("Zırh: 0   |   Hız: 4.5", InfoStatRows.DefenceRow(0, 4.5f, 0f));
        }

        [Test]
        public void CounterLine_BuildsStrongAndWeak_AndEmptyWhenNone()
        {
            string line = InfoStatRows.CounterLine(new[] { "cavalry" }, new[] { "archer" });
            StringAssert.Contains("Güçlü:", line);
            StringAssert.Contains("Süvari", line);
            StringAssert.Contains("Zayıf:", line);
            StringAssert.Contains("Okçu", line);
            Assert.AreEqual("", InfoStatRows.CounterLine(new string[0], null));
            StringAssert.DoesNotContain("Güçlü", InfoStatRows.CounterLine(null, new[] { "all combat units" }));
        }

        [Test]
        public void StateStanceRow_AppendsStance()
        {
            StringAssert.EndsWith("Yerini Koru</color>", InfoStatRows.StateStanceRow("Durum: X", UnitStance.StandGround));
        }

        [Test]
        public void BuildingRows()
        {
            Assert.AreEqual("Zırh: 5   |   Görüş: 40m", InfoStatRows.BuildingStatsRow(5, 40f));
            Assert.AreEqual("", InfoStatRows.BuildingProducesRow(new string[0]));
        }

        [Test]
        public void CostText_UsesGidaAndHudOrder()
        {
            var c = new Emberfront.Core.CostDef { wood = 20, food = 50, gold = 0, stone = 5 };
            Assert.AreEqual("50 Gıda, 20 Odun, 5 Taş", InfoStatRows.CostText(c));
            Assert.AreEqual("Ücretsiz", InfoStatRows.CostText(new Emberfront.Core.CostDef()));
        }

        [Test]
        public void UnitDetailLines_HaveClassPopCostAndDps()
        {
            var d = new Emberfront.Core.UnitDef { armor_class = "infantry", pop = 1, age = 1, train_time = 20f, damage = 12, attack_interval = 2f, hp = 100,
                cost = new Emberfront.Core.CostDef { food = 60, gold = 20 } };
            var lines = InfoStatRows.UnitDetailLines(d);
            StringAssert.Contains("Zırh Sınıfı: Piyade", lines[0]);
            StringAssert.Contains("Nüfus: 1", lines[0]);
            Assert.AreEqual("Maliyet: 60 Gıda, 20 Altın   |   Eğitim: 20s", lines[1]);
            StringAssert.Contains("Saniyede Hasar: 6", lines[2]);
        }

        [Test]
        public void BuildingDetailLines_ShowDropoffAndPop()
        {
            var d = new Emberfront.Core.BuildingDef { build_time = 40f, pop_bonus = 10, age = 1, size = new[] { 4, 4 },
                dropoff = new[] { "wood", "food" }, cost = new Emberfront.Core.CostDef { wood = 100 } };
            var lines = InfoStatRows.BuildingDetailLines(d);
            Assert.AreEqual("Maliyet: 100 Odun   |   İnşa: 40s", lines[0]);
            StringAssert.Contains("Nüfus: +10", lines[1]);
            Assert.AreEqual("Kaynak Teslimi: Odun, Gıda", lines[2]);
        }

        [Test]
        public void HudFrameArt_SpritesAreSlicedAndCached()
        {
            var wood = HudFrameArt.WoodFrame();
            Assert.IsNotNull(wood);
            Assert.Greater(wood.border.x, 0f);
            Assert.AreSame(wood, HudFrameArt.WoodFrame());
            Assert.Greater(HudFrameArt.SlotFrame().border.x, 0f);
            Assert.IsNotNull(HudFrameArt.BannerCloth());
            Assert.AreNotEqual(HudFrameArt.TeamColor(Emberfront.Core.PlayerSlot.P1), HudFrameArt.TeamColor(Emberfront.Core.PlayerSlot.P2));
        }
    }
}
