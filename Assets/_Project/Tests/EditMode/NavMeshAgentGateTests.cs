using NUnit.Framework;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class NavMeshAgentGateTests
    {
        [Test] public void WaitsWhileMeshMissing() => Assert.IsFalse(NavMeshAgentGate.ShouldEnable(false, 1f));
        [Test] public void EnablesWhenMeshFound() => Assert.IsTrue(NavMeshAgentGate.ShouldEnable(true, 0f));
        [Test] public void EnablesAfterTimeout() => Assert.IsTrue(NavMeshAgentGate.ShouldEnable(false, NavMeshAgentGate.TimeoutSeconds));
    }
}
