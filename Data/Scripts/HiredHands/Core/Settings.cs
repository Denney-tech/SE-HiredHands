using System;
using System.Collections.Generic;
using System.Xml.Serialization;

namespace HiredHands.Core
{
	/// <summary>
	/// World settings, kept as "Settings.xml" in this mod's folder of the world's storage. The game's XML serializer
	/// reads and writes it, so every public field is one element. Missing elements keep their defaults, and
	/// <see cref="Validate"/> puts out-of-range values back to their defaults and fills in missing roles and tiers. The
	/// README lists what each one does.
	/// </summary>
	public class Settings
	{
		public const int MinRedeployRangeMeters = 50;

		public const int MaxTiers = 10;

		public int PriceVariancePercent = 20;
		public int OffersPerStation = 4;
		public int OfferRefreshMinutes = 30;
		public int MaxCrewPerFaction = 16;
		public int MaxAssignedPerGrid = 4;
		public bool HireLeadersOnly;
		public bool ManageLeadersOnly;
		public string ChatMessageSet = string.Empty;

		/// <summary>How close a player must come to bring crew back from standby. Capped at run time by
		/// <see cref="BotRemoval.RedeployCap"/>, so the game doesn't remove them again (250 m without the plugin).</summary>
		public int RedeployRangeMeters = 250;

		/// <summary>The most crew in one player's squad.</summary>
		public int MaxSquadSize = 4;

		/// <summary>Crew below this share of health seek treatment (the plugin's CareRules default).</summary>
		public int InjuredThresholdPercent = 50;

		/// <summary>How far around its post grid a posted Miner looks for its ore (field jobs; metres).</summary>
		public int MinerAreaMeters = FieldRules.MinerAreaMeters;

		/// <summary>The meal stock a chef keeps for each crew member deployed on its grid group (Phase 12).</summary>
		public int MealsPerCrew = Cooking.MealsPerCrew;

		/// <summary>Remote orders for a base (Phase 14): the delivery fee's share of the goods, in percent ...</summary>
		public int DeliveryFeePercent = Procurement.FeePercent;

		/// <summary>... plus these credits a kilometre to the station.</summary>
		public int DeliveryFeePerKm = Procurement.FeePerKm;

		/// <summary>A delivery takes this many seconds ...</summary>
		public int DeliveryBaseSeconds = Procurement.BaseSeconds;

		/// <summary>... plus a minute for each this many kilometres.</summary>
		public int DeliveryKmPerMinute = Procurement.KmPerMinute;

		/// <summary>Wages, morale and promotion (Phase 15; user, 2026-12-07: on by default, old worlds included).</summary>
		public bool Wages = true;

		/// <summary>With wages on, the hire fee is this share of the offer's price.</summary>
		public int HireFeePercent = Payroll.DefaultHireFeePercent;

		/// <summary>When crew see to their needs (Phase 11).</summary>
		public SurvivalSettings Survival = new SurvivalSettings();

		/// <summary>What each crew member keeps on them (Phase 11).</summary>
		public KitSettings Kit = new KitSettings();

		/// <summary>Radio lines by kind (user, 2026-11-26: a switch per category, on by default).</summary>
		public bool ChatGreetings = true;
		public bool ChatBanter = true;
		public bool ChatWorkReports = true;

		/// <summary>Test only: accept <see cref="TestHooks"/> messages from code in the server process (SE
		/// Offline-Server scenarios). Off by default; never needed in play.</summary>
		public bool ScenarioHooks;

		/// <summary>Models besides the NPC suits that wear the tiers' vanilla skins: the mod gives their bodies the NPC
		/// skin component their containers lack. Other models keep their own look (a skin rolled for them is skipped).
		/// Filled by <see cref="Validate"/>.</summary>
		[XmlArrayItem("Model")]
		public List<string> SkinModels = new List<string>();

		/// <summary>Character names whose radio lines are a woman's though their definition doesn't say so (another
		/// mod's female model on its own animation controller, say). Usually empty: female controllers, model files and
		/// names are recognised (<see cref="Looks.GenderOf(string, string, string, string, ICollection{string})"/>).</summary>
		[XmlArrayItem("Model")]
		public List<string> FemaleModels = new List<string>();

		/// <summary>The drinks and snacks crew buy and keep for their breaks, by item subtype (mod compatibility: a mod's
		/// soda counts once named here). Empty: the vanilla three (<see cref="Morale.DefaultTreats"/>).</summary>
		[XmlArrayItem("Subtype")]
		public List<string> Treats = new List<string>();

		/// <summary>Block subtypes that are kitchens though their names don't say so (mod compatibility). Usually empty:
		/// a block named Kitchen and an assembler that makes meals are kitchens already.</summary>
		[XmlArrayItem("Subtype")]
		public List<string> KitchenBlocks = new List<string>();

