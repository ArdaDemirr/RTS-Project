using Emberfront.AI.Validation;
using NUnit.Framework;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    /// <summary>AI BUILD placement only accepts footprints fully on explored ground; "center" means the own base.</summary>
    public class AiPlacementFogTests
    {
        [Test]
        public void Footprint_FullyExplored_Passes()
        {
            Assert.IsTrue(AiPlacementSearch.FootprintExplored(new Vector3(10, 0, 10), new Vector2(6, 6), Quaternion.identity, p => true));
        }

        [Test]
        public void Footprint_OneUnexploredCorner_Fails()
        {
            // explored only for x < 12: the +x edge of a 6 m building at x=10 reaches 13
            Assert.IsFalse(AiPlacementSearch.FootprintExplored(new Vector3(10, 0, 10), new Vector2(6, 6), Quaternion.identity, p => p.x < 12f));
        }

        [Test]
        public void Footprint_FullyUnexplored_Fails()
        {
            Assert.IsFalse(AiPlacementSearch.FootprintExplored(Vector3.zero, new Vector2(4, 4), Quaternion.identity, p => false));
        }

        [Test]
        public void CenterZone_IsBaseZone()
        {
            Assert.IsTrue(AiPlacementSearch.IsBaseZone("center"));
            Assert.IsTrue(AiPlacementSearch.IsBaseZone(null));
            Assert.IsFalse(AiPlacementSearch.IsBaseZone("north"));
        }
    }
}
