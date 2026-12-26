using System;
using System.Collections.Generic;
using System.Linq;
using SymphonyVR.Core;

namespace SymphonyVR.Runtime
{
    /// <summary>
    /// Магазин за игровые монеты и пробный премиум. Настоящих платежей в программе нет:
    /// проверочная покупка проходит все экраны, но деньги не списывает и данные карты не спрашивает.
    /// </summary>
    public sealed partial class SymphonyApp
    {
        private Gear tried;

        private string GearName(Gear gear) => Text["gear." + gear.Kind + "." + gear.Id];

        /// <summary>Примерка: предмет сразу виден на сцене и слышен, но ещё не куплен.</summary>
        private void Try(Gear gear)
        {
            tried = gear;
            Stage.Build(Profile, Hands.HeadsetActive, gear);
            bool shells = gear.Kind == "drums", cymbals = gear.Kind == "cymbals";
            Audio.SetGear(shells ? gear : Profile.Wardrobe.Equipped("drums"), cymbals ? gear : Profile.Wardrobe.Equipped("cymbals"));
            Hands.Build(View.transform, Stage.Pads, Stage.StickMaterial);
            if (!shells && !cymbals) return;
            foreach (string id in shells ? new[] { InstrumentIds.Tom } : new[] { InstrumentIds.Ride })
            {
                Audio.PlayDrum(id, Stage.Pads.First(p => p.Instrument == id).Center.ToUnity(), 0.8);
                Stage.Flash(id, 0.8);
            }
        }

        private void StopTrying()
        {
            if (tried == null) return;
            tried = null;
            ApplySettings();
        }

        private List<(string, string)> Purse => new List<(string, string)> { (Profile.Wardrobe.Coins.ToString(), Text["shop.coins"]), (Text[Profile.Wardrobe.Premium ? "shop.on" : "shop.off"], Text["shop.premium"]) };

        private void ShowShop()
        {
            ClearStage();
            StopTrying();
            goBack = ShowMain;
            List<MenuItem> items = Shop.Kinds.Select(kind => new MenuItem(() => Text["shop." + kind], () => ShowShelf(kind, null)) { Note = GearName(Profile.Wardrobe.Equipped(kind)) }).ToList();
            items.Add(Item("premium", ShowPremium));
            items.Add(Item("menu.back", ShowMain));
            Screen.ShowMenu(Text["menu.shop"], Text["shop.hint"], items, -1, Purse);
        }

        private string GearState(Gear gear)
        {
            Wardrobe w = Profile.Wardrobe;
            return w.Equipped(gear.Kind) == gear ? Text["shop.used"] : w.Owns(gear) ? Text["shop.owned"] : gear.Premium ? Text["shop.premium"] : Text.Format("shop.price", gear.Price);
        }

        private void ShowShelf(string kind, Gear chosen)
        {
            goBack = ShowShop;
            List<Gear> shelf = Shop.Of(kind).ToList();
            List<MenuItem> items = shelf.Select(gear => new MenuItem(() => GearName(gear), () => Take(gear)) { Note = GearState(gear), Focus = () => Try(gear) }).ToList();
            items.Add(Item("menu.back", ShowShop));
            Screen.ShowMenu(Text["shop." + kind], Text["shop." + kind + ".text"], items, shelf.IndexOf(chosen ?? Profile.Wardrobe.Equipped(kind)), Purse);
        }

        private void Take(Gear gear)
        {
            Wardrobe w = Profile.Wardrobe;
            if (w.Equip(gear)) { Save(); ShowShelf(gear.Kind, gear); return; }
            if (gear.Premium) { ShowPremium(); return; }
            Action back = () => ShowShelf(gear.Kind, gear);
            if (w.Coins < gear.Price) { ShowInfo("menu.shop", Text.Format("shop.few", GearName(gear), gear.Price, gear.Price - w.Coins), back); return; }
            Ask("shop.buy", Text.Format("shop.ask", GearName(gear), gear.Price, w.Coins - gear.Price), () =>
            {
                if (w.Buy(gear) == BuyResult.Done) w.Equip(gear);
                Save();
                back();
            }, back);
        }

        // ---------- Пробный премиум ----------

        private void ShowPremium()
        {
            goBack = ShowShop;
            bool on = Profile.Wardrobe.Premium;
            string gifts = string.Join("\n", Shop.Items.Where(g => g.Premium).Select(g => "• " + Text["shop." + g.Kind] + ": " + GearName(g)));
            Screen.ShowMenu(Text["premium"], Text.Format("premium.text", gifts), new List<MenuItem>
            {
                on ? Item("premium.stop", () => SetPremium(false)) : Item("premium.try", ShowCheckout),
                Item("menu.back", ShowShop)
            }, 0, Purse);
        }

        private void ShowCheckout()
        {
            goBack = ShowPremium;
            Screen.ShowMenu(Text["premium.checkout"], Text["premium.checkout.text"], new List<MenuItem> { Item("premium.confirm", () => SetPremium(true)), Item("no", ShowPremium) }, 0);
        }

        private void SetPremium(bool on)
        {
            Profile.Wardrobe.Premium = on;
            Save();
            ApplySettings();
            ShowInfo("premium", Text[on ? "premium.done" : "premium.stopped"], ShowShop);
        }
    }
}
