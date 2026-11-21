using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Emberfront.Core;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class StaticGameplayEventTests
    {
        readonly List<GameObject> _gos = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _gos) if (go != null) Object.DestroyImmediate(go);
            _gos.Clear();
        }

        Selectable NewSelectable()
        {
            var go = new GameObject("Sel");
            _gos.Add(go);
            return go.AddComponent<Selectable>();
        }

        [Test]
        public void SelectionChanged_FiresOnSelectDeselectAndClear_NotOnNoOps()
        {
            var mgoGo = new GameObject("SelMgr");
            _gos.Add(mgoGo);
            var mgr = mgoGo.AddComponent<SelectionManager>();
            var a = NewSelectable();
            int n = 0;
            void H() => n++;
            SelectionManager.SelectionChanged += H;
            try
            {
                mgr.SelectUnit(a);
                Assert.AreEqual(1, n);
                mgr.SelectUnit(a);            // already selected: no change
                Assert.AreEqual(1, n);
                mgr.DeselectUnit(a);
                Assert.AreEqual(2, n);
                mgr.DeselectAll();            // already empty: no change
                Assert.AreEqual(2, n);
                mgr.SelectUnit(a);
                mgr.DeselectAll();
                Assert.AreEqual(4, n);
            }
            finally { SelectionManager.SelectionChanged -= H; }
        }

        [Test]
        public void AnyConstructionCompleted_FiresAlongsideInstanceEvent()
        {
            var go = new GameObject("House");
            _gos.Add(go);
            go.AddComponent<BoxCollider>();
            var b = go.AddComponent<Building>();
            b.Initialize("house", "House", 250, new Vector2Int(2, 2));
            var site = b.StartConstruction(15f);

            ConstructionSite got = null;
            void H(ConstructionSite s) => got = s;
            ConstructionSite.AnyConstructionCompleted += H;
            try { site.Complete(); }
            finally { ConstructionSite.AnyConstructionCompleted -= H; }
            Assert.AreSame(site, got);
        }

        [Test]
        public void ClientUnitAppeared_RaisesAnyUnitProduced_AfterBaseline_NotAnimalsOrAtStart()
        {
            var go = new GameObject("U");
            _gos.Add(go);
            go.AddComponent<Selectable>();
            var u = go.AddComponent<Unit>();
            u.Initialize("swordsman", "Swordsman", UnitRole.Melee, 100, 10, 4f, PlayerSlot.P1);

            int n = 0; Unit got = null; Building prod = null;
            void H(Building b, Unit x) { n++; got = x; prod = b; }
            ProductionQueue.AnyUnitProduced += H;
            try
            {
                ProductionQueue.ReportClientUnitAppeared(u, 1f);                       // initial roster: ignored
                Assert.AreEqual(0, n);
                ProductionQueue.ReportClientUnitAppeared(u, ProductionQueue.ClientBaselineSeconds + 1f);
                Assert.AreEqual(1, n);
                Assert.AreSame(u, got);
                Assert.IsNull(prod, "producer is unknown on a client");
            }
            finally { ProductionQueue.AnyUnitProduced -= H; }
        }
    }
}
