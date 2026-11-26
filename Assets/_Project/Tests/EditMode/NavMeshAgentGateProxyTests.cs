using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using Emberfront.Gameplay;

namespace Emberfront.Tests.EditMode
{
    /// <summary>
    /// Client views of networked units (UnitNetSync) must keep their NavMeshAgent off: the gate used to switch it back on
    /// for units trained mid-match, and UnitMovement then pinned them to the stale agent position.
    /// </summary>
    [TestFixture]
    public class NavMeshAgentGateProxyTests
    {
        GameObject _go;

        [TearDown] public void TearDown() { if (_go != null) Object.DestroyImmediate(_go); }

        [Test] public void ProxyNeverEnablesWithMesh() => Assert.IsFalse(NavMeshAgentGate.ShouldEnable(true, 0f, true));
        [Test] public void ProxyNeverEnablesAfterTimeout() => Assert.IsFalse(NavMeshAgentGate.ShouldEnable(false, NavMeshAgentGate.TimeoutSeconds + 1f, true));
        [Test] public void NonProxyKeepsOldRule()
        {
            Assert.IsTrue(NavMeshAgentGate.ShouldEnable(true, 0f, false));
            Assert.IsFalse(NavMeshAgentGate.ShouldEnable(false, 1f, false));
            Assert.IsTrue(NavMeshAgentGate.ShouldEnable(false, NavMeshAgentGate.TimeoutSeconds, false));
        }

        [Test]
        public void MarkNetworkProxy_FlagsTheGate()
        {
            _go = new GameObject("proxy", typeof(NavMeshAgent));
            var gate = _go.AddComponent<NavMeshAgentGate>();
            Assert.IsFalse(gate.IsNetworkProxy, "host/offline units are not proxies");
            NavMeshAgentGate.MarkNetworkProxy(_go);
            Assert.IsTrue(gate.IsNetworkProxy);
        }

        [Test]
        public void MarkNetworkProxy_NoGateOrNull_DoesNothing()
        {
            _go = new GameObject("plain");
            Assert.DoesNotThrow(() => NavMeshAgentGate.MarkNetworkProxy(_go));
            Assert.DoesNotThrow(() => NavMeshAgentGate.MarkNetworkProxy(null));
            Assert.IsFalse(_go.TryGetComponent<NavMeshAgentGate>(out _));
        }
    }
}
