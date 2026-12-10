using System;
using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game.EntityComponents;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders;
using VRageMath;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// Spawns crew bots through the game's NPC spawner, as the bot definition their role and tier name, wearing the
	/// character model their owner picked.
	/// <para>The spawner takes no model: the bot definition picks one from its weighted BotModels list, and that list
	/// is private once the definition is loaded. So for a definition in the mod's own Bots_HiredHands.sbc the factory
	/// keeps its full object builder and re-initialises the definition with a one-entry BotModels just for the spawn
	/// call, then restores it. Spawning is synchronous on the update thread, so nothing else sees the swap. Each bot
	/// subtype is looked up once, the first time a tier uses it.</para>
	/// <para>Another mod's definition (a tier's BotSubtype may name one) has no builder here, so the server plugin picks
	/// its model instead when it can (<see cref="PluginPicks"/>, mod compatibility 2026-12-09): the factory names the model
	/// just before the spawn call and clears it after (<see cref="PickModel"/>). Without that plugin such a bot wears
	/// whatever its definition rolls.</para>
	/// <para>A definition on the plugin's <see cref="CrewBehavior"/> can't spawn without the plugin (the game's bot factory
	/// knows no such behaviour), so then its <see cref="VanillaSuffix"/> twin on the vanilla combat tree spawns.</para>
	/// </summary>
	public class BotFactory
	{
		public const string ModSbcPath = "Data/Bots_HiredHands.sbc";
		public const string HumanoidSkeleton = "Humanoid";
		public const string CrewBehavior = "HiredHandsCrew";
		public const string VanillaSuffix = "_Vanilla";

		/// <summary>Whether the server plugin picks models for other mods' definitions now.</summary>
		public Func<bool> PluginPicks;

		/// <summary>Tells the plugin the model of the next bot sampled from a definition (empty: clear).</summary>
		public Action<string, string> PickModel;

		private readonly Dictionary<string, BotKind> m_kinds = new Dictionary<string, BotKind>();
		private VRage.Game.MyObjectBuilder_Checkpoint.ModItem m_modItem;
		private string m_chat;

		/// <summary>Character definition names a crew member may wear: every humanoid character in the session,
		/// other mods' included, sorted; models without a helmet too (Phase 16: they breathe the air around them).</summary>
		public static List<string> HumanoidModels()
		{
			var list = new List<string>();
			foreach (var c in MyDefinitionManager.Static.Characters)
			{
				if (c != null && c.Enabled && !string.IsNullOrEmpty(c.Name) && c.Skeleton == HumanoidSkeleton && !list.Contains(c.Name))
					list.Add(c.Name);
			}

			list.Sort(StringComparer.OrdinalIgnoreCase);
			return list;
		}

		public static bool IsHumanoidModel(string model)
		{
			foreach (var c in MyDefinitionManager.Static.Characters)
			{
				if (c != null && c.Name == model)
					return c.Skeleton == HumanoidSkeleton;
			}

			return false;
		}

		/// <summary>
		/// Dresses a new body in a vanilla skin set through the NPC skin component, as the game dresses NPC factions
		/// (MyBotLoadout.ApplyFactionSkin). A body whose container lacks the component gets one when
		/// <paramref name="addComponent"/> (its model is in Settings' SkinModels): the mod's component definition
		/// NpcAssetModifierComponent/Default (Characters_HiredHands.sbc) lets the game rebuild it, skin list and all, at
		/// world load and on clients. Returns the number of parts put on (0: none, or the model keeps its own look).
		/// </summary>
		public static int ApplySkin(IMyCharacter character, string set, bool addComponent)
		{
			if (character == null || !Looks.HasSkin(set))
				return 0;
			var parts = ModelCatalog.SkinParts(set);
			if (parts.Count == 0)
				return 0;
			MyNpcAssetModifierComponent skins;
			if (!character.Components.TryGet(out skins))
			{
				if (!addComponent)
					return 0;
				skins = new MyNpcAssetModifierComponent();
				character.Components.Add(skins);
			}

			int applied = 0;
			foreach (var id in parts)
			{
				if (skins.TryAddAssetModifier(id))
					applied++;
			}

			return applied;
		}

		/// <summary>Puts the role's tools in a new crew member's inventory, after its gun: an engineer's welder or a
		/// miner's hand drill (the tier's Tool), the tier's field tool (an engineer's grinder), a medic's medkits (the
		/// tier's Carry). Returns what didn't fit, or null.</summary>
		public static string Equip(IMyCharacter character, CrewRole role, TierSettings tier)
		{
			var inventory = character != null ? character.GetInventory() as IMyInventory : null;
			if (inventory == null)
				return "no inventory";
			if ((role == CrewRole.Engineer || role == CrewRole.Miner) && !string.IsNullOrEmpty(tier.Tool))
			{
				var tool = new MyObjectBuilder_PhysicalGunObject { SubtypeName = tier.Tool };
				if (!inventory.CanItemsBeAdded(1, tool.GetId()))
					return tier.Tool;
				inventory.AddItems(1, tool);
			}

			if (!string.IsNullOrEmpty(tier.FieldTool))
			{
				var tool = new MyObjectBuilder_PhysicalGunObject { SubtypeName = tier.FieldTool };
				if (!inventory.CanItemsBeAdded(1, tool.GetId()))
					return tier.FieldTool;
				inventory.AddItems(1, tool);
			}

			var medkitId = KitItems.Id(KitItem.Medkit);
			if (role == CrewRole.Medic && tier.Carry > 0 && medkitId.HasValue)
			{
				// Whatever medkit is loaded (KitItems): the vanilla one, else a mod's.
				var medkit = (MyObjectBuilder_PhysicalObject)MyObjectBuilderSerializer.CreateNewObject(medkitId.Value);
				if (!inventory.CanItemsBeAdded(tier.Carry, medkitId.Value))
					return tier.Carry + " medkits";
				inventory.AddItems(tier.Carry, medkit);
			}

			return null;
		}

		/// <summary>The hand tools the game has loaded, with their kind and speed (<see cref="ToolChoice"/>).</summary>
		public static List<ToolCandidate> LoadedTools()
		{
			var tools = new List<ToolCandidate>();
			foreach (var d in MyDefinitionManager.Static.GetPhysicalItemDefinitions())
			{
				if (d.Id.TypeId != typeof(MyObjectBuilder_PhysicalGunObject) || !d.Public || !d.Enabled)
					continue;
				var hand = MyDefinitionManager.Static.TryGetHandItemForPhysicalItem(d.Id) as MyEngineerToolBaseDefinition;
				if (hand == null)
					continue;
				string kind = hand.Id.TypeId.ToString().Replace("MyObjectBuilder_", string.Empty).Replace("Definition", string.Empty);
				tools.Add(new ToolCandidate { Subtype = d.Id.SubtypeName, Kind = kind, Speed = hand.SpeedMultiplier });
			}

			return tools;
		}

		/// <summary>Keeps the chat set and logs every tier whose bot subtype is missing, so a typo shows at load.</summary>
		public void Init(Core.Settings settings, VRage.Game.MyObjectBuilder_Checkpoint.ModItem modItem)
		{
			m_modItem = modItem;
			m_chat = string.IsNullOrEmpty(settings.ChatMessageSet) ? null : settings.ChatMessageSet;
			m_kinds.Clear();
			for (int i = 0; i < settings.Roles.Count; i++)
			{
				var role = settings.Roles[i];
				foreach (var tier in role.Tiers)
				{
					var kind = Kind(tier.BotSubtype);
					if (kind.Definition == null)
						Log.Info(role.Name + " " + tier.Name + ": bot definition HumanoidBot/" + tier.BotSubtype + " not found; it cannot spawn.");
					else if (kind.Definition.BehaviorType == CrewBehavior && Kind(tier.BotSubtype + VanillaSuffix).Definition == null && !CrewRoles.NeedsPlugin((CrewRole)i))
						Log.Info(role.Name + " " + tier.Name + ": HumanoidBot/" + tier.BotSubtype + " needs the server plugin and has no " + VanillaSuffix + " twin; without the plugin it cannot spawn.");
				}
			}

			ResolveTools(settings);
		}

		/// <summary>Whether a picked model can be applied to bots of this subtype: this mod's own definition, or another
		/// mod's while the plugin picks models.</summary>
		public bool CanChooseModel(string botSubtype)
		{
			var kind = Kind(botSubtype);
			return kind.Builder != null || (kind.Definition != null && Picks());
		}

		/// <summary>Spawns a bot of <paramref name="botSubtype"/> (its vanilla twin without the plugin) into the faction
		/// and the grid's squad, carrying the <paramref name="weapons"/> container (none when empty). Returns the
		/// character entity id, or 0 when the game refused (its reason is in SpaceEngineers.log, on a line starting
		/// "SpawnBot:").</summary>
		public long Spawn(string model, MatrixD at, string name, string factionTag, long squadGridId, string botSubtype, string weapons, bool pluginReady)
		{
			IMyNPCSpawnerSessionComponent spawner;
			var kind = Kind(botSubtype);
			if (kind.Definition != null && kind.Definition.BehaviorType == CrewBehavior && !pluginReady)
				kind = Kind(botSubtype + VanillaSuffix);
			if (kind.Definition == null || !MyAPIGateway.Session.TryGetComponentByInterfaceType(out spawner) || spawner == null)
				return 0;
			bool swapped = false, picked = false;
			model = Looks.ForSpawn(model);
			if (kind.Builder != null && !string.IsNullOrEmpty(model) && IsHumanoidModel(model))
			{
				kind.Builder.BotModels = new[] { new MyObjectBuilder_AgentDefinition.BotModelEntry { Name = model, Weight = 1f } };
				kind.Definition.Init(kind.Builder, kind.Definition.Context);
				swapped = true;
			}
			else if (kind.Builder == null && !string.IsNullOrEmpty(model) && IsHumanoidModel(model) && Picks())
			{
				PickModel(kind.Id.SubtypeName, model);
				picked = true;
			}

			try
			{
				return spawner.SpawnBot(kind.Id, at.Translation, at.Forward, at.Up, name, factionTag, string.IsNullOrEmpty(weapons) ? null : weapons, null, m_chat, squadGridId);
			}
			finally
			{
				if (swapped)
				{
					kind.Builder.BotModels = kind.OriginalModels;
					kind.Definition.Init(kind.Builder, kind.Definition.Context);
				}

				if (picked)
					PickModel(kind.Id.SubtypeName, string.Empty);
			}
		}

		/// <summary>A tier's tool that isn't loaded (its mod was removed) becomes the loaded tool of the same kind at
		/// the tier's place by speed, logged once (<see cref="ToolChoice"/>). The kind is that of the role's default
		/// tool in the same slot.</summary>
		private static void ResolveTools(Core.Settings settings)
		{
			var loaded = LoadedTools();
			for (int i = 0; i < settings.Roles.Count; i++)
			{
				var role = settings.Roles[i];
				var defaults = RoleSettings.Default((CrewRole)i).Tiers;
				for (int j = 0; j < role.Tiers.Count; j++)
				{
					var tier = role.Tiers[j];
					var dt = defaults.Count == 0 ? null : defaults[Math.Min(j, defaults.Count - 1)];
					if (dt == null)
						continue;
					string where = role.Name + " " + tier.Name;
					tier.Tool = ResolveTool(where, tier.Tool, dt.Tool, j, role.Tiers.Count, loaded);
					tier.FieldTool = ResolveTool(where, tier.FieldTool, dt.FieldTool, j, role.Tiers.Count, loaded);
				}
			}
		}

		private static string ResolveTool(string where, string wanted, string usual, int tier, int tiers, List<ToolCandidate> loaded)
		{
			if (string.IsNullOrEmpty(wanted) || ToolChoice.KindOf(wanted, loaded).Length > 0)
				return wanted;
			string kind = ToolChoice.KindOf(usual, loaded);
			if (kind.Length == 0)
				kind = ToolChoice.VanillaKind(usual); // the default disabled by a mod: its kind by name
			string pick = kind.Length == 0 ? null : ToolChoice.Pick(wanted, kind, tier, tiers, loaded);
			if (pick == null)
			{
				Log.Info(where + ": tool " + wanted + " isn't loaded and no tool of its kind is; it carries none.");
				return string.Empty;
			}

			Log.Info(where + ": tool " + wanted + " isn't loaded; carrying " + pick + " instead.");
			return pick;
		}

		private static MyObjectBuilder_AgentDefinition ReadOwnBuilder(string subtype, VRage.Game.MyObjectBuilder_Checkpoint.ModItem modItem)
		{
			if (!MyAPIGateway.Utilities.FileExistsInModLocation(ModSbcPath, modItem))
				return null;
			string xml;
			using (var reader = MyAPIGateway.Utilities.ReadFileInModLocation(ModSbcPath, modItem))
				xml = reader.ReadToEnd();
			var defs = MyAPIGateway.Utilities.SerializeFromXML<MyObjectBuilder_Definitions>(xml);
			if (defs == null || defs.Bots == null)
				return null;
			foreach (var bot in defs.Bots)
			{
				var agent = bot as MyObjectBuilder_AgentDefinition;
				if (agent != null && agent.Id.SubtypeId == subtype)
					return agent;
			}

			return null;
		}

		private bool Picks()
		{
			return PluginPicks != null && PickModel != null && PluginPicks();
		}

		private BotKind Kind(string subtype)
		{
			subtype = subtype ?? string.Empty;
			BotKind kind;
			if (m_kinds.TryGetValue(subtype, out kind))
				return kind;
			kind = new BotKind();
			MyBotDefinition definition;
			if (MyDefinitionId.TryParse("MyObjectBuilder_HumanoidBot/" + subtype, out kind.Id) &&
				MyDefinitionManager.Static.TryGetBotDefinition(kind.Id, out definition))
			{
				kind.Definition = definition;
				kind.Builder = ReadOwnBuilder(subtype, m_modItem);
				if (kind.Builder != null)
					kind.OriginalModels = kind.Builder.BotModels;
			}

			m_kinds[subtype] = kind;
			return kind;
		}

		private sealed class BotKind
		{
			public MyDefinitionId Id;
			public MyBotDefinition Definition;
			public MyObjectBuilder_AgentDefinition Builder;
			public MyObjectBuilder_AgentDefinition.BotModelEntry[] OriginalModels;
		}
	}
}
