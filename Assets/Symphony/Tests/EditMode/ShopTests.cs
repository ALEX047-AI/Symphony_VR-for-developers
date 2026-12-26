using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SymphonyVR.Core;

namespace SymphonyVR.Tests
{
    public class ShopTests
    {
        private static SessionReport Report(int perfect, int miss, string rank = "B") =>
            new SessionReport { Perfect = perfect, Miss = miss, Accuracy = (double)perfect / (perfect + miss), Rank = rank };

        [Test]
        public void EveryKind_HasFreeItemAndUniqueIds()
        {
            foreach (string kind in Shop.Kinds)
            {
                List<Gear> items = Shop.Of(kind).ToList();
                Assert.IsTrue(items.Count >= 4 && items[0].Price == 0 && !items[0].Premium, kind);
                Assert.AreEqual(items.Count, items.Select(g => g.Id).Distinct().Count());
                Assert.IsTrue(items.Skip(1).All(g => g.Premium || g.Price > 0), kind);
            }
            Assert.IsTrue(Shop.Of("notes").Skip(1).All(g => g.Palette.Length == InstrumentIds.All.Count));
            Assert.IsTrue(Shop.Of("light").Skip(1).All(g => g.Palette.Length == 2));
        }

        [Test]
        public void Buying_TakesCoinsOnceAndEquips()
        {
            var w = new Wardrobe();
            Gear black = Shop.Find("sticks", "black"), steel = Shop.Find("drums", "steel");
            Assert.IsFalse(w.Equip(black));
            Assert.AreEqual(BuyResult.Done, w.Buy(black));
            Assert.AreEqual(BuyResult.AlreadyOwned, w.Buy(black));
            Assert.AreEqual(Shop.StartCoins - black.Price, w.Coins);
            Assert.AreEqual(BuyResult.NotEnough, w.Buy(steel));
            Assert.IsTrue(w.Equip(black));
            Assert.AreEqual("black", w.Equipped("sticks").Id);
        }

        [Test]
        public void PremiumItems_WorkOnlyWhilePremiumIsOn()
        {
            var w = new Wardrobe();
            Gear gold = Shop.Find("drums", "gold");
            Assert.AreEqual(BuyResult.NeedsPremium, w.Buy(gold));
            w.Premium = true;
            Assert.IsTrue(w.Equip(gold));
            Assert.AreEqual("gold", w.Equipped("drums").Id);
            w.Premium = false;
            Assert.AreEqual("violet", w.Equipped("drums").Id);
        }

        [Test]
        public void Reward_GrowsWithAccuracyAndIgnoresIdlePlay()
        {
            Assert.AreEqual(0, Wardrobe.Reward(Report(2, 200), false));
            Assert.AreEqual(0, Wardrobe.Reward(Report(5, 0, "S"), false));
            int half = Wardrobe.Reward(Report(100, 100), false), full = Wardrobe.Reward(Report(200, 0, "S"), false);
            Assert.IsTrue(half > 0 && full > half * 2, half + " и " + full);
            Assert.IsTrue(Wardrobe.Reward(Report(200, 0, "S"), true) > full);
            Assert.IsTrue(Wardrobe.Reward(Report(5000, 0, "S"), true) < 200);
        }

        [Test]
        public void Wardrobe_IsSavedWithProfileAndSurvivesDamage()
        {
            var p = new PlayerProfile();
            p.Wardrobe.Add(1000);
            p.Wardrobe.Buy(Shop.Find("drums", "steel"));
            p.Wardrobe.Equip(Shop.Find("drums", "steel"));
            PlayerProfile copy = PlayerProfile.Parse(p.Write());
            Assert.AreEqual(p.Wardrobe.Coins, copy.Wardrobe.Coins);
            Assert.AreEqual("steel", copy.Wardrobe.Equipped("drums").Id);
            Assert.AreEqual("bronze", copy.Wardrobe.Equipped("cymbals").Id);
            var broken = Wardrobe.Parse((Dictionary<string, object>)Json.Parse("{\"coins\":-5,\"owned\":[\"drums/none\",7],\"equipped\":{\"drums\":\"steel\",\"x\":\"y\"}}"));
            Assert.AreEqual(0, broken.Coins);
            Assert.AreEqual("violet", broken.Equipped("drums").Id);
        }

        [Test]
        public void Gear_ChangesSoundAndKeepsKitReachable()
        {
            foreach (Gear g in Shop.Of("drums").Concat(Shop.Of("cymbals")))
                foreach (string id in InstrumentIds.All.Where(i => InstrumentIds.IsCymbal(i) == (g.Kind == "cymbals")))
                {
                    float[] sound = SoundSynth.Drum(id, g);
                    Assert.IsTrue(sound.Length < SoundSynth.SampleRate * 3 && sound.All(v => v >= -1 && v <= 1) && sound.Any(v => v > 0.3f), g.Id + " " + id);
                }
            foreach (Gear g in Shop.Of("drums"))
            {
                List<StrikePad> pads = StageModel.Pads(drumSize: g.Size);
                Assert.IsTrue(pads.All(p => p.Radius >= 0.14), g.Id);
                Assert.IsTrue(StageModel.Kit(pads, g.Depth).Count > 50);
            }
        }
    }
}
