using Emberfront.Gameplay;
using NUnit.Framework;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class AnimalFogVisibilityTests
    {
        [Test]
        public void Animal_IsShown_OnlyInVisibleCell()
        {
            Assert.IsTrue(VisibilityService.IsAnimalShown(FogCell.Visible));
            Assert.IsFalse(VisibilityService.IsAnimalShown(FogCell.Explored));
            Assert.IsFalse(VisibilityService.IsAnimalShown(FogCell.Unexplored));
        }
    }
}
