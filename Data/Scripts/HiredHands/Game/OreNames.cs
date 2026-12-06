using System;
using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.Definitions;

namespace HiredHands.Game
{
	/// <summary>The ores the loaded voxel materials give (their MinedOre names), vanilla first in
	/// <see cref="FieldRules.Ores"/> order, then mods' ores. The server checks orders against it; the client's crew screen
	/// offers it.</summary>
	public static class OreNames
	{
		/// <summary>Read fresh each time (a dozen definitions), so a world loaded with other mods gets its own.</summary>
		public static List<string> Known()
		{
			var mined = new List<string>();
			try
			{
				foreach (var d in MyDefinitionManager.Static.GetVoxelMaterialDefinitions())
				{
					if (d != null && !string.IsNullOrEmpty(d.MinedOre) && !Contains(mined, d.MinedOre))
						mined.Add(d.MinedOre);
				}
			}
			catch (Exception e)
			{
				Log.Error("OreNames.Known", e);
			}

			var known = new List<string>();
			foreach (string ore in FieldRules.Ores)
			{
				if (Contains(mined, ore))
					known.Add(ore);
			}

			foreach (string ore in mined)
			{
				if (!Contains(known, ore))
					known.Add(ore);
			}

			return known.Count > 0 ? known : new List<string>(FieldRules.Ores);
		}

		private static bool Contains(List<string> list, string name)
		{
			foreach (string s in list)
			{
				if (string.Equals(s, name, StringComparison.OrdinalIgnoreCase))
					return true;
			}

			return false;
		}
	}
}
