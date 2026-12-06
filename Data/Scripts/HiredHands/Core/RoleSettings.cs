using System.Collections.Generic;
using System.Xml.Serialization;

namespace HiredHands.Core
{
	/// <summary>
	/// One role in Settings.xml: whether it is offered, how often, how many a faction and a grid may have, and its tiers
	/// (user, 2026-11-26: tiers offered 60 / 30 / 10 %, roles equally likely).
	/// </summary>
	public class RoleSettings
	{
		/// <summary>The role, by name (Security, Mercenary, Engineer, Medic, Quartermaster, Pilot, Miner, Chef, Farmer, Broker).</summary>
		[XmlAttribute]
		public string Name = string.Empty;

		public bool Enabled = true;

		/// <summary>How likely this role is among offers, relative to the other roles.</summary>
		public int OfferWeight = 1;

		/// <summary>The most of this role a faction may employ (the faction total applies too).</summary>
		public int MaxPerFaction = 16;

		/// <summary>The most of this role posted to one grid; 0 means it isn't posted (Mercenaries go in squads).</summary>
		public int MaxPerGrid = 2;

		/// <summary>Filled by <see cref="Settings.Validate"/>: the serializer adds to a list it finds filled.</summary>
		[XmlArrayItem("Tier")]
		public List<TierSettings> Tiers = new List<TierSettings>();

		/// <summary>The defaults for a role (the plan's tier table).</summary>
		public static RoleSettings Default(CrewRole role)
		{
			var r = new RoleSettings { Name = role.ToString() };
			switch (role)
			{
				case CrewRole.Security:
					r.MaxPerGrid = 4;
					r.Tiers.Add(Dress(Tier("Guard", 15000, 6, Loadouts.GuardLight, 0, 100), Looks.Join(Looks.Npc, Looks.Variety), "Policeman"));
					r.Tiers.Add(Dress(Tier("Sergeant", 30000, 3, Loadouts.GuardMedium, 101, 150), Looks.Join(Looks.Armored), "Soldier"));
					r.Tiers.Add(Dress(Tier("Warden", 60000, 1, Loadouts.GuardHeavy, 151, 0), Looks.Join(Looks.Heavy, Looks.Fighter), "Assault"));
					break;
				case CrewRole.Mercenary:
					r.MaxPerGrid = 0;
					r.Tiers.Add(Dress(Tier("Recruit", 25000, 6, Loadouts.MercMedium, 0, 100), Looks.Join(Looks.Npc, Looks.Variety), "DigitalCamouflage", "Scavenger"));
					r.Tiers.Add(Dress(Tier("Veteran", 50000, 3, Loadouts.MercHeavy, 101, 150), Looks.Join(Looks.Armored), "Veteran", "Ghillie"));
					r.Tiers.Add(Dress(Tier("Elite", 100000, 1, Loadouts.MercElite, 151, 0), Looks.Join(Looks.Heavy, Looks.Fighter), "VeteranMarkII"));
					break;
				case CrewRole.Engineer:
					// The grinder for salvage matches the welder's level (user, 2026-11-28: tools come with the tier).
					r.Tiers.Add(Field(Support("Apprentice", 20000, 6, "WelderItem", 0, 0), "AngleGrinderItem"));
					r.Tiers.Add(Field(Support("Technician", 40000, 3, "Welder2Item", 0, 0), "AngleGrinder2Item"));
					r.Tiers.Add(Field(Support("Chief", 80000, 1, "Welder4Item", 0, 0), "AngleGrinder4Item"));
					break;
				case CrewRole.Medic:
					r.Tiers.Add(Support("Orderly", 20000, 6, string.Empty, 2, 0));
					r.Tiers.Add(Support("Nurse", 40000, 3, string.Empty, 4, 0));
					r.Tiers.Add(Support("Doctor", 80000, 1, string.Empty, 8, 0));
					break;
				case CrewRole.Quartermaster:
					r.Tiers.Add(Support("Clerk", 15000, 6, string.Empty, 1, 0));
					r.Tiers.Add(Support("Supply Officer", 30000, 3, string.Empty, 2, 0));
					r.Tiers.Add(Support("Logistics Chief", 60000, 1, string.Empty, 4, 0));
					break;
				case CrewRole.Pilot:
					r.MaxPerGrid = 1;
					r.Tiers.Add(Support("Cadet", 25000, 6, string.Empty, 0, 30));
					r.Tiers.Add(Support("Navigator", 50000, 3, string.Empty, 0, 60));
					r.Tiers.Add(Support("Ace", 100000, 1, string.Empty, 0, 100));
					break;
				case CrewRole.Miner:
					// User, 2026-11-28: Prospector, Driller, Foreman with the basic, Proficient and Elite hand drills.
					r.Tiers.Add(Support("Prospector", 15000, 6, "HandDrillItem", 0, 0));
					r.Tiers.Add(Support("Driller", 30000, 3, "HandDrill3Item", 0, 0));
					r.Tiers.Add(Support("Foreman", 60000, 1, "HandDrill4Item", 0, 0));
					break;
				case CrewRole.Chef:
					// User, 2026-12-03: Cook, Chef, Head Chef cook at 1x, 1.5x and 2x a Food Processor's speed at a
					// kitchen; the Head Chef plans the menu.
					r.Tiers.Add(Cook(Support("Cook", 15000, 6, string.Empty, 0, 0), 100, false));
					r.Tiers.Add(Cook(Support("Chef", 30000, 3, string.Empty, 0, 0), 150, false));
					r.Tiers.Add(Cook(Support("Head Chef", 60000, 1, string.Empty, 0, 0), 200, true));
					break;
				case CrewRole.Farmer:
					// User, 2026-12-05: Farmer, Botanist, Agronomist tend 4 / 8 / 16 plots, which grow 1.1x / 1.25x / 1.5x
					// as fast and give +1 / +2 / +3 produce; the Agronomist plans crops and makes seeds. Away, they hunt and
					// gather for x2 / x3 / x4 of a player's take within 100 / 150 / 200 m, armed pistol / rifle / rifle.
					r.Tiers.Add(Forage(Grow(Support("Farmer", 15000, 6, string.Empty, 0, 0), 4, 110, 1, false), 2, 100, Loadouts.Sidearm));
					r.Tiers.Add(Forage(Grow(Support("Botanist", 30000, 3, string.Empty, 0, 0), 8, 125, 2, false), 3, 150, Loadouts.GuardLight));
					r.Tiers.Add(Forage(Grow(Support("Agronomist", 60000, 1, string.Empty, 0, 0), 16, 150, 3, true), 4, 200, Loadouts.GuardLight));
					break;
				case CrewRole.Broker:
					// User, 2026-12-06: Middleman, Broker, Arbitrageur haggle 5 / 10 / 15%, add 10 / 20 / 30% to contract
					// rewards and compare prices with 0 / 3 / all visited stations; the Arbitrageur arranges private deals.
					r.Tiers.Add(Trade(Support("Middleman", 20000, 6, string.Empty, 0, 0), 5, 10, 0, false));
					r.Tiers.Add(Trade(Support("Broker", 40000, 3, string.Empty, 0, 0), 10, 20, 3, false));
					r.Tiers.Add(Trade(Support("Arbitrageur", 80000, 1, string.Empty, 0, 0), 15, 30, -1, true));
					break;
			}

			// Support roles: the NPC suits and the variety faces, plus the More engineer suit that fits the job.
			foreach (var t in r.Tiers)
			{
				if (t.Models.Count > 0)
					continue;
				switch (role)
				{
					case CrewRole.Engineer:
						Dress(t, Looks.Join(Looks.Npc, Looks.Variety, Looks.Builder), "Miner");
						break;
					case CrewRole.Medic:
						Dress(t, Looks.Join(Looks.Npc, Looks.Variety), "Hazmat");
						break;
					case CrewRole.Quartermaster:
						Dress(t, Looks.Join(Looks.Npc, Looks.Variety, Looks.Builder), "Retro");
						break;
					case CrewRole.Miner:
						Dress(t, Looks.Join(Looks.Npc, Looks.Variety, Looks.Builder), "Miner", "Frozen");
						break;
					case CrewRole.Chef:
						Dress(t, Looks.Join(Looks.Npc, Looks.Variety), "Retro", "Racing");
						break;
					case CrewRole.Farmer:
						Dress(t, Looks.Join(Looks.Npc, Looks.Variety, Looks.Explorer), "Ghillie", "Scavenger");
						break;
					case CrewRole.Broker:
						Dress(t, Looks.Join(Looks.Npc, Looks.Variety), "Proper", "Metallic");
						break;
					default:
						Dress(t, Looks.Join(Looks.Npc, Looks.Variety, Looks.Explorer), "Aviator", "Racing");
						break;
				}
			}

			return r;
		}

