using System.Collections.Generic;
using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>Antenna reach, merged announcements and the chat message.</summary>
    public static class RadioChecks
    {
        private const long Origin = 1;
        private const long Speaker = 1000;

        public static void Run()
        {
            Reach();
            Lines();
        }

        private static RadioNode Antenna(long id, double x, double radius, long group, bool relays = true, bool on = true)
        {
            return new RadioNode { Id = id, X = x, Broadcasting = on, Radius = radius, Receives = true, Relays = relays, GroupId = group, GridId = group, MechGroupId = group };
        }

        private static RadioNode Person(long identity, double x, bool suit = true, long seatGrid = 0)
        {
            return new RadioNode
            {
                Id = 50000 + identity, X = x, Broadcasting = suit, Radius = RadioReach.SuitRadioMeters, Receives = true, Relays = true,
                ListenerId = identity, GroupId = seatGrid, SeatGridId = seatGrid, SeatMechGroupId = seatGrid,
            };
        }

        private static HashSet<long> Hear(params RadioNode[] nodes)
        {
            return RadioReach.Listeners(0, 0, 0, Origin, RadioReach.SuitRadioMeters, nodes);
        }

        private static void Reach()
        {
            Check.Section("radio");
            Check.That(Hear(Person(7, 150, suit: false)).Contains(7), "suit radio: a player 150 m away hears it, suit antenna or not");
            Check.That(!Hear(Person(7, 250)).Contains(7), "no antenna: a player 250 m away does not");

            Check.That(Hear(Antenna(10, 0, 5000, Origin), Person(7, 4000)).Contains(7), "crew grid antenna reaches a suited player in its radius");
            Check.That(!Hear(Antenna(10, 0, 5000, Origin), Person(7, 4000, suit: false)).Contains(7), "a player whose suit antenna is off is not found by range");
            Check.That(!Hear(Antenna(10, 0, 5000, Origin, on: false), Person(7, 4000)).Contains(7), "a switched-off crew antenna sends nothing");
            Check.That(!Hear(Antenna(10, 0, 3000, Origin), Person(7, 4000)).Contains(7), "a player beyond the radius does not hear it");
            Check.That(Hear(Antenna(10, 0, 5000, 77, relays: false), Antenna(11, 0, 5000, Origin, relays: false), Person(7, 4000)).Contains(7), "the crew grid's own antennas need no relay right");

            var relay = Antenna(20, 4000, 30000, 2);
            Check.That(Hear(Antenna(10, 0, 5000, Origin), relay, Person(7, 30000)).Contains(7), "a friendly antenna relays the line on");
            relay = Antenna(20, 4000, 30000, 2, relays: false);
            Check.That(!Hear(Antenna(10, 0, 5000, Origin), relay, Person(7, 30000)).Contains(7), "a neutral or hostile antenna does not relay");
            Check.That(Hear(Antenna(10, 0, 5000, Origin), relay, Person(7, 4500)).Contains(7), "a player inside the crew antenna's own radius still hears it");
            relay = Antenna(20, 4000, 30000, 2, on: false);
            Check.That(!Hear(Antenna(10, 0, 5000, Origin), relay, Person(7, 30000)).Contains(7), "an antenna that is not broadcasting is not found and does not relay");

            var small = Antenna(20, 4000, 100, 2);
            var big = Antenna(21, 4050, 50000, 2);
            Check.That(Hear(Antenna(10, 0, 5000, Origin), small, big, Person(7, 40000)).Contains(7), "a reached grid passes the line to its other antennas");
            Check.That(Hear(Antenna(10, 0, 5000, Origin), Antenna(20, 4000, 6000, 2), Antenna(30, 9000, 6000, 3), Antenna(40, 14000, 6000, 4), Person(7, 19000)).Contains(7), "relays chain across grids");

            var pilot = Person(7, 4000, suit: false, seatGrid: 2);
            Check.That(Hear(Antenna(10, 0, 5000, Origin), Antenna(20, 4000, 6000, 2), pilot).Contains(7), "pilots of a reached grid hear it, suit antenna or not");
            var receiveOnly = Antenna(20, 4000, 6000, 2, on: false);
            Check.That(!Hear(Antenna(10, 0, 5000, Origin), receiveOnly, pilot).Contains(7), "a grid whose antennas are all off is not found");

            var laserHome = new RadioNode { Id = 12, Receives = true, Relays = true, GroupId = Origin, GridId = Origin, LaserPartnerId = 22 };
            var laserFar = new RadioNode { Id = 22, X = 80000, Receives = true, Relays = true, GroupId = 5, GridId = 5, LaserPartnerId = 12 };
            var farAntenna = Antenna(23, 80000, 5000, 5);
            Check.That(Hear(laserHome, laserFar, farAntenna, Person(7, 83000)).Contains(7), "a laser link carries the line to the far grid's antennas");
            laserFar.LaserPartnerId = 0;
            laserHome.LaserPartnerId = 0;
            Check.That(!Hear(laserHome, laserFar, farAntenna, Person(7, 83000)).Contains(7), "an unconnected laser carries nothing");

            var beacon = new RadioNode { Id = 13, Broadcasting = true, Radius = 5000, Receives = false, Relays = true, GroupId = Origin, GridId = Origin };
            Check.That(Hear(beacon, Person(7, 4000)).Contains(7), "a beacon on the crew grid reaches suited players");
            var farBeacon = new RadioNode { Id = 24, X = 4000, Broadcasting = true, Radius = 50000, Receives = false, Relays = true, GroupId = 2, GridId = 2 };
            Check.That(!Hear(Antenna(10, 0, 5000, Origin), farBeacon, Person(7, 40000)).Contains(7), "a beacon elsewhere never relays (it has no receiver)");

            var suitRelay = Person(8, 4000);
            var heard = Hear(Antenna(10, 0, 5000, Origin), suitRelay, Person(7, 4150));
            Check.That(heard.Contains(8) && heard.Contains(7), "a suited player relays to another within 200 m");

            Check.Equal(0, Hear(Antenna(10, 0, 5000, Origin), Antenna(20, 1000, 5000, 2), Antenna(30, 2000, 5000, 3)).Count, "relay loops end with nobody to hear");
            Check.Equal(0, RadioReach.Listeners(0, 0, 0, 0, RadioReach.SuitRadioMeters, new RadioNode[0]).Count, "empty world");
        }

        private static void Lines()
        {
            Check.Section("announce");
            Check.Equal("[ABC] Kane", Announcements.Author("ABC", "Kane"), "author styled like NPC chat");
            Check.Equal("A", Announcements.JoinNames(new List<string> { "A" }), "one name");
            Check.Equal("A and B", Announcements.JoinNames(new List<string> { "A", "B" }), "two names");
            Check.Equal("A, B and C", Announcements.JoinNames(new List<string> { "A", "B", "C" }), "three names");

            var q = new Announcements();
            q.Add(10, "ABC", 500, 501, "Foundry", false, "Kane");
            q.Add(10, "ABC", 500, 501, "Foundry", false, "Ruiz");
            q.Add(10, "ABC", 500, 501, "Foundry", true, "Okafor");
            q.Add(10, "ABC", 600, 601, "Outpost", false, "Lee");
            q.Add(11, "XYZ", 500, 502, "Foundry", false, "Vos");
            Check.Equal(4, q.Count, "lines merge by faction, grid and direction");
            var all = q.Take();
            Check.Equal(0, q.Count, "take empties the queue");
            Check.Equal("Standing down on Foundry, with Ruiz. We'll be back on duty when anyone comes within 850 m.", Announcements.Text(all[0], 850), "merged standby line");
            Check.Equal("Back on duty on Foundry.", Announcements.Text(all[1], 850), "single return line");
            Check.Equal(501L, all[0].BlockId, "spoken from the first crew block");

            var line = new ChatLine { Author = "[ABC] Kane\t", Text = "Back on duty\non Foundry." };
            var back = MessageCodec.Decode(MessageCodec.EncodeChat(line)) as ChatLine;
            Check.That(back != null && back.Author == line.Author && back.Text == line.Text, "chat line round trips");
        }
    }
}
