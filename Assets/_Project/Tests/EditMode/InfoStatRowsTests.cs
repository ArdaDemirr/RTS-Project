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
    }
}
