using System;
using System.Collections.Generic;
using Sandbox.Definitions;

namespace HiredHands.Game
{
	/// <summary>The loaded physical items a broker can be told to want or sell (Phase 14): pairs of the definition id
	/// text ("MyObjectBuilder_Ingot/Iron") and the name the game shows, mods' items too.</summary>
	public static class ItemNames
	{
		/// <summary>Read fresh each time, so a world loaded with other mods gets its own.</summary>
		public static List<KeyValuePair<string, string>> Known()
		{
			var items = new List<KeyValuePair<string, string>>();
			try
			{
				foreach (var d in MyDefinitionManager.Static.GetPhysicalItemDefinitions())
				{
					if (d == null || !d.Public)
						continue;
					items.Add(new KeyValuePair<string, string>(d.Id.ToString(), d.DisplayNameText ?? d.Id.SubtypeName));
				}
			}
			catch (Exception e)
			{
				Log.Error("ItemNames.Known", e);
			}

			return items;
		}
	}
}
