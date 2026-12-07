using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>The controls on Rich HUD (user, 2026-12-06): the command wheel, the quick menu on Use, deal prompts,
    /// the broker's item lists, their messages and the crew screen's Lists button.</summary>
    public static class ControlsChecks
    {
        private static readonly List<KeyValuePair<string, string>> Known = new List<KeyValuePair<string, string>>
        {
            new KeyValuePair<string, string>("MyObjectBuilder_Ingot/Iron", "Iron Ingot"),
            new KeyValuePair<string, string>("MyObjectBuilder_Ore/Iron", "Iron Ore"),
            new KeyValuePair<string, string>("MyObjectBuilder_Ore/Ice", "Ice"),
            new KeyValuePair<string, string>("MyObjectBuilder_Component/SteelPlate", "Steel Plate"),
            new KeyValuePair<string, string>("MyObjectBuilder_Component/InteriorPlate", "Interior Plate"),
        };

        public static void Run()
        {
            Check.Section("controls");
            Wheel();
            Quick();
            Deals();
            Lists();
            Messages();
            Screen();
        }

        private static void Wheel()
        {
            var e = WheelMenu.Entries;
            Check.Equal(10, e.Count, "the wheel has ten slices");
            Check.That(KeyBindings.Orders.All(o => e.Any(x => x.Action == WheelAction.Order && x.Order == o)), "every order key's order is on the wheel");
            Check.That(e.Select(x => x.Label).Distinct().Count() == e.Count && e.All(x => x.Label.Length > 0), "each slice has its own label");
            Check.That(e[0].Order == SquadOrder.Follow, "Follow is at the top");
            Check.That(WheelMenu.RequestFor(e[0]) == null, "an order goes through the squad input, which aims it");
            var down = e.First(x => x.Action == WheelAction.StandDown);
            var off = e.First(x => x.Action == WheelAction.Disembark);
            Check.That(WheelMenu.RequestFor(down).Kind == RequestKind.StandDown && WheelMenu.RequestFor(down).CrewId.Length == 0, "Stand down stands the whole squad down");
            Check.That(WheelMenu.RequestFor(off).Kind == RequestKind.Disembark, "Disembark gets everyone out");
            Check.That(WheelMenu.RequestFor(null) == null, "nothing picked sends nothing");
        }

        private static void Quick()
        {
            var mine = new CrewContact { CrewId = "a", Name = "A", InMySquad = true, PostId = 7 };
            var free = new CrewContact { CrewId = "b", Name = "B", CanJoin = true };
            var other = new CrewContact { CrewId = "c", Name = "C" };
            var m = QuickMenu.Entries(mine);
            Check.That(m.SequenceEqual(new[] { QuickAction.FollowMe, QuickAction.WaitHere, QuickAction.StandDown, QuickAction.OpenScreen }), "a member of my squad: Follow me, Wait here, Stand down, the screen");
            Check.That(QuickMenu.Entries(free).SequenceEqual(new[] { QuickAction.TakeIntoSquad, QuickAction.OpenScreen }), "crew who may join: Take into my squad, the screen");
            Check.That(QuickMenu.Entries(other).SequenceEqual(new[] { QuickAction.OpenScreen }), "crew who may not join: the screen only");
            Check.That(QuickMenu.Entries(null).Count == 0 && QuickMenu.Entries(new CrewContact()).Count == 0, "no crew member, no menu");
            Check.That(QuickMenu.RequestFor(QuickAction.FollowMe, mine).Kind == RequestKind.SquadOrder && QuickMenu.RequestFor(QuickAction.FollowMe, mine).Order == SquadOrder.Follow, "Follow me is the squad's follow order");
            Check.That(QuickMenu.RequestFor(QuickAction.WaitHere, mine).Order == SquadOrder.Hold, "Wait here is the hold order");
            Check.That(QuickMenu.RequestFor(QuickAction.StandDown, mine).Kind == RequestKind.StandDown && QuickMenu.RequestFor(QuickAction.StandDown, mine).CrewId == "a", "Stand down names the crew member");
            Check.That(QuickMenu.RequestFor(QuickAction.TakeIntoSquad, free).Kind == RequestKind.JoinSquad && QuickMenu.RequestFor(QuickAction.TakeIntoSquad, free).CrewId == "b", "Take into my squad joins it");
            Check.That(QuickMenu.RequestFor(QuickAction.OpenScreen, mine).Kind == RequestKind.RosterQuery && QuickMenu.RequestFor(QuickAction.OpenScreen, mine).BlockId == 7, "the screen opens at its post");
            Check.That(QuickMenu.Entries(mine).Select(QuickMenu.Label).Distinct().Count() == 4, "each entry has its own label");
            Check.That(QuickMenu.ReachMeters >= 5, "Use reaches as far as the game's (5 m)");
        }

        private static void Deals()
        {
            var d = new DealPrompts();
            d.Add("a", "Ann", "Buy 10 Medkit?", 0f);
            d.Add("b", "Bo", "Sell Gold?", 5f);
            Check.Equal(2, d.Open.Count, "two crew members' deals wait");
            d.Add("a", "Ann", "Buy 20 Medkit?", 10f);
            Check.That(d.Open.Count == 2 && d.Open[1].CrewId == "a" && d.Open[1].Text == "Buy 20 Medkit?", "a new proposal replaces the crew member's old one");
            Check.That(DealPrompts.TimeLeft(d.Open[1], 10f) == "2:00" && DealPrompts.TimeLeft(d.Open[1], 64.5f) == "1:06", "the time left counts down from 2:00");
            Check.That(!d.Expire(124f) && d.Expire(125f) && d.Open.Count == 1 && d.Open[0].CrewId == "a", "a prompt lapses after its 2 minutes");
            Check.That(d.Close("a") && d.Open.Count == 0 && !d.Close("a"), "a closed deal's prompt goes");
            for (int i = 0; i < DealPrompts.MaxShown + 2; i++)
                d.Add("x" + i, "X", "?", i);
            Check.That(d.Open.Count == DealPrompts.MaxShown && d.Open[0].CrewId == "x2", "at most four show, the oldest giving way");
            d.Add(string.Empty, "Nobody", "?", 0f);
            Check.Equal(DealPrompts.MaxShown, d.Open.Count, "a prompt without a crew member is ignored");
            var yes = DealPrompts.Answer(new DealPrompt { CrewId = "a" }, true);
            Check.That(yes.Kind == RequestKind.DealAnswer && yes.CrewId == "a" && yes.Flag, "a click answers that crew member's deal");
        }

        private static void Lists()
        {
            Check.Equal("SteelPlate Component", ItemListModel.ItemText("MyObjectBuilder_Component/SteelPlate"), "an item is named by subtype and type");
            Check.Equal("want SteelPlate Component keep 500", ItemListModel.SetCommand(ItemListKind.Wants, "MyObjectBuilder_Component/SteelPlate", 500), "a wish stock command");
            Check.Equal("sell Iron Ingot keep 0", ItemListModel.SetCommand(ItemListKind.Sells, "MyObjectBuilder_Ingot/Iron", -5), "a sell command keeps at least 0");
            Check.Equal("want remove Ice Ore", ItemListModel.RemoveCommand(ItemListKind.Wants, "MyObjectBuilder_Ore/Ice"), "a remove command");

            // The commands parse back to exactly the item, even where display names would be ambiguous.
            var wants = new Dictionary<string, int>();
            Brokerage.ApplyWants(wants, ItemListModel.SetCommand(ItemListKind.Wants, "MyObjectBuilder_Ingot/Iron", 300).Substring(5), Known);
            Check.That(wants.Count == 1 && wants["MyObjectBuilder_Ingot/Iron"] == 300, "the wish command sets that item's stock");
            Brokerage.ApplyWants(wants, ItemListModel.RemoveCommand(ItemListKind.Wants, "MyObjectBuilder_Ingot/Iron").Substring(5), Known);
            Check.Equal(0, wants.Count, "the remove command takes it off");
            var sells = new Dictionary<string, int>();
            Brokerage.ApplySells(sells, ItemListModel.SetCommand(ItemListKind.Sells, "MyObjectBuilder_Ore/Iron", 50).Substring(5), Known);
            Check.That(sells.Count == 1 && sells["MyObjectBuilder_Ore/Iron"] == 50, "the sell command names iron ore, not iron ingot");

            var list = new Dictionary<string, int> { { "MyObjectBuilder_Component/SteelPlate", 100 }, { "MyObjectBuilder_Gone/Thing", 1 } };
            var empty = ItemListModel.Matches(Known, "  ", list);
            Check.That(empty.Count == 2 && empty[0].Value == "Steel Plate" && empty[1].Value == "Thing", "with no search, the list's items by name, unknown ones by subtype");
            var plate = ItemListModel.Matches(Known, "plate", list);
            Check.That(plate.Count == 2 && plate[0].Value == "Steel Plate" && plate[1].Value == "Interior Plate", "a search lists the list's items first, then the rest by name");
            Check.That(ItemListModel.Matches(Known, "IRON", null).Select(x => x.Value).SequenceEqual(new[] { "Iron Ingot", "Iron Ore" }), "a search ignores case");
            Check.That(ItemListModel.Matches(Known, "ice", null).Count == 1, "a search matches the subtype too");
            Check.Equal(0, ItemListModel.Matches(null, "x", list).Count, "nothing known, nothing found");

            Check.That(ItemListModel.Step(0, true) == 1 && ItemListModel.Step(9, true) == 10 && ItemListModel.Step(10, true) == 20 && ItemListModel.Step(100, true) == 200 && ItemListModel.Step(1000, true) == 2000,
                "steps up by 1, 10, 100, then 1,000");
            Check.That(ItemListModel.Step(10, false) == 9 && ItemListModel.Step(100, false) == 90 && ItemListModel.Step(1000, false) == 900 && ItemListModel.Step(0, false) == 0,
                "steps down the same way, never below 0");
        }

        private static void Messages()
        {
            var c = new CrewContact { CrewId = "a1", Name = "Vera Holt", Title = "Veteran Mercenary", InMySquad = true, CanJoin = false, PostId = 99 };
            var back = MessageCodec.Decode(MessageCodec.EncodeContact(c)) as CrewContact;
            Check.That(back != null && back.CrewId == "a1" && back.Name == "Vera Holt" && back.Title == "Veteran Mercenary" && back.InMySquad && !back.CanJoin && back.PostId == 99,
                "the quick menu's contact round-trips");
            var deal = MessageCodec.Decode(MessageCodec.EncodeDeal("b2", "Bo", "Order 10 Medkit? /hh deal yes or no.")) as DealPrompt;
            Check.That(deal != null && deal.CrewId == "b2" && deal.Name == "Bo" && deal.Text.StartsWith("Order 10 Medkit"), "a deal prompt round-trips");
            var closed = MessageCodec.Decode(MessageCodec.EncodeDealClosed("b2")) as DealClosed;
            Check.That(closed != null && closed.CrewId == "b2", "a closed deal round-trips");
            var q = MessageCodec.Decode(MessageCodec.EncodeRequest(new Request { Kind = RequestKind.Interact, BlockId = 12345 })) as Request;
            Check.That(q != null && q.Kind == RequestKind.Interact && q.BlockId == 12345, "the Use request round-trips");
            var a = MessageCodec.Decode(MessageCodec.EncodeRequest(DealPrompts.Answer(new DealPrompt { CrewId = "b2" }, false))) as Request;
            Check.That(a != null && a.Kind == RequestKind.DealAnswer && a.CrewId == "b2" && !a.Flag, "a clicked answer round-trips with its crew member");
        }

        private static void Screen()
        {
            var broker = new CrewRecord { Id = "k", Name = "K", FactionId = 1, Role = CrewRole.Broker, Tier = 0, State = CrewState.Deployed };
            var v = new RosterView { FactionId = 1, BlockId = 501, CanManage = true, FactionCap = 8, GridCap = 4, ViewerIdentityId = 50, MaxSquad = 4 };
            v.Records.Add(broker);
            var m = new HiredHands.Core.Ui.CrewScreenModel(new HiredHands.Core.Ui.Rect(0.1f, 0.08f, 0.8f, 0.84f), new[] { "Default_Astronaut" });
            m.SetView(v, 10);
            m.HandleInput(m.RowRect(0).CenterX, m.RowRect(0).CenterY, true, false, false, 0, 10);
            m.HandleInput(m.RowRect(0).CenterX, m.RowRect(0).CenterY, true, true, true, 0, 10);
            var drawn = m.BuildDrawList(10).Any(i => i.Text == "Lists...");
            m.HandleInput(m.OrderButton.CenterX, m.OrderButton.CenterY, true, false, false, 0, 11);
            m.HandleInput(m.OrderButton.CenterX, m.OrderButton.CenterY, true, true, true, 0, 11);
            Check.That(!drawn && m.ListsRequested == null, "without Rich HUD a broker has no Lists button");
            m.ListsAvailable = true;
            Check.That(m.BuildDrawList(12).Any(i => i.Text == "Lists..."), "with it, the broker's Lists button shows");
            m.HandleInput(m.OrderButton.CenterX, m.OrderButton.CenterY, true, false, false, 0, 13);
            var q = m.HandleInput(m.OrderButton.CenterX, m.OrderButton.CenterY, true, true, true, 0, 13);
            Check.That(q == null && m.ListsRequested != null && m.ListsRequested.Id == "k", "a click asks for the broker's item window and sends nothing");
        }
    }
}
