namespace HiredHands.Core
{
	public static class CrewRoles
	{
		public const int Count = 10;

		/// <summary>
		/// Roles whose work needs the server plugin's bot actions. Security guards with the vanilla squad behaviour and the
		/// pilot flies through the grid's own autopilot blocks, so both work without it.
		/// </summary>
		public static bool NeedsPlugin(CrewRole role)
		{
			return role != CrewRole.Security && role != CrewRole.Pilot;
		}

		/// <summary>A stored role number; anything unknown is Security.</summary>
		public static CrewRole FromInt(int value)
		{
			return value >= 0 && value < Count ? (CrewRole)value : CrewRole.Security;
		}

		public static string DisplayName(CrewRole role)
		{
			return role == CrewRole.Security ? "Security Guard" : role.ToString();
		}

		/// <summary>What the role does, for offers and the crew screen.</summary>
		public static string Duty(CrewRole role)
		{
			switch (role)
			{
				case CrewRole.Mercenary:
					return "fights alongside you in your squad and takes your orders";
				case CrewRole.Engineer:
					return "repairs and builds your grids with their own welder, and queues missing parts at an assembler";
				case CrewRole.Medic:
					return "treats your crew and faction with their own medkits";
				case CrewRole.Quartermaster:
					return "keeps your weapons, reactors, generators and people supplied";
				case CrewRole.Pilot:
					return "flies your ship through its AI flight or remote control blocks";
				case CrewRole.Miner:
					return "mines the ore you name with their own hand drill and hauls it to your cargo";
				case CrewRole.Chef:
					return "cooks your crew's meals at a food processor or kitchen and keeps a meal stock";
				case CrewRole.Farmer:
					return "tends your farm plots, harvests and replants them, and brings the produce to your cargo";
				case CrewRole.Broker:
					return "points out bargains at economy stations, and trades and takes contracts for you within the authority you give";
				default:
					return "guards the grid they are posted to";
			}
		}

		public static bool TryParse(string text, out CrewRole role)
		{
			for (int i = 0; i < Count; i++)
			{
				if (string.Equals(((CrewRole)i).ToString(), text, System.StringComparison.OrdinalIgnoreCase))
				{
					role = (CrewRole)i;
					return true;
				}
			}

			role = CrewRole.Security;
			return false;
		}
	}
}
