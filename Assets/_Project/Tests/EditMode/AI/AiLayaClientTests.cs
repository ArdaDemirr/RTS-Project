using Emberfront.AI.Gateway;
using Newtonsoft.Json;
using NUnit.Framework;

namespace Emberfront.Tests.EditMode.AI
{
    /// <summary>POST /v1/laya response parsing and the Turkish head labels.</summary>
    public class AiLayaClientTests
    {
        const string Full = @"{
          ""heads"": {""production"": ""train_villager"", ""workers"": ""GATHER_WOOD"", ""army"": ""HOLD""},
          ""reasons"": {""production"": ""Az köylü var"", ""workers"": ""Odun az"", ""army"": ""Düşman yok""},
          ""confidence"": 0.82, ""novelty"": 0.1, ""confident"": true, ""ms"": 42.5,
          ""plan"": {""summary"": ""Laya"", ""confidence"": 0.8, ""actions"": [
              {""action_type"": ""TRAIN_UNIT"", ""unit_type"": ""villager"", ""count"": 1, ""reason"": ""x""}]},
          ""neighbors"": [""state A"", {""id"": 3}]
        }";

        [Test]
        public void FullResponse_ParsesHeadsReasonsAndNumbers()
        {
            var r = LayaResponse.Parse(Full);
            Assert.IsTrue(r.HasHeads);
            Assert.AreEqual("TRAIN_VILLAGER", r.Production);   // normalised to upper case
            Assert.AreEqual("GATHER_WOOD", r.Workers);
            Assert.AreEqual("HOLD", r.Army);
            Assert.AreEqual("Odun az", r.Reason(LayaHeads.Workers));
            Assert.AreEqual(0.82, r.Confidence, 1e-9);
            Assert.AreEqual(0.1, r.Novelty, 1e-9);
            Assert.AreEqual(42.5, r.Ms, 1e-9);
            Assert.IsTrue(r.Confident);
            Assert.AreEqual(2, r.Neighbors.Count);
            Assert.IsNotNull(r.RawPlanJson);
        }

        [Test]
        public void MissingFields_FallBackToDefaults()
        {
            var r = LayaResponse.Parse(@"{""heads"": {""army"": ""ATTACK""}, ""confidence"": 0.3}");
            Assert.IsTrue(r.HasHeads);
            Assert.AreEqual("NONE", r.Production);
            Assert.AreEqual("GATHER_FOOD", r.Workers);
            Assert.AreEqual("ATTACK", r.Army);
            Assert.IsFalse(r.Confident, "no confident flag: derived from confidence < 0.6");
            Assert.IsNull(r.Plan);
            Assert.IsFalse(r.HasActions);
            Assert.AreEqual(string.Empty, r.Reason(LayaHeads.Army));
        }

        [Test]
        public void NoHeads_IsReportedAsNotHavingHeads()
        {
            Assert.IsFalse(LayaResponse.Parse(@"{""confidence"": 0.9}").HasHeads);
            Assert.IsFalse(LayaResponse.Parse(@"{""heads"": ""oops""}").HasHeads);
        }

        [Test]
        public void NotJson_Throws()
        {
            Assert.Throws<JsonReaderException>(() => LayaResponse.Parse("not json"));
        }

        [Test]
        public void HeadLabels_AreTurkish()
        {
            Assert.AreEqual("Köylü üret", LayaHeads.Label("TRAIN_VILLAGER"));
            Assert.AreEqual("Okçu üret", LayaHeads.Label("train_archer"));
            Assert.AreEqual("Üssü savun", LayaHeads.Label("DEFEND_BASE"));
            Assert.AreEqual("Pozisyonu koru", LayaHeads.Label("HOLD"));
            Assert.AreEqual("SOMETHING_NEW", LayaHeads.Label("SOMETHING_NEW"), "unknown values pass through");
            Assert.AreEqual(string.Empty, LayaHeads.Label(null));
        }

        [Test]
        public void EveryHeadOption_HasATurkishLabel()
        {
            foreach (var head in new[] { LayaHeads.Production, LayaHeads.Workers, LayaHeads.Army })
                foreach (var o in LayaHeads.Options(head))
                    Assert.AreNotEqual(o, LayaHeads.Label(o), o + " has no label");
        }
    }
}
