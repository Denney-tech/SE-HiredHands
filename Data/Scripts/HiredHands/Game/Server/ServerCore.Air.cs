using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.ModAPI;
using VRageMath;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// Crew without a helmet on the mod's side (Phase 16; user decisions 2026-12-07). A model whose definition sets
	/// NeedsOxygen breathes the air around it. Such a crew member appears only where there is air to breathe (the
	/// plugin measures it); otherwise it stays on standby and the faction is told once. Without the plugin nothing could
	/// walk it to air, so it wears its tier's sealed suit until the plugin is back.
	/// </summary>
	public partial class ServerCore
	{
		/// <summary>Crew whose faction was told they can't appear for want of air, until they appear.</summary>
		private readonly HashSet<string> m_airTold = new HashSet<string>();

		/// <summary>Set by <see cref="TrySpawn"/>: its last failure was the air at the spot, not the spot itself.</summary>
		private bool m_spawnWantsAir;

		/// <summary>Whether a model breathes the air around it in this world: no helmet (NeedsOxygen), with oxygen on.</summary>
		private static bool Breathes(string model)
		{
			return !string.IsNullOrEmpty(model) && ModelCatalog.NeedsOxygen(model) && MyAPIGateway.Session.SessionSettings.EnableOxygen;
		}

		/// <summary>What a squad's leader is told when a helmetless member joins (empty when it has a helmet).</summary>
		private static string SquadAirNote(CrewRecord r)
		{
			return Breathes(r.Model) ? " They have no helmet: on airless ground they stay aboard, in a pressurized seat or room." : string.Empty;
		}

		/// <summary>The model a new body wears: the record's, unless the tier's bot definition fixes the model, it doesn't
		/// fit the tier's health band, or it has no helmet while no plugin that measures air is here (user, 2026-12-07:
		/// the tier's sealed suit then). Empty: the tier's own.</summary>
		private string SpawnModel(CrewRecord r, TierSettings tier)
		{
			string model = r.Model;
			if (!string.IsNullOrEmpty(model) && !m_bots.CanChooseModel(tier.BotSubtype))
				return string.Empty; // the body wears the definition's own model, so the record's air needs don't apply
			if (!string.IsNullOrEmpty(model) && !HealthBand.Of(tier).Fits(ModelCatalog.MaxHealth(model)))
			{
				Log.Info(r.Name + "'s model " + model + " doesn't fit their tier (" + HealthBand.Of(tier).Describe() + "); they wear their tier's own.");
				return string.Empty;
			}

			if (Breathes(model) && (!PluginReady || !m_plugin.AnswersAir()))
			{
				Log.Info(r.Name + "'s model " + model + " has no helmet, and without a server plugin that measures air (Phase 16 or later) nobody could take them to air; they wear their tier's own suit.");
				return string.Empty;
			}

			return model;
		}

		/// <summary>
		/// Why a body in <paramref name="model"/> can't appear at <paramref name="at"/> (sitting in
		/// <paramref name="seatId"/> if not 0): no helmet and too little air there (below Survival's AirPercent, or too
		/// near the air that already hurts the model: <see cref="SurvivalRules.AirWanted"/>, as the plugin reckons it). Null
		/// when it can. A plugin that can't tell never gets a helmetless model (<see cref="SpawnModel"/>). The faction
		/// hears it once, until the crew member appears.
		/// </summary>
		private string AirProblem(CrewRecord r, string model, MatrixD at, long seatId, string place)
		{
			m_spawnWantsAir = false;
			if (!Breathes(model))
				return null;
			var centre = at.Translation + (at.Up * 0.9); // the body's middle, where the game measures a room
			double air = m_plugin.RequestAir(centre, seatId);
			double wanted = SurvivalRules.AirWanted(SurvivalRules.Threshold(Need.Air, m_settings.Survival, 0), ModelCatalog.AirDamage(model));
			if (air < 0 || air >= wanted)
				return null;
			m_spawnWantsAir = true;
			string text = r.Name + " has no helmet, and the air at " + place + " is at " + (int)System.Math.Round(air * 100) +
				"%; they stay on standby until it's breathable.";
			if (m_airTold.Add(r.Id))
			{
				Log.Info(text);
				NotifyFaction(r.FactionId, text);
			}
			return text;
		}
	}
}
