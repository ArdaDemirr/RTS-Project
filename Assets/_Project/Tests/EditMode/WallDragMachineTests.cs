using Emberfront.Gameplay;
using NUnit.Framework;

namespace Emberfront.Tests.EditMode
{
    /// <summary>TASKS 5.1: a cancel during a wall drag must never place anything on the following mouse-up.</summary>
    public class WallDragMachineTests
    {
        static WallDragEvent Step(ref WallDragPhase p, bool pressed, bool held, bool cancel)
        {
            var ev = WallDragMachine.Step(p, pressed, held, cancel, out var next);
            p = next;
            return ev;
        }

        [Test]
        public void PressDragRelease_Commits()
        {
            var p = WallDragPhase.Idle;
            Assert.AreEqual(WallDragEvent.Begin, Step(ref p, true, true, false));
            Assert.AreEqual(WallDragEvent.Update, Step(ref p, false, true, false));
            Assert.AreEqual(WallDragEvent.Commit, Step(ref p, false, false, false));
            Assert.AreEqual(WallDragPhase.Idle, p);
        }

        [Test]
        public void CancelWhileHeld_DropsLine_ReleaseDoesNothing()
        {
            var p = WallDragPhase.Idle;
            Step(ref p, true, true, false);
            Assert.AreEqual(WallDragEvent.CancelDrag, Step(ref p, false, true, true));
            Assert.AreEqual(WallDragPhase.CancelledHeld, p);
            Assert.AreEqual(WallDragEvent.None, Step(ref p, false, true, false));
            Assert.AreEqual(WallDragEvent.None, Step(ref p, false, false, false));   // mouse-up: no commit
            Assert.AreEqual(WallDragPhase.Idle, p);
        }

        [Test]
        public void CancelAndReleaseSameFrame_NoCommit()
        {
            var p = WallDragPhase.Dragging;
            Assert.AreEqual(WallDragEvent.CancelDrag, Step(ref p, false, false, true));
            Assert.AreEqual(WallDragPhase.Idle, p);
        }

        [Test]
        public void HeldButtonAfterCancel_DoesNotRestartDrag()
        {
            var p = WallDragPhase.CancelledHeld;
            Assert.AreEqual(WallDragEvent.None, Step(ref p, true, true, false));
            Assert.AreEqual(WallDragPhase.CancelledHeld, p);
        }

        [Test]
        public void CancelWhenIdle_CancelsPlacement()
        {
            var p = WallDragPhase.Idle;
            Assert.AreEqual(WallDragEvent.CancelPlacement, Step(ref p, false, false, true));
        }
    }
}