		private static TierSettings Dress(TierSettings t, List<string> models, params string[] skins)
		{
			t.Models = models;
			t.Skins = new List<string>(skins);
			return t;
		}

		private static TierSettings Tier(string name, int price, int weight, string weapons, int minHealth, int maxHealth)
		{
			return new TierSettings
			{
				Name = name, Price = price, OfferWeight = weight, WeaponsContainer = weapons, MinHealth = minHealth, MaxHealth = maxHealth,
				BotSubtype = BotSubtypes.ForHealth(minHealth),
			};
		}

		private static TierSettings Cook(TierSettings t, int speedPercent, bool plans)
		{
			t.CookSpeedPercent = speedPercent;
			t.Plans = plans;
			return t;
		}

		private static TierSettings Grow(TierSettings t, int plots, int growthPercent, int bonusYield, bool plans)
		{
			t.Plots = plots;
			t.GrowthPercent = growthPercent;
			t.BonusYield = bonusYield;
			t.Plans = plans;
			return t;
		}

		private static TierSettings Forage(TierSettings t, int multiplier, int meters, string weapons)
		{
			t.ForageMultiplier = multiplier;
			t.ForageMeters = meters;
			t.WeaponsContainer = weapons;
			return t;
		}

		private static TierSettings Trade(TierSettings t, int hagglePercent, int contractBonusPercent, int stationsCompared, bool plans)
		{
			t.HagglePercent = hagglePercent;
			t.ContractBonusPercent = contractBonusPercent;
			t.StationsCompared = stationsCompared;
			t.Plans = plans;
			return t;
		}

		private static TierSettings Field(TierSettings t, string fieldTool)
		{
			t.FieldTool = fieldTool;
			return t;
		}

		/// <summary>Support roles carry a sidearm and defend themselves (the plan).</summary>
		private static TierSettings Support(string name, int price, int weight, string tool, int carry, int maxSpeed)
		{
			return new TierSettings
			{
				Name = name, Price = price, OfferWeight = weight, WeaponsContainer = Loadouts.Sidearm, Tool = tool, Carry = carry,
				MaxSpeed = maxSpeed, MaxHealth = 100,
			};
		}
	}
}
