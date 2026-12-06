using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>Roles and tiers: offer picking, the offer and record fields, hire and grid caps, and what the plugin is told.</summary>
    public static class RoleChecks
    {
        public static void Run()
        {
            Picker();
            OfferFields();
            Caps();
            Assignments();
        }

        private static void Picker()
        {
            Check.Section("offer picker");
            var s = Settings.Defaults();
            CrewRole role;
            int tier;
            Check.That(OfferPicker.TryPick(s, true, 0, 0, out role, out tier) && role == CrewRole.Security && tier == 0, "the lowest roll is the first role's first tier");
            Check.That(OfferPicker.TryPick(s, true, 0.9999, 0.9999, out role, out tier) && role == CrewRole.Broker && tier == 2, "the highest roll is the last role's last tier");

            var counts = Sweep(s, true);
            Check.Equal(CrewRoles.Count, counts.Count, "with the plugin every role is offered");
            Check.That(counts.Values.All(n => n == 1000), "equal role weights give equal shares (" + string.Join(", ", counts.Values) + " of " + Sweeps + ")");

            var tiers = new int[3];
            for (int i = 0; i < 1000; i++)
            {
                OfferPicker.TryPick(s, true, 0, i / 1000.0, out role, out tier);
                tiers[tier]++;
            }

            Check.That(tiers[0] == 600 && tiers[1] == 300 && tiers[2] == 100, "tiers come 60 / 30 / 10 % (" + string.Join(" / ", tiers) + ")");

            var vanilla = Sweep(s, false);
            Check.That(vanilla.Keys.OrderBy(r => r).SequenceEqual(new[] { CrewRole.Security, CrewRole.Pilot }), "without the plugin only Security and Pilot are offered");

            var w = Settings.Defaults();
            w.Role(CrewRole.Security).OfferWeight = 3;
            w.Role(CrewRole.Medic).Enabled = false;
            w.Role(CrewRole.Engineer).OfferWeight = 0;
            w.Role(CrewRole.Chef).Enabled = false;
            w.Role(CrewRole.Farmer).Enabled = false;
            w.Role(CrewRole.Broker).Enabled = false;
            foreach (var t in w.Role(CrewRole.Quartermaster).Tiers)
                t.OfferWeight = 0;
            var wc = Sweep(w, true);
            Check.That(!wc.ContainsKey(CrewRole.Medic) && !wc.ContainsKey(CrewRole.Engineer) && !wc.ContainsKey(CrewRole.Quartermaster),
                "disabled roles, weight 0 and roles whose tiers all weigh 0 are never offered");
            Check.Equal(Sweeps / 2, wc[CrewRole.Security], "a role's weight sets its share (3 of 6)");

            var none = Settings.Defaults();
            foreach (var r in none.Roles)
                r.Enabled = false;
            Check.That(!OfferPicker.TryPick(none, true, 0.5, 0.5, out role, out tier), "nothing to offer when every role is off");
        }

        /// <summary>Rolls per sweep: a thousand for each role.</summary>
        private const int Sweeps = 1000 * CrewRoles.Count;

        private static Dictionary<CrewRole, int> Sweep(Settings s, bool pluginReady)
        {
            var counts = new Dictionary<CrewRole, int>();
            for (int i = 0; i < Sweeps; i++)
            {
                CrewRole role;
                int tier;
                if (!OfferPicker.TryPick(s, pluginReady, (i + 0.5) / Sweeps, 0.5, out role, out tier))
                    continue;
                int n;
                counts.TryGetValue(role, out n);
                counts[role] = n + 1;
            }

            return counts;
        }

        private static void OfferFields()
        {
            Check.Section("offer and record roles");
            var o = new Offer { ContractId = 1, StationId = 2, StationName = "S", Name = "Vera Holt", Price = 50000, Role = CrewRole.Medic, Tier = 2, TierName = "Doctor" };
            var back = Offer.ReadAll(Offer.WriteAll(new[] { o })).Single();
            Check.That(back.Role == CrewRole.Medic && back.Tier == 2 && back.TierName == "Doctor", "an offer's role and tier round trip");
            Check.Equal("Vera Holt, Doctor Medic", o.Title(), "the contract title names the tier and role");
            Check.That(o.Description().StartsWith("Vera Holt, Doctor Medic offers") && o.Description().Contains(CrewRoles.Duty(CrewRole.Medic)) && o.Description().Contains("50,000 SC"),
                "the description says what they do and the fee");
            var old = Offer.ReadAll("O\t5\t6\tStation\tN\t7\n").Single();
            Check.That(old.Price == 7 && old.Role == CrewRole.Security && old.Tier == 0 && old.TierName == string.Empty, "an offer saved before roles reads as a Security offer");
            Check.Equal("N, Security Guard", old.Title(), "and its title has no tier");
            var bad = Offer.ReadAll("O\t5\t6\tStation\tN\t7\t99\t1\tX\n").Single();
            Check.Equal(CrewRole.Security, bad.Role, "an unknown role number reads as Security");

            var r = new CrewRecord { Id = "x", Name = "n", Role = CrewRole.Pilot, Tier = 1, Watch = 2 };
            var rb = RecordCodec.ReadAll(RecordCodec.WriteAll(new[] { r })).Single();
            Check.That(rb.Role == CrewRole.Pilot && rb.Tier == 1 && rb.Watch == 2, "a record's role, tier and watch round trip");
            var row = RecordCodec.WriteAll(new[] { r }).TrimEnd('\n').Split('\t');
            row[18] = "77";
            row[19] = "-3";
            row[20] = "9";
            row[24] = "42";
            var odd = RecordCodec.Read(row);
            Check.That(odd.Role == CrewRole.Security && odd.Tier == 0 && odd.Watch == Routine.Watches - 1 && odd.Order == SquadOrder.None,
                "out-of-range role, tier, watch and order are repaired");
            var short17 = RecordCodec.Read(row.Take(18).ToArray());
            Check.That(short17.Role == CrewRole.Security && short17.Tier == 0 && short17.Watch == 0 && short17.LeaderIdentityId == 0 && short17.PostId == 0,
                "a record saved before roles reads as an unassigned Security guard");
        }

        private static void Caps()
        {
            Check.Section("role caps");
            Check.That(Rules.RoleHireProblem(CrewRole.Medic, false, true, 0, 16).Contains("doesn't hire Medics"), "a disabled role isn't hired");
            Check.That(Rules.RoleHireProblem(CrewRole.Engineer, true, false, 0, 16).Contains("server plugin"), "a plugin role isn't hired without the plugin");
            Check.Equal(null, Rules.RoleHireProblem(CrewRole.Security, true, false, 0, 16), "Security is hired without the plugin");
            Check.Equal(null, Rules.RoleHireProblem(CrewRole.Pilot, true, false, 15, 16), "so is a Pilot, below the role's limit");
            Check.That(Rules.RoleHireProblem(CrewRole.Pilot, true, true, 16, 16).Contains("limit 16"), "the faction's limit per role");

            var guard = new CrewRecord { Id = "g", Name = "G", FactionId = 10, Role = CrewRole.Security };
            Check.Equal(null, Rules.AssignProblem(guard, 10, true, null, 500, 1, 4, 1, 4), "a guard is assigned below both limits");
            Check.That(Rules.AssignProblem(guard, 10, true, null, 500, 1, 4, 4, 4).Contains("4 Security Guards (limit 4)"), "the role's per-grid limit");
            Check.That(Rules.AssignProblem(guard, 10, true, null, 500, 4, 4, 0, 4).Contains("4 crew members"), "the grid's limit comes first");
            var merc = new CrewRecord { Id = "m", Name = "M", FactionId = 10, Role = CrewRole.Mercenary };
            Check.That(Rules.AssignProblem(merc, 10, true, null, 500, 0, 4, 0, 0).Contains("join a squad"), "a role with grid limit 0 isn't posted to grids");

            var roster = new Roster();
            roster.Add(new CrewRecord { Id = "a", FactionId = 10, Role = CrewRole.Pilot, State = CrewState.Deployed, GridId = 500 });
            roster.Add(new CrewRecord { Id = "b", FactionId = 10, Role = CrewRole.Pilot, State = CrewState.Reserve });
            roster.Add(new CrewRecord { Id = "c", FactionId = 10, Role = CrewRole.Medic, State = CrewState.Standby, GridId = 500 });
            roster.Add(new CrewRecord { Id = "d", FactionId = 11, Role = CrewRole.Pilot, State = CrewState.Deployed, GridId = 600 });
            Check.Equal(2, roster.CountRole(10, CrewRole.Pilot), "role count per faction, assigned or not");
            Check.Equal(1, roster.CountRoleOnGrid(500, CrewRole.Pilot), "role count per grid, assigned only");
            Check.Equal(1, roster.CountRoleOnGrid(500, CrewRole.Medic), "standby counts as assigned");

            var view = new RosterView { FactionId = 1, GridId = 500 };
            view.RoleGridCaps.AddRange(new[] { 4, 0, 2, 2, 2, 1 });
            var vb = MessageCodec.Decode(MessageCodec.EncodeView(view)) as RosterView;
            Check.That(vb.RoleGridCaps.SequenceEqual(view.RoleGridCaps), "the view carries each role's grid limit");
            Check.Equal(0, vb.RoleGridCap(CrewRole.Mercenary), "read by role");
            Check.Equal(int.MaxValue, new RosterView().RoleGridCap(CrewRole.Pilot), "a view without limits sets none beyond the grid's");
        }

        private static void Assignments()
        {
            Check.Section("crew assignment");
            var s = Settings.Defaults();
            s.InjuredThresholdPercent = 35;
            var posted = new CrewRecord
            {
                Id = "e", IdentityId = -7, Role = CrewRole.Engineer, Tier = 1, State = CrewState.Deployed, GridId = 500, PostId = 501, BedId = 502,
            };
            var a = CrewAssignment.From(posted, s, Routine.Duty);
            Check.That(a.IdentityId == -7 && a.CrewId == "e" && a.Role == CrewRole.Engineer && a.Tier == 1 && a.GridId == 500 && a.PostId == 501 && a.BedId == 502,
                "a posted member's assignment names its grid, post and bed");
            Check.That(a.Tool == "Welder2Item" && a.Activity == Routine.Duty && a.InjuredPercent == 35, "with its tier's tool, the activity and the injured threshold");
            Check.Near(0.35f, (float)CareRules.Threshold(a), 1e-6f, "the threshold the plugin uses");
            Check.Near((float)CareRules.InjuredBelow, (float)CareRules.Threshold(new Assignment()), 0f, "without one the plugin keeps its default");

            var squad = posted.Clone();
            squad.LeaderIdentityId = 42;
            squad.Order = SquadOrder.Follow;
            var sa = CrewAssignment.From(squad, s, Routine.Sleep);
            Check.That(sa.GridId == 0 && sa.PostId == 0 && sa.BedId == 0 && sa.LeaderIdentityId == 42 && sa.Order == SquadOrder.Follow,
                "a squad member has no grid, post or bed, only its leader and order");
            var onShip = CrewAssignment.From(squad, s, Routine.Sleep, 9001);
            Check.That(onShip.GridId == 9001 && onShip.PostId == 0 && onShip.BedId == 0, "a squad member's work grid is its leader's");

            var medic = CrewAssignment.From(new CrewRecord { Id = "m", Role = CrewRole.Medic, Tier = 2 }, s, null);
            Check.Equal(8, SupplyRules.MedicKits(medic), "a Doctor carries 8 medkits");
            s.Role(CrewRole.Medic).Tiers[2].Carry = 5;
            Check.Equal(5, SupplyRules.MedicKits(CrewAssignment.From(new CrewRecord { Id = "m", Role = CrewRole.Medic, Tier = 2 }, s, null)), "the tier's Carry sets it");
            Check.Equal(4, SupplyRules.MedicKits(new Assignment { Tier = 1 }), "without Carry the tier number does");
            Check.Equal(2, SupplyRules.JobsPerTrip(CrewAssignment.From(new CrewRecord { Id = "q", Role = CrewRole.Quartermaster, Tier = 1 }, s, null)), "a Supply Officer takes 2 jobs a trip");
            var pilot = CrewAssignment.From(new CrewRecord { Id = "p", Role = CrewRole.Pilot, Tier = 9 }, s, null);
            Check.Equal(100, pilot.MaxSpeed, "a tier past the list uses the last (Ace, 100 m/s)");

            var full = new Assignment { IdentityId = 1, CrewId = "c", Tool = "Welder4Item", Carry = 4, MaxSpeed = 60, InjuredPercent = 35 };
            var fb = PluginProtocol.Parse(PluginProtocol.Assign(full)).Assignment;
            Check.That(fb.Tool == "Welder4Item" && fb.Carry == 4 && fb.MaxSpeed == 60 && fb.InjuredPercent == 35, "tool, carry, speed and threshold reach the plugin");
            var line = PluginProtocol.Assign(full);
            var cut = string.Join("\t", line.TrimEnd('\n').Split('\t').Take(16)) + "\n";
            var ob = PluginProtocol.Parse(cut).Assignment;
            Check.That(ob != null && ob.Tool == string.Empty && ob.Carry == 0 && ob.MaxSpeed == 0 && ob.InjuredPercent == 0, "an older mod's assign parses with none of them");
        }
    }
}
