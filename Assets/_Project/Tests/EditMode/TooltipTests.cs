using System.Collections.Generic;
using Emberfront.Core;
using Emberfront.UI.TacticalHUD;
using NUnit.Framework;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class TooltipTests
    {
        sealed class StubPlayer : IPlayerStateView
        {
            public PlayerSlot Slot => PlayerSlot.P1;
            public ResourceBag Resources { get; set; }
            public int Population => 0;
            public int PopCap => 50;
            public int Age { get; set; } = 1;
            public HashSet<string> Built = new HashSet<string>();
            public bool HasTech(string techId) => false;
            public bool HasRequiredBuilding(string id) => Built.Contains(id);
            public IReadOnlyList<IEntityView> Buildings => null;
            public IReadOnlyList<IEntityView> Units => null;
        }

        static BuildingDef Barracks() => new BuildingDef
        {
            id = "barracks", name = "Barracks", cost = new CostDef { wood = 200, food = 50 }, hp = 800, build_time = 40f,
            requires = new[] { "house" }, age = 2, description = "Trains infantry."
        };

        [Test]
        public void CostLine_ColorsMissingResourcesRed()
        {
            string line = TooltipText.CostLine(new ResourceBag(200, 100, 0, 0), new ResourceBag(250, 40, 0, 0));
            StringAssert.Contains(TooltipText.RedHex + ">100 Gıda", line);
            StringAssert.Contains(TooltipText.WhiteHex + ">200 Odun", line);
            StringAssert.DoesNotContain("Altın", line);
        }

        [Test]
        public void CostLine_FreeWhenNoCost()
        {
            Assert.AreEqual("Ücretsiz", TooltipText.CostLine(ResourceBag.Zero, ResourceBag.Zero));
        }

        [Test]
        public void Building_ShowsTimeDescriptionHotkeyAndMissingPrereqInRed()
        {
            var p = new StubPlayer { Resources = new ResourceBag(500, 500, 0, 0), Age = 1 };
            var m = TooltipText.ForBuilding(Barracks(), "Kışla", "Q", p, new ResourceBag(200, 50, 0, 0));
            string t = TooltipText.Build(m);
            StringAssert.Contains("Kışla", t);
            StringAssert.Contains("[Q]", t);
            StringAssert.Contains("Süre: 40 sn", t);
            StringAssert.Contains("piyadeleri eğitir", t);
            StringAssert.Contains(TooltipText.RedHex + ">Gerekli: Çağ II", t);
            StringAssert.Contains(TooltipText.RedHex + ">Gerekli: Ev", t);
            Assert.IsFalse(m.AllRequirementsMet);
        }

        [Test]
        public void Building_MetRequirementsAreGreenAndComplete()
        {
            var p = new StubPlayer { Resources = new ResourceBag(500, 500, 0, 0), Age = 2 };
            p.Built.Add("house");
            var m = TooltipText.ForBuilding(Barracks(), "Kışla", "Q", p, new ResourceBag(200, 50, 0, 0));
            Assert.IsTrue(m.AllRequirementsMet);
            StringAssert.Contains(TooltipText.GreenHex + ">Gerekli: Ev", TooltipText.Build(m));
        }

        [Test]
        public void Unit_ShowsStats()
        {
            var u = new UnitDef { id = "archer", cost = new CostDef { wood = 25, gold = 45 }, hp = 60, damage = 6, range = 7f, speed = 3.5f, train_time = 20f, age = 1 };
            var m = TooltipText.ForUnit(u, "Okçu", "W", new StubPlayer { Resources = ResourceBag.Zero });
            string t = TooltipText.Build(m);
            StringAssert.Contains("Can 60", t);
            StringAssert.Contains("Saldırı 6", t);
            StringAssert.Contains("Menzil 7", t);
            StringAssert.Contains("Hız 3.5", t);
            StringAssert.Contains("Süre: 20 sn", t);
            Assert.IsTrue(m.AllRequirementsMet);
        }

        [Test]
        public void MissingText_ListsOnlyMissing()
        {
            var reqs = new List<TooltipReq> { new TooltipReq("Gerekli: Ev", true), new TooltipReq("Gerekli: Çağ II", false) };
            Assert.AreEqual("Kışla için gerekli: Çağ II.", TooltipText.MissingText("Kışla", reqs));
            Assert.IsNull(TooltipText.MissingText("Kışla", new List<TooltipReq> { new TooltipReq("Gerekli: Ev", true) }));
        }

        [Test]
        public void PreCheck_Decisions()
        {
            var have = new ResourceBag(100, 100, 0, 0);
            Assert.AreEqual(PreCheckResult.Ok, ActionPreCheck.Evaluate(have, new ResourceBag(100, 0, 0, 0), true));
            Assert.AreEqual(PreCheckResult.Insufficient, ActionPreCheck.Evaluate(have, new ResourceBag(101, 0, 0, 0), true));
            Assert.AreEqual(PreCheckResult.MissingPrereq, ActionPreCheck.Evaluate(have, new ResourceBag(1, 0, 0, 0), false));
            Assert.AreEqual(PreCheckResult.MissingPrereq, ActionPreCheck.Evaluate(have, new ResourceBag(999, 0, 0, 0), false));
        }

        [Test]
        public void Place_ClampsAndFlipsBelowWhenNoRoomAbove()
        {
            var canvas = new UnityEngine.Rect(-500, -300, 1000, 600);
            var above = TooltipUI.Place(new UnityEngine.Vector2(0, -200), new UnityEngine.Vector2(0, -250), new UnityEngine.Vector2(320, 100), canvas);
            Assert.AreEqual(-194f, above.y, 0.01f);
            var flipped = TooltipUI.Place(new UnityEngine.Vector2(480, 280), new UnityEngine.Vector2(480, 240), new UnityEngine.Vector2(320, 100), canvas);
            Assert.AreEqual(340f, flipped.x, 0.01f);
            Assert.Less(flipped.y, 240f);
        }
    }
}
