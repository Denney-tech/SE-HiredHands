using System;

namespace HiredHands.Core
{
	/// <summary>
	/// Other crew mods' bots (mod compatibility, user 2026-12-09: interact, don't exclude). Allied ones are crewmates: the
	/// medic heals them, the quartermaster supplies what they use, and our crew greet them, one-sided (none of those mods
	/// has bot-to-bot text), with lines written for each mod. Who is a player: a Steam id's own identity (serial 0;
	/// bots carry the server's id with a higher serial).
	/// </summary>
	public static class OtherCrewRules
	{
		/// <summary>Controllable Crew's mod-storage key on its characters.</summary>
		public const string ControllableCrewStorage = "3C7D5E12-9A48-4B6F-8D21-5E4C0B7A9F33";

		/// <summary>AiEnabled's API channel (RemoteBotAPI: IsBot, GetBotOwnerId, Perform).</summary>
		public const long AiEnabledChannel = 2408831996;

		/// <summary>AiEnabled's NPC factions' description.</summary>
		public const string AiEnabledFaction = "AiEnabled NPC Faction";

		/// <summary>Living Crews' factions: "Crew of &lt;faction&gt;", described "... (Living Crews)".</summary>
		public const string LivingCrewsPrefix = "Crew of ";

		public const string LivingCrewsMark = "(Living Crews)";

		/// <summary>The radio events for greeting each mod's bots (one-sided lines in RadioLines.xml).</summary>
		public const string LivingCrewsEvent = "othercrew-lc";
		public const string ControllableCrewEvent = "othercrew-cc";
		public const string AiEnabledEvent = "othercrew-ae";
		public const string BotEvent = "othercrew-bot";

		/// <summary>The animation an AiEnabled bot is asked to perform after it is greeted: the nearest to an answer.</summary>
		public const string WaveBack = "Wave";

		/// <summary>
		/// Whose a character is: none for a player (it has a Steam id) or one of ours; else Controllable Crew by its
		/// storage mark, AiEnabled by its API or faction, Living Crews by its faction, any other bot otherwise.
		/// </summary>
		public static OtherCrew Classify(bool ours, bool player, bool controllableCrewMark, bool aiEnabledBot, string factionName, string factionDescription)
		{
			if (ours || player)
				return OtherCrew.None;
			if (controllableCrewMark)
				return OtherCrew.ControllableCrew;
			if (aiEnabledBot || Contains(factionDescription, AiEnabledFaction))
				return OtherCrew.AiEnabled;
			if (Contains(factionDescription, LivingCrewsMark) || (factionName != null && factionName.StartsWith(LivingCrewsPrefix, StringComparison.Ordinal)))
				return OtherCrew.LivingCrews;
			return OtherCrew.Bot;
		}

		/// <summary>The radio event for greeting a bot of that mod; empty for none.</summary>
		public static string GreetEvent(OtherCrew kind)
		{
			switch (kind)
			{
				case OtherCrew.LivingCrews: return LivingCrewsEvent;
				case OtherCrew.ControllableCrew: return ControllableCrewEvent;
				case OtherCrew.AiEnabled: return AiEnabledEvent;
				case OtherCrew.Bot: return BotEvent;
				default: return string.Empty;
			}
		}

		/// <summary>Whether a bot is a crewmate: of our faction, or of one the game calls friendly to ours.</summary>
		public static bool Allied(bool sameFaction, bool friendly)
		{
			return sameFaction || friendly;
		}

		private static bool Contains(string text, string part)
		{
			return !string.IsNullOrEmpty(text) && text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
		}
	}
}
