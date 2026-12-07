namespace HiredHands.Core
{
	/// <summary>The mod's chat commands: "/hh" followed by a command word, any case.</summary>
	public static class ChatCommands
	{
		public const string Prefix = "/hh";

		/// <summary>Ask the faction's quartermasters for magazines, kits and food.</summary>
		public const string Supply = "supply";

		public const string Squad = "squad";
		public const string StandDown = "standdown";

		/// <summary>Stand the escort down (Phase 7b); the words in between may be any whitespace.</summary>
		public const string StandDownEscort = "standdown escort";

		/// <summary>Fly or drive to a GPS marker (Phase 8): "fly", the marker's name, and an optional speed in m/s.</summary>
		public const string Fly = "fly";

		/// <summary>Stop the vehicle you sit aboard.</summary>
		public const string Stop = "stop";

		/// <summary>The squad gets out of its vehicles, pilots too.</summary>
		public const string Disembark = "disembark";

		/// <summary>Field jobs (user, 2026-11-28): "mine" and an optional ore, "salvage" (what you aim at), "explore".</summary>
		public const string Mine = "mine";

		/// <summary>"cook" and an optional meal: what the chefs posted where you aim cook (Phase 12).</summary>
		public const string Cook = "cook";

		/// <summary>"plant" and an optional crop: what the farmers posted where you aim plant (Phase 13).</summary>
		public const string Plant = "plant";

		/// <summary>The broker's words (Phase 14): "broker" (authority and cap), "want" (wish list), "sell" (sell list),
		/// "deal yes" / "deal no" (answer a proposed deal).</summary>
		public const string Broker = "broker";

		public const string Want = "want";

		public const string Sell = "sell";

		public const string Deal = "deal";

		/// <summary>Phase 15: the crew ledger.</summary>
		public const string Ledger = "ledger";

		public const string Help = "Hired Hands commands: /hh supply (ask your quartermasters for magazines, kits and food); " +
			"/hh follow, hold, attack (what you aim at; your escort attacks too), regroup (your squad's orders); " +
			"/hh standdown (send your squad back), /hh standdown escort (send your escort back); /hh squad (who's with you); " +
			"/hh fly <GPS name> [speed] (your pilot flies or drives the vehicle you're aboard there), /hh stop, /hh disembark (everyone out, pilots too); " +
			"/hh mine [ore] (where you aim), /hh salvage (the wreck you aim at), /hh explore (scout around you), /hh forage (farmers hunt and gather where you aim); " +
			"/hh cook [meal] (the chefs posted where you aim; no meal: back to their menu); " +
			"/hh plant [crop] (the farmers posted where you aim; no crop: balanced); " +
			"/hh broker [<category> off|ask|auto | contracts|trade off|ask|auto | cap <credits> | off] (your squad's brokers, else those posted where you aim), " +
			"/hh want [item [N] | remove item | clear] (N: the stock to keep), /hh sell [item [keep N] | remove item | clear], /hh deal yes|no (a deal or a raise), /hh ledger (what crew cost and earned). " +
			"Order keys: Ctrl+Alt+F, H, A, R, M, G, E, B (see /hh keys).";

		public const string Keys = "keys";

		/// <summary>The squad order a command word gives, or <see cref="SquadOrder.None"/> when it isn't one.</summary>
		public static SquadOrder OrderOf(string command)
		{
			switch (command)
			{
				case "follow":
					return SquadOrder.Follow;
				case "hold":
					return SquadOrder.Hold;
				case "attack":
					return SquadOrder.Attack;
				case "regroup":
					return SquadOrder.Regroup;
				case "salvage":
					return SquadOrder.Salvage;
				case "explore":
					return SquadOrder.Explore;
				case "forage":
					return SquadOrder.Forage;
				default:
					return SquadOrder.None;
			}
		}

		/// <summary>"cook" or "cook chili": true for either, <paramref name="meal"/> the words after "cook" (empty for none).</summary>
		public static bool TryParseCook(string command, out string meal)
		{
			meal = null;
			if (command == Cook)
			{
				meal = string.Empty;
				return true;
			}

			if (command == null || !command.StartsWith(Cook + " ", System.StringComparison.Ordinal))
				return false;
			meal = command.Substring(Cook.Length + 1).Trim();
			return true;
		}

		/// <summary>"<paramref name="word"/>" alone or followed by words: true for either, <paramref name="rest"/> the words
		/// after it (empty for none).</summary>
		public static bool TryParseWord(string command, string word, out string rest)
		{
			rest = null;
			if (command == word)
			{
				rest = string.Empty;
				return true;
			}

			if (command == null || !command.StartsWith(word + " ", System.StringComparison.Ordinal))
				return false;
			rest = command.Substring(word.Length + 1).Trim();
			return true;
		}

		/// <summary>"plant" or "plant grain": true for either, <paramref name="crop"/> the words after "plant" (empty for none).</summary>
		public static bool TryParsePlant(string command, out string crop)
		{
			crop = null;
			if (command == Plant)
			{
				crop = string.Empty;
				return true;
			}

			if (command == null || !command.StartsWith(Plant + " ", System.StringComparison.Ordinal))
				return false;
			crop = command.Substring(Plant.Length + 1).Trim();
			return true;
		}

		/// <summary>"mine" or "mine iron": true for either, <paramref name="ore"/> the words after "mine" (empty for none).</summary>
		public static bool TryParseMine(string command, out string ore)
		{
			ore = null;
			if (command == Mine)
			{
				ore = string.Empty;
				return true;
			}

			if (command == null || !command.StartsWith(Mine + " ", System.StringComparison.Ordinal))
				return false;
			ore = command.Substring(Mine.Length + 1).Trim();
			return true;
		}

		/// <summary>
		/// Splits "fly Marker name 40" into the marker's name and the speed (m/s; 0 when not given). The speed is the last
		/// word when it is a whole number and something comes before it; false with no name.
		/// </summary>
		public static bool TryParseFly(string command, out string marker, out int speed)
		{
			marker = null;
			speed = 0;
			if (command == null || !command.StartsWith(Fly + " ", System.StringComparison.Ordinal))
				return false;
			var rest = command.Substring(Fly.Length + 1).Trim();
			int space = rest.LastIndexOf(' ');
			int n;
			if (space > 0 && int.TryParse(rest.Substring(space + 1), out n) && n > 0)
			{
				speed = n;
				rest = rest.Substring(0, space).Trim();
			}

			marker = rest;
			return marker.Length > 0;
		}

		/// <summary>Whether the text is a Hired Hands command; <paramref name="command"/> is its word in lower case
		/// (empty for a bare "/hh").</summary>
		public static bool TryParse(string text, out string command)
		{
			command = null;
			if (text == null)
				return false;
			var t = text.Trim();
			if (t.Length < Prefix.Length || string.Compare(t, 0, Prefix, 0, Prefix.Length, System.StringComparison.OrdinalIgnoreCase) != 0)
				return false;
			if (t.Length > Prefix.Length && !char.IsWhiteSpace(t[Prefix.Length]))
				return false; // "/hhx" is someone else's
			command = string.Join(" ", t.Substring(Prefix.Length).Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
			return true;
		}
	}
}
