using System;
using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// What a crew member looks like: the character model and the vanilla skin set rolled from their tier at hire, and
	/// the model names the defaults use. Other mods' models are soft dependencies: a tier may list them, and they are
	/// rolled only when that mod is loaded (the game side says which models are usable).
	/// </summary>
	public static class Looks
	{
		/// <summary>The skin entry for "no skin": the model's own look.</summary>
		public const string NoSkin = "None";

		/// <summary>The parts of a vanilla skin set: "Policeman" is Policeman_Suit, _Helmet, _Gloves and _Boots
		/// (AssetModifiers.sbc). A set may lack parts (Robot has only a helmet).</summary>
		public static readonly string[] SkinParts = { "_Suit", "_Helmet", "_Gloves", "_Boots" };

		public static readonly string[] PlayerSuits = { "Default_Astronaut", "Default_Astronaut_Female" };

		/// <summary>The mod's crew suits: the NPC suit's look with a player's needs (oxygen, hydrogen, energy, food,
		/// radiation).</summary>
		public static readonly string[] Npc = { "HH_Suit", "HH_Suit_Female" };
		public static readonly string[] Armored = { "HH_Armored", "HH_Armored_Female" };
		public static readonly string[] Heavy = { "HH_Heavy", "HH_Heavy_Female" };

		/// <summary>The vanilla NPC suits, which have no needs; crew wear <see cref="Npc"/> in their place.</summary>
		public static readonly string[] VanillaNpc = { "NPC_Astronaut", "NPC_Astronaut_Female" };

		/// <summary>Male and Female character variety (Workshop 2198705862, 2189492499): faces on the vanilla suit,
		/// 100 health. Their containers have no NPC skin component, so the mod adds one (see <see cref="DefaultSkinModels"/>).</summary>
		public static readonly string[] Variety =
		{
			"Male Astronaut 1", "Male Astronaut 2", "Male Astronaut 3", "Male Astronaut 4", "Male Astronaut 5", "Male Astronaut 6",
			"Female Astronaut 1", "Female Astronaut 2", "Female Astronaut 3", "Female Astronaut 4", "Female Astronaut 5", "Female Astronaut 6",
		};

		/// <summary>More engineer characters (Workshop 2028943594), suits with their own look (no vanilla skin): the
		/// Combat and Next Gen engineers have 200 health.</summary>
		public static readonly string[] Fighter = { "Combat Engineer", "Female Combat Engineer", "Next Gen Engineer", "Female Next Gen Engineer" };

		public static readonly string[] Builder = { "Builder Astronaut", "Female Builder Astronaut" };

		public static readonly string[] Explorer = { "Explorer Astronaut", "Female Explorer Astronaut" };

		/// <summary>Models beyond the NPC ones (whose containers already carry the NPC skin component) that wear vanilla
		/// skins: the vanilla player suits and the variety faces, all on the astronaut's materials.</summary>
		public static List<string> DefaultSkinModels()
		{
			return Join(PlayerSuits, Variety);
		}

		/// <summary>The model a crew member spawns in: the vanilla NPC suits, which earlier settings and records name,
		/// become the crew suits (user, 2026-11-28: crew are like players, with or without the plugin). Other models are
		/// kept, with the needs their own definitions give them.</summary>
		public static string ForSpawn(string model)
		{
			if (string.IsNullOrEmpty(model))
				return model ?? string.Empty;
			int i = Array.IndexOf(VanillaNpc, model);
			return i >= 0 ? Npc[i] : model;
		}

		public static List<string> Join(params string[][] groups)
		{
			var list = new List<string>();
			foreach (var g in groups)
				list.AddRange(g);
			return list;
		}

		/// <summary>One of the tier's models that <paramref name="usable"/> accepts (a name listed twice is twice as
		/// likely), or empty when none is: then the bot definition's own models.</summary>
		public static string RollModel(TierSettings tier, Func<string, bool> usable, Random rng)
		{
			var candidates = new List<string>();
			if (tier != null && tier.Models != null)
			{
				foreach (var m in tier.Models)
				{
					if (!string.IsNullOrEmpty(m) && usable(m))
						candidates.Add(m);
				}
			}

			return candidates.Count == 0 ? string.Empty : candidates[rng.Next(candidates.Count)];
		}

		/// <summary>One of the tier's skin sets that exists (<see cref="NoSkin"/> always does), else <see cref="NoSkin"/>.</summary>
		public static string RollSkin(TierSettings tier, Func<string, bool> exists, Random rng)
		{
			var candidates = new List<string>();
			if (tier != null && tier.Skins != null)
			{
				foreach (var s in tier.Skins)
				{
					if (IsNone(s) || exists(s))
						candidates.Add(IsNone(s) ? NoSkin : s);
				}
			}

			return candidates.Count == 0 ? NoSkin : candidates[rng.Next(candidates.Count)];
		}

		/// <summary>Whether a record's skin names a set to wear (not empty, not <see cref="NoSkin"/>).</summary>
		public static bool HasSkin(string skin)
		{
			return !string.IsNullOrEmpty(skin) && !IsNone(skin);
		}

		/// <summary>
		/// The gender a model's radio lines use: its definition's, except that a model whose definition leaves Gender at
		/// the game's default ("Male") is Female when it sits on a female animation controller, its model file or its
		/// name says female, or Settings' FemaleModels lists it. Female character variety sets no Gender, so the game
		/// reads its women as men; other mods' women may use their own controllers (mod compatibility, 2026-12-09).
		/// </summary>
		public static string GenderOf(string gender, string animationController)
		{
			return GenderOf(gender, animationController, null, null, null);
		}

		public static string GenderOf(string gender, string animationController, string modelPath, string name, ICollection<string> femaleModels)
		{
			bool unset = string.IsNullOrEmpty(gender) || gender == "Male";
			if (unset && (SaysFemale(animationController) || SaysFemale(modelPath) || SaysFemale(name) ||
				(femaleModels != null && !string.IsNullOrEmpty(name) && femaleModels.Contains(name))))
				return "Female";
			return gender ?? string.Empty;
		}

		private static bool SaysFemale(string text)
		{
			return text != null && text.IndexOf("Female", StringComparison.OrdinalIgnoreCase) >= 0;
		}

		private static bool IsNone(string skin)
		{
			return string.Equals((skin ?? string.Empty).Trim(), NoSkin, StringComparison.OrdinalIgnoreCase);
		}
	}
}
