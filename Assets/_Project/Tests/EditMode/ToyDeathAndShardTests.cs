using Emberfront.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class ToyDeathAndShardTests
    {
        [Test]
        public void BuildPlasticShards_BurstsRequestedCountInTeamColor()
        {
            var go = RTSVfxUtility.BuildPlasticShards(Vector3.zero, Color.red, 12);
            try
            {
                var ps = go.GetComponent<ParticleSystem>();
                Assert.AreEqual(12, (int)ps.emission.GetBurst(0).count.constant);
                Assert.AreEqual(Color.red, ps.main.startColor.colorMin);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void SpawnPlasticShards_CleansUpAfterItself()
        {
            RTSVfxUtility.SpawnPlasticShards(Vector3.zero, Color.blue, 5);
            Assert.IsNull(GameObject.Find("PlasticShards_VFX"));
        }

        [Test]
        public void PlayDeath_TopplesVisualToNinetyDegrees()
        {
            var root = new GameObject("ToyUnit");
            var visual = new GameObject("Visual");
            visual.transform.SetParent(root.transform, false);
            visual.AddComponent<Animator>();
            var anim = root.AddComponent<UnitAnimator>();
            try
            {
                anim.PlayDeath();
                Assert.IsTrue(anim.IsToppling);
                var driver = visual.GetComponent<ToyToppleDriver>();
                Assert.IsNotNull(driver);
                driver.Step(10f);
                Assert.IsTrue(driver.Finished);
                Assert.AreEqual(90f, Vector3.Angle(visual.transform.up, Vector3.up), 0.5f);
                Assert.AreEqual(Quaternion.identity, root.transform.rotation, "root must stay untouched (NetworkTransform owns it)");
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
