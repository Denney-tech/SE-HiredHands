using System;

namespace HiredHands.Core
{
	/// <summary>Call-sign style names for offers: "Given 'Callsign' Family".</summary>
	public static class NameGenerator
	{
		private static readonly string[] Given =
		{
			"Ada", "Bram", "Cass", "Dov", "Elin", "Faro", "Greta", "Hale", "Ines", "Jory", "Kaia", "Lev", "Mira",
			"Nils", "Oona", "Pax", "Quill", "Rhea", "Soren", "Tamsin", "Ugo", "Vesna", "Wren", "Xan", "Yara", "Zev",
		};

		private static readonly string[] Callsigns =
		{
			"Anvil", "Ash", "Brick", "Cinder", "Comet", "Dagger", "Flint", "Gauss", "Hex", "Ion", "Jolt", "Keel",
			"Lantern", "Magpie", "Nova", "Onyx", "Piston", "Quartz", "Rivet", "Slag", "Torque", "Umbra", "Vector",
			"Whisper", "Yarrow", "Zero",
		};

		private static readonly string[] Family =
		{
			"Adebayo", "Brandt", "Castell", "Drozd", "Eriksen", "Fujita", "Grau", "Halloran", "Ivanova", "Jaramillo",
			"Kowal", "Lindqvist", "Moreau", "Nakamura", "Okafor", "Petrov", "Quist", "Rasmussen", "Sato", "Takeda",
			"Ueda", "Varga", "Weber", "Xu", "Yilmaz", "Zielinski",
		};

		public static string Next(Random rng)
		{
			return Given[rng.Next(Given.Length)] + " '" + Callsigns[rng.Next(Callsigns.Length)] + "' " +
				   Family[rng.Next(Family.Length)];
		}

		/// <summary>A name <paramref name="taken"/> rejects at most a few times, then a numbered fallback.</summary>
		public static string NextUnique(Random rng, Func<string, bool> taken)
		{
			for (int i = 0; i < 20; i++)
			{
				string name = Next(rng);
				if (!taken(name))
					return name;
			}

			for (int n = 2; ; n++)
			{
				string name = Next(rng) + " " + n;
				if (!taken(name))
					return name;
			}
		}
	}
}