		/// <summary>The roles and their tiers. Empty until <see cref="Validate"/> fills in the defaults, because the
		/// serializer adds to a list it finds filled.</summary>
		[XmlArrayItem("Role")]
		public List<RoleSettings> Roles = new List<RoleSettings>();

		/// <summary>Settings with every default, roles included.</summary>
		public static Settings Defaults()
		{
			var s = new Settings();
			s.Validate(null);
			return s;
		}

		/// <summary>Resets every out-of-range value to its default, adding one warning for each, and gives every role
		/// an entry with at least one tier, in role order.</summary>
		public void Validate(List<string> warnings)
		{
			var d = new Settings();
			PriceVariancePercent = Range("PriceVariancePercent", PriceVariancePercent, 0, 90, d.PriceVariancePercent, warnings);
			OffersPerStation = Range("OffersPerStation", OffersPerStation, 0, 10, d.OffersPerStation, warnings);
			OfferRefreshMinutes = Range("OfferRefreshMinutes", OfferRefreshMinutes, 1, 10080, d.OfferRefreshMinutes, warnings);
			MaxCrewPerFaction = Range("MaxCrewPerFaction", MaxCrewPerFaction, 0, 1000, d.MaxCrewPerFaction, warnings);
			MaxAssignedPerGrid = Range("MaxAssignedPerGrid", MaxAssignedPerGrid, 0, 100, d.MaxAssignedPerGrid, warnings);
			MaxSquadSize = Range("MaxSquadSize", MaxSquadSize, 0, 20, d.MaxSquadSize, warnings);
			InjuredThresholdPercent = Range("InjuredThresholdPercent", InjuredThresholdPercent, 1, 99, d.InjuredThresholdPercent, warnings);
			MinerAreaMeters = Range("MinerAreaMeters", MinerAreaMeters, 20, 500, d.MinerAreaMeters, warnings);
			MealsPerCrew = Range("MealsPerCrew", MealsPerCrew, 0, 100, d.MealsPerCrew, warnings);
			DeliveryFeePercent = Range("DeliveryFeePercent", DeliveryFeePercent, 0, 100, d.DeliveryFeePercent, warnings);
			DeliveryFeePerKm = Range("DeliveryFeePerKm", DeliveryFeePerKm, 0, 10000, d.DeliveryFeePerKm, warnings);
			DeliveryBaseSeconds = Range("DeliveryBaseSeconds", DeliveryBaseSeconds, 0, 86400, d.DeliveryBaseSeconds, warnings);
			DeliveryKmPerMinute = Range("DeliveryKmPerMinute", DeliveryKmPerMinute, 1, 1000000, d.DeliveryKmPerMinute, warnings);
			HireFeePercent = Range("HireFeePercent", HireFeePercent, 0, 100, d.HireFeePercent, warnings);
			if (Survival == null)
				Survival = new SurvivalSettings();
			Survival.Validate(warnings);
			if (Kit == null)
				Kit = new KitSettings();
			Kit.Validate(warnings);

			// The game removes bots once every player is over 1 km away, and a bot roams up to 100 m from its post.
			RedeployRangeMeters = Range("RedeployRangeMeters", RedeployRangeMeters, MinRedeployRangeMeters, BotRemoval.MaxRangeMeters, d.RedeployRangeMeters, warnings);
			ChatMessageSet = (ChatMessageSet ?? string.Empty).Trim();
			SkinModels = Names(SkinModels);
			FemaleModels = Names(FemaleModels ?? new List<string>());
			Treats = Names(Treats);
			KitchenBlocks = Names(KitchenBlocks);
			if (Treats.Count == 0)
				Treats = new List<string>(Morale.DefaultTreats);
			if (SkinModels.Count == 0)
				SkinModels = Looks.DefaultSkinModels();
			ValidateRoles(warnings);
		}

		/// <summary>The role's entry (after <see cref="Validate"/> every role has one).</summary>
		public RoleSettings Role(CrewRole role)
		{
			string name = role.ToString();
			foreach (var r in Roles)
			{
				if (string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))
					return r;
			}

			return RoleSettings.Default(role);
		}

		/// <summary>A tier of the role; an index past its tiers gives the nearest one.</summary>
		public TierSettings Tier(CrewRole role, int tier)
		{
			var tiers = Role(role).Tiers;
			if (tiers.Count == 0)
				return RoleSettings.Default(role).Tiers[0];
			return tiers[Math.Max(0, Math.Min(tiers.Count - 1, tier))];
		}

		/// <summary>A tier's daily wage: its own, else 1% of its price (Phase 15).</summary>
		public int WageOf(CrewRole role, int tier)
		{
			var t = Tier(role, tier);
			return t.Wage >= 0 ? t.Wage : Payroll.DefaultWage(t.Price);
		}

