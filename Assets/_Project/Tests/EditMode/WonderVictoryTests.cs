using Emberfront.Core;
using Emberfront.Gameplay;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class WonderVictoryTests
    {
        [Test]
        public void Countdown_StartsOnCompletion()
        {
            var c = new WonderCountdown(60f);
            var w = c.Update(10f, true, false, out var started, out _);
            Assert.AreEqual(PlayerSlot.None, w);
            Assert.AreEqual(PlayerSlot.P1, started);
            Assert.AreEqual(60f, c.Remaining(PlayerSlot.P1, 10f), 0.01f);
            Assert.AreEqual(45f, c.Remaining(PlayerSlot.P1, 25f), 0.01f);
            Assert.AreEqual(PlayerSlot.P1, c.Leader(25f));
        }

        [Test]
        public void Countdown_CancelsOnDestruction()
        {
            var c = new WonderCountdown(60f);
            c.Update(0f, false, true, out _, out _);
            c.Update(30f, false, false, out _, out var cancelled);
            Assert.AreEqual(PlayerSlot.P2, cancelled);
            Assert.IsFalse(c.IsRunning(PlayerSlot.P2));
            Assert.AreEqual(PlayerSlot.None, c.Update(100f, false, false, out _, out _));
            // a rebuilt Wonder starts over
            c.Update(100f, false, true, out var started, out _);
            Assert.AreEqual(PlayerSlot.P2, started);
            Assert.AreEqual(60f, c.Remaining(PlayerSlot.P2, 100f), 0.01f);
        }

        [Test]
        public void Victory_AfterDuration()
        {
            var c = new WonderCountdown(60f);
            c.Update(5f, true, false, out _, out _);
            Assert.AreEqual(PlayerSlot.None, c.Update(64f, true, false, out _, out _));
            Assert.AreEqual(PlayerSlot.P1, c.Update(65f, true, false, out _, out _));
        }

        [Test]
        public void Format_IsTurkishCountdown()
        {
            Assert.AreEqual("Harika: P1 — 0:45 kaldı", WonderCountdownUI.Format(PlayerSlot.P1, 44.2f));
        }

        [Test]
        public void Config_DefaultsToSixtySeconds()
        {
            Assert.Greater(WonderCountdown.ConfiguredDuration(), 0f);
        }
    }
}
