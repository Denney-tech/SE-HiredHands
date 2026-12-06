using System;
using System.Collections.Generic;
using HiredHands.Core;
using HiredHands.Game.Server;
using Sandbox.Definitions;

namespace HiredHands.Game
{
	/// <summary>The meals the loaded recipes make (<see cref="Cooking.MealName"/>): every blueprint whose one result is
	/// food that doesn't hurt, so mods' recipes count (Phase 12). The server checks a chef's meal against it; the
	/// client's crew screen offers it.</summary>
	public static class MealNames
	{
		/// <summary>Read fresh each time, so a world loaded with other mods gets its own.</summary>
		public static List<string> Known()
		{
			var names = new List<string>();
			try
			{
				foreach (var b in MyDefinitionManager.Static.GetBlueprintDefinitions())
				{
					if (b == null || b.Results == null || b.Results.Length != 1 || b.Prerequisites == null || b.Prerequisites.Length == 0)
						continue;
					var id = b.Results[0].Id;
					if (Cooking.Value(CrewBody.EffectOf(id)) <= 0)
						continue;
					string name = Cooking.MealName(id.SubtypeName);
					if (!Contains(names, name))
						names.Add(name);
				}
			}
			catch (Exception e)
			{
				Log.Error("MealNames.Known", e);
			}

			names.Sort(StringComparer.OrdinalIgnoreCase);
			return names;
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
