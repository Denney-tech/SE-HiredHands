using System;
using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.Definitions;

namespace HiredHands.Game
{
	/// <summary>The crops the loaded seeds grow, by the seed's subtype (Fruit, Grain, Mushrooms, Vegetables; mods' seeds
	/// too; <see cref="Farming.Matches"/> takes the seed's or the produce's name). The server checks a farmer's crop
	/// against it; the client's crew screen offers it (Phase 13).</summary>
	public static class CropNames
	{
		private const string SeedType = "MyObjectBuilder_SeedItem";

		/// <summary>Read fresh each time, so a world loaded with other mods gets its own.</summary>
		public static List<string> Known()
		{
			var names = new List<string>();
			try
			{
				foreach (var d in MyDefinitionManager.Static.GetPhysicalItemDefinitions())
				{
					if (d == null || d.Id.TypeId.ToString() != SeedType)
						continue;
					string name = d.Id.SubtypeName;
					if (!string.IsNullOrEmpty(name) && !names.Exists(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
						names.Add(name);
				}
			}
			catch (Exception e)
			{
				Log.Error("CropNames.Known", e);
			}

			names.Sort(StringComparer.OrdinalIgnoreCase);
			return names;
		}
	}
}
