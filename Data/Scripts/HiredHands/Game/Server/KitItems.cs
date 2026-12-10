using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.Definitions;
using VRage.Game;
using VRage.ObjectBuilders;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// The kit items the game has loaded, known by what they do (mod compatibility, 2026-12-09; the plugin keeps its own
	/// copy): consumables by their main benefit, bottles by their gas (<see cref="KitKinds"/>), so a modded medkit
	/// counts and a medic's starting kits come from whatever medkit is loaded.
	/// </summary>
	public static class KitItems
	{
		private static readonly Dictionary<string, List<MyDefinitionId>> Picks = new Dictionary<string, List<MyDefinitionId>>();

		private static List<KitCandidate> s_loaded;

		private static Dictionary<MyDefinitionId, KitCandidate> s_byId;

		public static void Clear()
		{
			s_loaded = null;
			s_byId = null;
			Picks.Clear();
		}

		/// <summary>The item to stock for a kit: the vanilla one when loaded, else the best per litre. Null: none.</summary>
		public static MyDefinitionId? Id(KitItem kind, string fuelGas = null)
		{
			var all = Ranked(kind, fuelGas);
			return all.Count == 0 ? (MyDefinitionId?)null : all[0];
		}

		/// <summary>Every loaded item of a kit's kind, best first (<see cref="KitKinds.Ranked"/>).</summary>
		public static List<MyDefinitionId> Ranked(KitItem kind, string fuelGas = null)
		{
			string key = kind + "|" + fuelGas;
			List<MyDefinitionId> ids;
			if (!Picks.TryGetValue(key, out ids))
			{
				Load();
				ids = new List<MyDefinitionId>();
				foreach (var s in KitKinds.Ranked(kind, s_loaded, fuelGas))
				{
					MyDefinitionId id;
					if (MyDefinitionId.TryParse(s, out id))
						ids.Add(id);
				}

				Picks[key] = ids;
			}

			return ids;
		}

		/// <summary>Whether an item is of a kit's kind (a bottle by its gas; a meal must not hurt).</summary>
		public static bool Is(KitItem kind, MyDefinitionId id, string fuelGas = null)
		{
			Load();
			KitCandidate c;
			return s_byId.TryGetValue(id, out c) && KitKinds.Is(kind, c, fuelGas);
		}

		private static void Load()
		{
			if (s_loaded != null)
				return;
			s_loaded = new List<KitCandidate>();
			s_byId = new Dictionary<MyDefinitionId, KitCandidate>();
			foreach (var d in MyDefinitionManager.Static.GetPhysicalItemDefinitions())
			{
				KitCandidate c = null;
				var bottle = d as MyOxygenContainerDefinition;
				if (bottle != null)
					c = new KitCandidate { Gas = bottle.StoredGasId.SubtypeName, Capacity = bottle.Capacity };
				else if (d is MyConsumableItemDefinition && d.Id.TypeId == typeof(MyObjectBuilder_ConsumableItem))
					c = new KitCandidate { Effect = CrewBody.EffectOf(d.Id) };
				if (c == null)
					continue;
				c.Id = d.Id.ToString();
				c.Vanilla = d.Context == null || d.Context.IsBaseGame;
				c.Volume = d.Volume * 1000;
				s_byId[d.Id] = c;
				if (d.Public && d.Enabled)
					s_loaded.Add(c);
			}
		}
	}
}
