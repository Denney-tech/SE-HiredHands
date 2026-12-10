using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game.EntityComponents;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ObjectBuilders.ComponentSystem;

namespace HiredHands.Game
{
	/// <summary>
	/// What the game's definitions say about each character model and skin, other mods' included: a model's maximum
	/// health (the character's entity container, its stat component, and the stat named "Health" in it: stats are keyed
	/// by name; a model the chain doesn't resolve counts as the vanilla 100), whether it needs air, its gender, whether
	/// its container carries the NPC skin component, and which parts of a skin set exist.
	/// </summary>
	public static class ModelCatalog
	{
		public const int DefaultHealth = 100;
		public const string HealthStat = "Health";

		private static readonly Dictionary<string, int> s_health = new Dictionary<string, int>();
		private static readonly Dictionary<string, MyCharacterDefinition> s_models = new Dictionary<string, MyCharacterDefinition>();
		private static readonly Dictionary<string, bool> s_air = new Dictionary<string, bool>();
		private static readonly Dictionary<string, List<MyDefinitionId>> s_skins = new Dictionary<string, List<MyDefinitionId>>();

		/// <summary>Settings' FemaleModels, set when the settings load (the server's; empty on clients).</summary>
		public static ICollection<string> FemaleModels { get; set; }

		/// <summary>Maximum health by model name, for the given models.</summary>
		public static Dictionary<string, int> Healths(IEnumerable<string> models)
		{
			var map = new Dictionary<string, int>();
			foreach (var m in models)
			{
				if (!string.IsNullOrEmpty(m))
					map[m] = MaxHealth(m);
			}

			return map;
		}

		/// <summary>The models without a helmet, in a world with oxygen (none without: no one needs air there).</summary>
		public static HashSet<string> Helmetless(IEnumerable<string> models)
		{
			var set = new HashSet<string>();
			if (!MyAPIGateway.Session.SessionSettings.EnableOxygen)
				return set;
			foreach (var m in models)
			{
				if (NeedsOxygen(m))
					set.Add(m);
			}

			return set;
		}

		public static int MaxHealth(string model)
		{
			int health;
			if (string.IsNullOrEmpty(model))
				return DefaultHealth;
			if (s_health.TryGetValue(model, out health))
				return health;
			health = ReadHealth(Find(model));
			s_health[model] = health;
			return health;
		}

		/// <summary>The character definition by its name (the name bot definitions and the medical room use), or null.</summary>
		public static MyCharacterDefinition Find(string model)
		{
			MyCharacterDefinition found;
			if (string.IsNullOrEmpty(model))
				return null;
			if (s_models.TryGetValue(model, out found))
				return found;
			foreach (var c in MyDefinitionManager.Static.Characters)
			{
				if (c != null && c.Name == model)
					found = c;
			}

			s_models[model] = found;
			return found;
		}

		/// <summary>Whether a model starts with its helmet open (the definition's NeedsOxygen seeds the character's
		/// NeedsOxygenFromSuit, MyCharacterOxygenComponent.Init): a bot never closes it, so it would choke in vacuum.
		/// Read from the definition's builder, whose field isn't marked obsolete.</summary>
		public static bool NeedsOxygen(string model)
		{
			bool needs;
			if (string.IsNullOrEmpty(model))
				return false;
			if (s_air.TryGetValue(model, out needs))
				return needs;
			var c = Find(model);
			var builder = c != null ? c.GetObjectBuilder() as MyObjectBuilder_CharacterDefinition : null;
			needs = builder != null && builder.NeedsOxygen;
			s_air[model] = needs;
			return needs;
		}

		/// <summary>The air at or below which the game hurts a body of this model (its PressureLevelForLowDamage); 0 when
		/// the model is unknown.</summary>
		public static double AirDamage(string model)
		{
			var c = Find(model);
			return c != null ? c.PressureLevelForLowDamage : 0;
		}

		/// <summary>The gender radio lines use for a model (see <see cref="Looks.GenderOf"/>); Settings' FemaleModels
		/// (<see cref="FemaleModels"/>) names the women the definition doesn't mark.</summary>
		public static string Gender(MyCharacterDefinition c)
		{
			return c == null ? string.Empty : Looks.GenderOf(c.Gender, c.AnimationController, c.Model, c.Name, FemaleModels);
		}

		/// <summary>Whether the model's own container gives its body the NPC skin component (the NPC suits, the mod's).</summary>
		public static bool HasNpcSkins(string model)
		{
			var c = Find(model);
			MyContainerDefinition container;
			if (c == null || !MyDefinitionManager.Static.TryGetContainerDefinition(c.Id, out container) || container == null)
				return false;
			foreach (var component in container.DefaultComponents)
			{
				if (component != null && component.BuilderType == typeof(MyObjectBuilder_NpcAssetModifierComponent))
					return true;
			}

			return false;
		}

		/// <summary>The parts of a skin set that exist (its _Suit, _Helmet, _Gloves, _Boots asset modifiers).</summary>
		public static List<MyDefinitionId> SkinParts(string set)
		{
			List<MyDefinitionId> parts;
			if (string.IsNullOrEmpty(set))
				return new List<MyDefinitionId>();
			if (s_skins.TryGetValue(set, out parts))
				return parts;
			parts = new List<MyDefinitionId>();
			foreach (var suffix in Looks.SkinParts)
			{
				var id = new MyDefinitionId(typeof(MyObjectBuilder_AssetModifierDefinition), set + suffix);
				if (MyDefinitionManager.Static.GetAssetModifierDefinition(id) != null)
					parts.Add(id);
			}

			s_skins[set] = parts;
			return parts;
		}

		public static bool SkinExists(string set)
		{
			return SkinParts(set).Count > 0;
		}

		private static int ReadHealth(MyCharacterDefinition character)
		{
			MyContainerDefinition container;
			if (character == null || !MyDefinitionManager.Static.TryGetContainerDefinition(character.Id, out container) || container == null)
				return DefaultHealth;
			foreach (var component in container.DefaultComponents)
			{
				if (component == null || !component.SubtypeId.HasValue || component.BuilderType != typeof(MyObjectBuilder_CharacterStatComponent))
					continue;
				MyComponentDefinitionBase definition;
				if (!MyDefinitionManager.Static.TryGetEntityComponentDefinition(new MyDefinitionId(component.BuilderType, component.SubtypeId.Value), out definition))
					continue;
				var stats = definition as MyEntityStatComponentDefinition;
				if (stats == null || stats.Stats == null)
					continue;
				foreach (var id in stats.Stats)
				{
					var stat = MyDefinitionManager.Static.GetDefinition(id) as MyEntityStatDefinition;
					if (stat != null && stat.Name == HealthStat)
						return (int)stat.MaxValue;
				}
			}

			return DefaultHealth;
		}
	}
}
