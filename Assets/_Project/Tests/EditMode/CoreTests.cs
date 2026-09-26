using NUnit.Framework;
using Emberfront.Core;
using UnityEngine;
using EntityId = Emberfront.Core.EntityId;

namespace Emberfront.Tests.EditMode
{
    [TestFixture]
    public class CoreTests
    {
        [Test]
        public void ResourceBag_Covers_ReturnsCorrectResult()
        {
            var stock = new ResourceBag(100, 200, 50);
            var affordable = new ResourceBag(60, 150, 50);
            var expensive = new ResourceBag(110, 50, 10);

            Assert.IsTrue(stock.Covers(affordable));
            Assert.IsFalse(stock.Covers(expensive));
        }

        [Test]
        public void ResourceBag_Operators_AddSubtractMultiplyCorrectly()
        {
            var a = new ResourceBag(50, 100, 20);
            var b = new ResourceBag(30, 40, 10);

            var sum = a + b;
            Assert.AreEqual(80, sum.Wood);
            Assert.AreEqual(140, sum.Food);
            Assert.AreEqual(30, sum.Gold);

            var diff = a - b;
            Assert.AreEqual(20, diff.Wood);
            Assert.AreEqual(60, diff.Food);
            Assert.AreEqual(10, diff.Gold);

            var scaled = b * 3;
            Assert.AreEqual(90, scaled.Wood);
            Assert.AreEqual(120, scaled.Food);
            Assert.AreEqual(30, scaled.Gold);
        }

        [Test]
        public void CommandCodec_MoveCommand_RoundTripSerialization()
        {
            var original = new MoveCommand
            {
                Issuer = PlayerSlot.P1,
                ClientSeq = 42,
                Units = new[] { new EntityId(101), new EntityId(102) },
                Target = new Vector3(15.5f, 0f, 25.3f),
                Queue = true
            };

            byte[] bytes = CommandCodec.Encode(original);
            var decoded = CommandCodec.Decode(bytes) as MoveCommand;

            Assert.IsNotNull(decoded);
            Assert.AreEqual(PlayerSlot.P1, decoded.Issuer);
            Assert.AreEqual(42, decoded.ClientSeq);
            Assert.AreEqual(2, decoded.Units.Length);
            Assert.AreEqual(101, decoded.Units[0].Value);
            Assert.AreEqual(102, decoded.Units[1].Value);
            Assert.AreEqual(15.5f, decoded.Target.x, 0.001f);
            Assert.AreEqual(25.3f, decoded.Target.z, 0.001f);
            Assert.IsTrue(decoded.Queue);
        }

        [Test]
        public void CommandCodec_TrainCommand_RoundTripSerialization()
        {
            var original = new TrainCommand
            {
                Issuer = PlayerSlot.P2,
                ClientSeq = 10,
                Building = new EntityId(5),
                UnitDefId = "spearman",
                Count = 4
            };

            byte[] bytes = CommandCodec.Encode(original);
            var decoded = CommandCodec.Decode(bytes) as TrainCommand;

            Assert.IsNotNull(decoded);
            Assert.AreEqual(PlayerSlot.P2, decoded.Issuer);
            Assert.AreEqual(5, decoded.Building.Value);
            Assert.AreEqual("spearman", decoded.UnitDefId);
            Assert.AreEqual(4, decoded.Count);
        }

        [Test]
        public void CommandCodec_BuildCommand_RoundTripSerialization()
        {
            var original = new BuildCommand
            {
                Issuer = PlayerSlot.P1,
                ClientSeq = 7,
                Workers = new[] { new EntityId(1), new EntityId(2) },
                BuildingDefId = "barracks",
                Position = new Vector3(30f, 0f, 40f),
                Yaw = 90f
            };

            byte[] bytes = CommandCodec.Encode(original);
            var decoded = CommandCodec.Decode(bytes) as BuildCommand;

            Assert.IsNotNull(decoded);
            Assert.AreEqual(2, decoded.Workers.Length);
            Assert.AreEqual("barracks", decoded.BuildingDefId);
            Assert.AreEqual(30f, decoded.Position.x, 0.001f);
            Assert.AreEqual(90f, decoded.Yaw, 0.001f);
        }
    }
}
