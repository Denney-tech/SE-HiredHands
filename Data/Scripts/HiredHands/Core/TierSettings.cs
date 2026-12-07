using System.Collections.Generic;
using System.Xml.Serialization;

namespace HiredHands.Core
{
	/// <summary>
	/// One tier of a role in Settings.xml: what it costs, how often it is offered, and what the crew member gets. The
	/// fields a role doesn't use are ignored (a medic's Tool, a guard's Carry).
	/// </summary>
	public class TierSettings
	{
		public string Name = string.Empty;

		/// <summary>The fee in credits, before the global price variance (with wages on, the hire fee is
		/// <see cref="Settings.HireFeePercent"/> of it).</summary>
		public int Price;

		/// <summary>The daily wage in credits (Phase 15); -1: 1% of <see cref="Price"/> (user, 2026-12-07).</summary>
		public int Wage = -1;

		/// <summary>Days of experience a crew member needs to be promoted into this tier; -1: the default for its place
		/// (<see cref="Promotion.DefaultExperienceDays"/>).</summary>
		public int ExperienceDays = -1;

		/// <summary>How likely this tier is among the role's offers, relative to its other tiers.</summary>
		public int OfferWeight = 1;

		/// <summary>The bot definition (HumanoidBot subtype) to spawn: the mod's HH_Crew, HH_CrewArmored or HH_CrewHeavy
		/// by default (without the plugin, its "_Vanilla" twin).</summary>
		public string BotSubtype = BotSubtypes.Crew;

		/// <summary>The weapons the bot spawns with (a container type); empty for none.</summary>
		public string WeaponsContainer = Loadouts.Sidearm;

		/// <summary>The role's tool, a physical item subtype: an engineer's hand welder.</summary>
		public string Tool = string.Empty;

		/// <summary>A second hand tool for field jobs: an engineer's angle grinder (the item's subtype, as Tool).</summary>
		public string FieldTool = string.Empty;

		/// <summary>How much the role carries: a medic's medkits, a quartermaster's jobs per trip.</summary>
		public int Carry;

		/// <summary>A pilot's speed limit in m/s.</summary>
		public int MaxSpeed;

		/// <summary>A chef's cooking speed at a kitchen, as a share of a Food Processor's (100: the same).</summary>
		public int CookSpeedPercent = 100;

		/// <summary>The top tier plans: a chef the menu (what gets the most meals out of the stores, rather than the best
		/// meal it can make now, <see cref="Cooking.Pick"/>), a farmer the crops and their seeds (<see cref="Farming"/>), a
		/// broker private deals with a station (<see cref="Brokerage.ArrangedReward"/>).</summary>
		public bool Plans;

		/// <summary>A farmer's plots: how many it tends.</summary>
		public int Plots;

		/// <summary>How fast the crops a farmer tends grow, as a share of the game's pace (100: the same).</summary>
		public int GrowthPercent = 100;

		/// <summary>Produce a farmer gets per harvest on top of the game's roll.</summary>
		public int BonusYield;

		/// <summary>What a farmer's hunting and gathering gives, as a multiple of a player's: the produce of a wild bush
		/// and the meat of a kill (1: the same).</summary>
		public int ForageMultiplier = 1;

		/// <summary>How far from the forage order's point a farmer hunts and gathers (0: the field work area).</summary>
		public int ForageMeters;

		/// <summary>A broker's haggling: the share it takes off what it buys and adds to what it sells (Phase 14).</summary>
		public int HagglePercent;

		/// <summary>A broker's contracts: the share it adds to their rewards.</summary>
		public int ContractBonusPercent;

		/// <summary>How many of the faction's visited stations a broker compares prices with (-1: all).</summary>
		public int StationsCompared;

		/// <summary>The character models this tier may wear, by maximum health: from MinHealth to MaxHealth (0: no
		/// upper limit).</summary>
		public int MinHealth;

		public int MaxHealth;

		/// <summary>The character models (definition names) a new crew member of this tier is dressed in, one rolled
		/// at hire. Models that aren't loaded, need air or fall outside the health band are skipped, so other mods'
		/// models can be listed and are used only when that mod is loaded. Filled by <see cref="Settings.Validate"/>.</summary>
		[XmlArrayItem("Model")]
		public List<string> Models = new List<string>();

		/// <summary>The vanilla skin sets (Policeman, Miner, ...: their _Suit, _Helmet, _Gloves and _Boots) one of which
		/// is rolled at hire; <see cref="Looks.NoSkin"/> for none. Filled by <see cref="Settings.Validate"/>.</summary>
		[XmlArrayItem("Skin")]
		public List<string> Skins = new List<string>();

		public TierSettings Clone()
		{
			var t = (TierSettings)MemberwiseClone();
			t.Models = new List<string>(Models ?? new List<string>());
			t.Skins = new List<string>(Skins ?? new List<string>());
			return t;
		}
	}
}
