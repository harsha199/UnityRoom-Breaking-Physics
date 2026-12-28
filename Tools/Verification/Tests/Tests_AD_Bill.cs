using System.IO;
using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;

/// <summary>The damage bill (Part 3a, Task 5.1).</summary>
static class AD_Bill
{
    static string Data(params string[] parts) => Path.Combine(new[] { FakeProject.KitRoot, "Assets", "_Project", "Data" }.Concat(parts).ToArray());
    static BillTracker Tracker => Sim.FindAll<BillTracker>().Single();
    static BillHud Hud => Sim.FindAll<BillHud>().Single();

    static ImpactInfo Blow() => new ImpactInfo { point = Vector3.zero, normal = Vector3.up, damageImpulse = 900f, peakFactor = 1f, source = ImpactSource.Tool };

    static Breakable Item(string id) => Sim.FindAll<Breakable>().First(b => b.itemId == id && b.gameObject.activeInHierarchy && !b.IsBroken);

    [Test]
    static void AD01_EveryBreakableItemInTheLayout_HasAPrice()
    {
        PriceList prices = PriceList.Parse(File.ReadAllText(Data("Worlds", "prices.json")));
        string layout = File.ReadAllText(Data("Rooms", "NeonRoom.layout.json"));
        foreach (string id in System.Text.RegularExpressions.Regex.Matches(layout, "\"item\":\\s*\"([^\"]+)\"").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).Distinct())
            T.Check(prices.PriceOf(id) > 0f, "the layout item '" + id + "' has a price");
        Room.Build();
        T.Check(Sim.FindAll<Breakable>().Count > 50, "the room has its breakables");
        foreach (Breakable b in Sim.FindAll<Breakable>())
            T.Check(prices.PriceOf(b.itemId) > 0f, b.name + " knows its item and has a price (" + b.itemId + ")");
        T.Check(PriceList.Parse("{bad").Count == 0 && PriceList.Parse("").Count == 0 && PriceList.Parse("{\"prices\":[{\"id\":\"x\",\"price\":-5}]}").PriceOf("x") == 0f, "a damaged file or a negative price is no crash and no credit");
        T.Check(Sim.Errors.Count == 0, "nothing logged as an error");
    }

    [Test]
    static void AD02_ABreakingItem_AddsItsPriceOnce_NotPerPiece()
    {
        Room.Build();
        BillTracker bill = Tracker;
        T.Near(bill.Total, 0f, 1e-6f, "the bill starts at zero");
        Breakable glass = Item("wine_glass");
        float price = bill.Prices.PriceOf("wine_glass");
        glass.Break(Blow());
        T.Near(bill.Total, price, 1e-4f, "a broken glass adds its price: " + bill.Total);
        glass.Break(Blow());
        Sim.Run(0.5f, 1f / 60f);
        T.Near(bill.Total, price, 1e-4f, "its shards breaking, or a second blow, add nothing");
        Breakable plate = Item("dinner_plate");
        plate.Break(Blow());
        T.Near(bill.Total, price + bill.Prices.PriceOf("dinner_plate"), 1e-4f, "the next item adds its own price");

        // a cut counts as broken, once
        Breakable melon = Item("watermelon");
        float before = bill.Total;
        var cut = new CutRequest { point = melon.transform.position, planeNormal = Vector3.right, bladeVelocity = Vector3.down * 25f, effectiveMass = 0.5f, swingId = 3 };
        bool did = melon.Cut(cut, out CutResult res) && res.cut;
        T.Check(did, "the melon is cut");
        T.Near(bill.Total, before + bill.Prices.PriceOf("watermelon"), 1e-4f, "a cut melon adds its price once: " + (bill.Total - before));
    }

    [Test]
    static void AD03_TheBillCanBeHidden_AndTheTotalKeepsRunning()
    {
        Room.Build();
        BillTracker bill = Tracker;
        BillHud hud = Hud;
        Sim.Step();
        T.Check(hud.root.activeSelf && hud.number.Value == 0, "shown by default: " + hud.number.Value);
        GameSettings.ShowBill = false;
        Sim.Step();
        T.Check(!hud.root.activeSelf, "Show damage bill off hides it");
        Item("dinner_plate").Break(Blow());
        Sim.Run(1f, 1f / 60f);
        float price = bill.Prices.PriceOf("dinner_plate");
        T.Near(bill.Total, price, 1e-4f, "the total keeps running while hidden");
        GameSettings.ShowBill = true;
        Sim.Step();
        Time.timeScale = 0f;
        Sim.Run(1.5f, 1f / 60f); // the count-up runs on unscaled time
        Time.timeScale = 1f;
        T.Check(hud.root.activeSelf && hud.number.Value == Mathf.RoundToInt(price), "turned back on it shows the total: " + hud.number.Value);
    }

    [Test]
    static void AD04_ResetRoom_ClearsTheBill()
    {
        Room.Build();
        BillTracker bill = Tracker;
        Item("dinner_plate").Break(Blow());
        Sim.Run(1.5f, 1f / 60f);
        T.Check(bill.Total > 0f && Hud.number.Value != 0, "something is on the bill");
        RoomReset.Run();
        Sim.Step();
        T.Near(bill.Total, 0f, 1e-6f, "Reset room clears the total");
        T.Check(Hud.number.Value == 0, "and the number: " + Hud.number.Value);
        Item("dinner_plate").Break(Blow());
        T.Check(bill.Total > 0f, "an item broken again after the reset counts again");
    }

    [Test]
    static void AD06_EveryWoodenRoomThing_HasAPrice()
    {
        PriceList prices = PriceList.Parse(File.ReadAllText(Data("Worlds", "prices.json")));
        string layout = File.ReadAllText(System.IO.Path.Combine(FakeProject.KitRoot, "Assets/_Project/Rooms/Wooden/layout.json"));
        var ids = System.Text.RegularExpressions.Regex.Matches(layout, "\"id\": \"(wd_\\w+)\"").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).Distinct().ToArray();
        T.Check(ids.Length == 23, "the layout's things: " + ids.Length);
        ids = AO_WoodenRoom.Kinds(); // and the ones made for the room since
        T.Check(ids.Length > 23, "with the new objects: " + ids.Length);
        string[] missing = ids.Where(id => prices.PriceOf(id) <= 0f).ToArray();
        T.Check(missing.Length == 0, "worth nothing: " + string.Join(", ", missing));
        T.Check(HudFx.NameFor("wd_flying_vase") == "FLOWER VASE" && HudFx.NameFor("wd_tv_small") == "TV SMALL", "the room's prefix is not part of the name: " + HudFx.NameFor("wd_flying_vase"));
    }
}