		/// <summary>The days of experience that earn promotion into a tier (0 for the first).</summary>
		public int ExperienceFor(CrewRole role, int tier)
		{
			if (tier <= 0)
				return 0;
			var t = Tier(role, tier);
			return t.ExperienceDays >= 0 ? t.ExperienceDays : Promotion.DefaultExperienceDays(tier);
		}

		/// <summary>How many tiers the role has.</summary>
		public int TierCount(CrewRole role)
		{
			int n = Role(role).Tiers.Count;
			return n > 0 ? n : 1;
		}

		/// <summary>A price for one offer: the tier's fee moved by up to the variance, rounded to 100 credits.</summary>
		public int RollPrice(int basePrice, Random rng)
		{
			double spread = PriceVariancePercent / 100.0;
			double factor = 1.0 + (((rng.NextDouble() * 2.0) - 1.0) * spread);
			long price = (long)Math.Round(basePrice * factor / 100.0) * 100L;
			if (price < 0)
				price = 0;
			return price > int.MaxValue ? int.MaxValue : (int)price;
		}

		internal static int Range(string name, int value, int min, int max, int fallback, List<string> warnings)
		{
			if (value >= min && value <= max)
				return value;
			Warn(warnings, name + " " + value + " is outside " + min + "-" + max + "; using " + fallback + ".");
			return fallback;
		}

		/// <summary>The list's names, trimmed, without empty ones.</summary>
		private static List<string> Names(List<string> given)
		{
			var list = new List<string>();
			if (given == null)
				return list;
			foreach (var n in given)
			{
				if (!string.IsNullOrWhiteSpace(n))
					list.Add(n.Trim());
			}

			return list;
		}

		private static void Warn(List<string> warnings, string text)
		{
			if (warnings != null)
				warnings.Add("Settings.xml: " + text);
		}

