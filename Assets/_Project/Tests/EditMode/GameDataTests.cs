using NUnit.Framework;
using Emberfront.Core;
using Emberfront.Data;
using System.Collections.Generic;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class GameDataTests
    {
        [Test]
        public void GameDatabase_Spearman_HasCorrectStatsAndCosts()
        {
            var spearman = GameDatabase.Unit("spearman");
            Assert.IsNotNull(spearman);
            Assert.AreEqual("Spearman", spearman.name);
            Assert.AreEqual(60, spearman.CostBag.Food);
            Assert.AreEqual(20, spearman.CostBag.Gold);
            Assert.AreEqual(0, spearman.CostBag.Wood);
            Assert.AreEqual("barracks", spearman.trained_at);
        }

        [Test]
        public void GameDatabase_CombatMultiplier_SpearmanVersusCavalry_IsTwo()
        {
            float mult = GameDatabase.Multiplier("spearman", ArmorClass.Cavalry);
            Assert.AreEqual(2.0f, mult, 0.001f);
        }

        [Test]
        public void GameDatabase_TownCenter_HasDropoffAndAgeTwoResearch()
        {
            var tc = GameDatabase.Building("town_center");
            Assert.IsNotNull(tc);
            Assert.IsTrue(tc.starter);
            CollectionAssert.Contains(tc.dropoff, "wood");
            CollectionAssert.Contains(tc.dropoff, "food");
            CollectionAssert.Contains(tc.dropoff, "gold");
            CollectionAssert.Contains(tc.researches, "age_2");
        }

        [Test]
        public void GameDatabase_UnknownUnit_ThrowsKeyNotFoundException()
        {
            Assert.Throws<KeyNotFoundException>(() => GameDatabase.Unit("non_existent_unit_xyz"));
        }
    }
}