		private static void ValidateRole(CrewRole role, RoleSettings r, List<string> warnings)
		{
			var d = RoleSettings.Default(role);
			string at = "Role " + role + ": ";
			r.Name = role.ToString();
			r.OfferWeight = Range(at + "OfferWeight", r.OfferWeight, 0, 1000, d.OfferWeight, warnings);
			r.MaxPerFaction = Range(at + "MaxPerFaction", r.MaxPerFaction, 0, 1000, d.MaxPerFaction, warnings);
			r.MaxPerGrid = Range(at + "MaxPerGrid", r.MaxPerGrid, 0, 100, d.MaxPerGrid, warnings);
			// A role listed without tiers (say, only to switch it off) gets the default tiers.
			if (r.Tiers == null || r.Tiers.Count == 0)
				r.Tiers = d.Tiers;

			r.Tiers.RemoveAll(t => t == null);
			if (r.Tiers.Count > MaxTiers)
			{
				Warn(warnings, at + r.Tiers.Count + " tiers; keeping the first " + MaxTiers + ".");
				r.Tiers.RemoveRange(MaxTiers, r.Tiers.Count - MaxTiers);
			}

			for (int i = 0; i < r.Tiers.Count; i++)
			{
				var t = r.Tiers[i];
				var dt = d.Tiers[Math.Min(i, d.Tiers.Count - 1)];
				string ta = at + "tier " + (i + 1) + " ";
				t.Name = string.IsNullOrWhiteSpace(t.Name) ? dt.Name : t.Name.Trim();
				t.Price = Range(ta + "Price", t.Price, 0, int.MaxValue, dt.Price, warnings);
				t.OfferWeight = Range(ta + "OfferWeight", t.OfferWeight, 0, 1000, dt.OfferWeight, warnings);
				t.Wage = Range(ta + "Wage", t.Wage, -1, int.MaxValue, -1, warnings);
				t.ExperienceDays = Range(ta + "ExperienceDays", t.ExperienceDays, -1, 100000, -1, warnings);
				t.Carry = Range(ta + "Carry", t.Carry, 0, 1000, dt.Carry, warnings);
				t.MaxSpeed = Range(ta + "MaxSpeed", t.MaxSpeed, 0, 1000, dt.MaxSpeed, warnings);
				t.CookSpeedPercent = Range(ta + "CookSpeedPercent", t.CookSpeedPercent, 10, 1000, dt.CookSpeedPercent, warnings);
				t.Plots = Range(ta + "Plots", t.Plots, 0, 1000, dt.Plots, warnings);
				t.GrowthPercent = Range(ta + "GrowthPercent", t.GrowthPercent, 10, 1000, dt.GrowthPercent, warnings);
				t.BonusYield = Range(ta + "BonusYield", t.BonusYield, 0, 100, dt.BonusYield, warnings);
				t.ForageMultiplier = Range(ta + "ForageMultiplier", t.ForageMultiplier, 1, 100, dt.ForageMultiplier, warnings);
				t.ForageMeters = Range(ta + "ForageMeters", t.ForageMeters, 0, 1000, dt.ForageMeters, warnings);
				t.HagglePercent = Range(ta + "HagglePercent", t.HagglePercent, 0, 50, dt.HagglePercent, warnings);
				t.ContractBonusPercent = Range(ta + "ContractBonusPercent", t.ContractBonusPercent, 0, 500, dt.ContractBonusPercent, warnings);
				t.StationsCompared = Range(ta + "StationsCompared", t.StationsCompared, -1, 1000, dt.StationsCompared, warnings);
				t.MinHealth = Range(ta + "MinHealth", t.MinHealth, 0, 100000, dt.MinHealth, warnings);
				t.MaxHealth = Range(ta + "MaxHealth", t.MaxHealth, 0, 100000, dt.MaxHealth, warnings);
				if (t.MaxHealth != 0 && t.MaxHealth < t.MinHealth)
				{
					Warn(warnings, ta + "MaxHealth " + t.MaxHealth + " is below MinHealth " + t.MinHealth + "; no upper limit.");
					t.MaxHealth = 0;
				}

				if (string.IsNullOrWhiteSpace(t.BotSubtype))
				{
					Warn(warnings, ta + "BotSubtype may not be empty; using " + dt.BotSubtype + ".");
					t.BotSubtype = dt.BotSubtype;
				}

				t.BotSubtype = t.BotSubtype.Trim();
				t.WeaponsContainer = (t.WeaponsContainer ?? string.Empty).Trim();

				// Phase 4 files name the old single bot and vanilla loadouts: still the defaults, so take the new ones.
				if (t.BotSubtype == BotSubtypes.Phase4 && t.BotSubtype != dt.BotSubtype)
				{
					Warn(warnings, ta + "BotSubtype " + t.BotSubtype + " was the old default; using " + dt.BotSubtype + ".");
					t.BotSubtype = dt.BotSubtype;
				}

				if (t.WeaponsContainer == Loadouts.Phase4Default(role, i) && t.WeaponsContainer != dt.WeaponsContainer)
				{
					Warn(warnings, ta + "WeaponsContainer " + t.WeaponsContainer + " was the old default; using " + dt.WeaponsContainer + ".");
					t.WeaponsContainer = dt.WeaponsContainer;
				}
				t.Tool = (t.Tool ?? string.Empty).Trim();
				t.FieldTool = (t.FieldTool ?? string.Empty).Trim();
				if (t.FieldTool.Length == 0 && dt.FieldTool.Length > 0)
				{
					// Files from before field jobs: an engineer gets its tier's grinder for salvage.
					Warn(warnings, ta + "has no FieldTool; using " + dt.FieldTool + ".");
					t.FieldTool = dt.FieldTool;
				}

				// Files from before skins (Phase 6) have no lists: take the tier's defaults.
				t.Models = Names(t.Models);
				t.Skins = Names(t.Skins);
				if (t.Models.Count == 0)
				{
					Warn(warnings, ta + "has no Models; using the defaults.");
					t.Models = new List<string>(dt.Models);
				}

				if (t.Skins.Count == 0)
				{
					Warn(warnings, ta + "has no Skins; using the defaults (" + Looks.NoSkin + " for none).");
					t.Skins = new List<string>(dt.Skins);
				}
			}
		}

		private void ValidateRoles(List<string> warnings)
		{
			var given = Roles ?? new List<RoleSettings>();
			var ordered = new List<RoleSettings>();
			for (int i = 0; i < CrewRoles.Count; i++)
			{
				var role = (CrewRole)i;
				RoleSettings found = null;
				foreach (var r in given)
				{
					if (r != null && string.Equals((r.Name ?? string.Empty).Trim(), role.ToString(), StringComparison.OrdinalIgnoreCase))
					{
						if (found == null)
							found = r;
						else
							Warn(warnings, "Role " + role + " is listed twice; using the first.");
					}
				}

				if (found == null)
				{
					// A fresh file has no roles yet; only warn when the file lists some but not this one.
					if (given.Count > 0)
						Warn(warnings, "Role " + role + " is missing; using its defaults.");
					found = RoleSettings.Default(role);
				}

				ValidateRole(role, found, warnings);
				ordered.Add(found);
			}

			foreach (var r in given)
			{
				CrewRole parsed;
				if (r != null && !CrewRoles.TryParse((r.Name ?? string.Empty).Trim(), out parsed))
					Warn(warnings, "Role '" + r.Name + "' is not a role; it is ignored.");
			}

			Roles = ordered;
		}
	}
}
