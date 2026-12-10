using System;
using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// Crew survive as players do (Phase 11, user 2026-11-28). Needs exist by the world's settings and the body's
	/// definition; each is low past its threshold and critical past half of it (radiation: at the game's damage level);
	/// and each is seen to only while low, by the cheapest way that covers it when supplies can be spared.
	/// </summary>
	public static class SurvivalRules
	{
		/// <summary>The radiation share at which the game starts to do damage (Stats.sbc SpaceCharacterRadiation
		/// CriticalLevel), when the stat doesn't say.</summary>
		public const double RadiationDamageLevel = 0.745;

		/// <summary>The air at or below which the game hurts a body breathing it (the character definition's
		/// PressureLevelForLowDamage, 0.5 on every vanilla suit), when the definition doesn't say.</summary>
		public const double AirDamageLevel = 0.5;

		/// <summary>How far above its damage level a body without a helmet wants its air.</summary>
		public const double AirMargin = 0.05;

		/// <summary>Said once when the air around a helmetless crew member turns low (detail: the level).</summary>
		public const string ShortOfAirEvent = "short-of-air";

		/// <summary>Said when a helmetless crew member short of air shuts a door to seal its room (detail: the door).</summary>
		public const string SealingEvent = "sealing";

		/// <summary>Said when a helmetless squad member stays aboard because the ground outside has no air (detail:
		/// where it waits).</summary>
		public const string StayingAboardEvent = "staying-aboard";

		/// <summary>Said when a helmetless crew member at critical air has nowhere with air to go and no door to shut: it
		/// goes on standby, its body removed, until a spawn point has air (mod compatibility, user 2026-12-09).</summary>
		public const string NoAirStandbyEvent = "no-air-standby";

		/// <summary>Said when a crew member that went on standby for want of air comes back (detail: where).</summary>
		public const string BackWithAirEvent = "back-with-air";

		/// <summary>Energy and gas at a block are topped up to this; a medical room heals to <see cref="CareRules.HealedAt"/>.</summary>
		public const double FullAt = 0.99;

		/// <summary>How often the plugin reports levels to the mod (and once before a despawn the mod asks for).</summary>
		public const int ReportSeconds = 30;

		public const string ShelteringEvent = "sheltering";

		public const string RecoveredEvent = "recovered";

		public const string NowhereEvent = "nowhere-to-recover";

		public const string ResuppliedEvent = "resupplied";

		/// <summary>Said when a fight's crew member falls back to recover (detail: where).</summary>
		public const string FallingBackEvent = "falling-back";

		/// <summary>Said when a starving crew member lies down in a bed or cryopod to wait for food (detail: where).</summary>
		public const string StarvingEvent = "starving";

		/// <summary>Said once when food turns low (<see cref="LowEvent"/> for <see cref="Need.Food"/>, and for
		/// iSurvival's lowest food group).</summary>
		public const string HungryEvent = "hungry";

		/// <summary>Said once when iSurvival's Water turns low.</summary>
		public const string ThirstyEvent = "thirsty";

		/// <summary>Said once when iSurvival's Fatigue turns low.</summary>
		public const string TiredEvent = "tired";

		/// <summary>A crew member sleeps until its Fatigue is back to this.</summary>
		public const double RestedAt = 0.9;

		/// <summary>Crew don't eat into an iSurvival stomach this full.</summary>
		public const double StomachFull = 0.9;

		/// <summary>At the routine's meal, a body under iSurvival eats for its lowest group, or drinks, below this share
		/// (its need is seen to at the threshold anyway; a meal tops it up).</summary>
		public const double MealtimeBelow = 0.75;

		/// <summary>How far a crew member goes for a refill block or a shelter.</summary>
		public const double BlockRangeMeters = 150;

		/// <summary>How far a squad member at a critical need goes to recover alone (the leader's vehicle first, then
		/// a faction grid).</summary>
		public const double ShelterRangeMeters = 1000;

		/// <summary>Every need, most urgent first where two are equally bad: air first (no air kills in about 24 s).</summary>
		public static readonly Need[] All = { Need.Air, Need.Health, Need.Energy, Need.Oxygen, Need.Hydrogen, Need.Food, Need.Thirst, Need.Diet, Need.Radiation, Need.Rest };

		/// <summary>Whether iSurvival counts a seat as a bed that mends Fatigue (its rule, read 2026-12-09): a cryopod,
		/// or a block whose subtype names a bed or cryo.</summary>
		public static bool SleepsIn(string subtype, bool cryo)
		{
			if (cryo)
				return true;
			string s = (subtype ?? string.Empty).ToLowerInvariant();
			return s.Contains("bed") || s.Contains("cryo");
		}

		/// <summary>
		/// Whether a need, low in a fight, makes a crew member fight defensively and fall back to recover (user,
		/// 2026-12-03: no one wants to die): health, energy, oxygen, food and radiation. Hydrogen is no emergency.
		/// </summary>
		public static bool Retreats(Need need)
		{
			return need != Need.Hydrogen && need != Need.Rest;
		}

		/// <summary>Whether a crew member fights defensively now (no chasing, no seeking alerts; it still shoots what is in
		/// range): any need that <see cref="Retreats"/> is low or critical.</summary>
		public static bool Defensive(IDictionary<Need, NeedLevel> levels)
		{
			foreach (var kv in levels)
			{
				if (kv.Value != NeedLevel.Ok && Retreats(kv.Key))
					return true;
			}

			return false;
		}

		/// <summary>Whether a crew member walks off to see to a need: posted crew always; a squad or escort member at
		/// critical (user, 2026-11-28), or in a fight for a need that <see cref="Retreats"/> (falling back). Air can't
		/// wait for critical: there the body is already being hurt.</summary>
		public static bool GoesAlone(bool inGroup, Need need, NeedLevel level, bool fighting)
		{
			return !inGroup || need == Need.Air || level == NeedLevel.Critical || (fighting && Retreats(need));
		}

		/// <summary>How far a crew member goes for care: a squad or escort member at critical up to
		/// <see cref="ShelterRangeMeters"/> (faction grids nearby), anyone else <see cref="BlockRangeMeters"/>.</summary>
		public static double CareRange(bool inGroup, NeedLevel level)
		{
			return inGroup && level == NeedLevel.Critical ? ShelterRangeMeters : BlockRangeMeters;
		}

		public static bool Applies(Need need, SurvivalWorld world, SuitTraits suit)
		{
			if (world == null || suit == null)
				return need == Need.Health;
			switch (need)
			{
				case Need.Health: return true;
				case Need.Energy: return !suit.UnlimitedEnergy;
				case Need.Oxygen: return world.Oxygen && suit.UsesOxygen && !suit.Breathes;
				case Need.Air: return world.Oxygen && suit.Breathes;
				case Need.Hydrogen: return world.Jetpack && suit.HydrogenJetpack;
				case Need.Food: return world.FoodRate > 0 && suit.HasFood;
				case Need.Thirst: return world.ModNeeds && suit.HasWater;
				case Need.Rest: return world.ModNeeds && suit.HasFatigue;
				case Need.Diet: return world.ModNeeds && suit.HasDiet;
				default: return world.Radiation && suit.HasRadiation;
			}
		}

		/// <summary>The threshold of a need as a share: Settings' Survival thresholds, and for health the injured
		/// threshold.</summary>
		/// <summary>The air a body without a helmet wants: <paramref name="threshold"/> (Survival's AirPercent), and
		/// <see cref="AirMargin"/> above <paramref name="damage"/>, its definition's PressureLevelForLowDamage (0.5 on the
		/// game's suits; a mod's may be higher). A damage level outside 0..1 means unknown: the threshold alone.</summary>
		public static double AirWanted(double threshold, double damage)
		{
			return damage > 0 && damage < 1 ? System.Math.Max(threshold, System.Math.Min(1, damage + AirMargin)) : threshold;
		}

		public static double Threshold(Need need, SurvivalSettings s, int injuredPercent)
		{
			if (s == null)
				s = new SurvivalSettings();
			switch (need)
			{
				case Need.Health: return (injuredPercent > 0 && injuredPercent < 100 ? injuredPercent : 50) / 100.0;
				case Need.Energy: return s.EnergyPercent / 100.0;
				case Need.Oxygen: return s.OxygenPercent / 100.0;
				case Need.Hydrogen: return s.HydrogenPercent / 100.0;
				case Need.Food: return s.FoodPercent / 100.0;
				case Need.Air: return s.AirPercent / 100.0;
				case Need.Thirst: return s.ThirstPercent / 100.0;
				case Need.Rest: return s.RestPercent / 100.0;
				case Need.Diet: return s.DietPercent / 100.0;
				default: return s.RadiationPercent / 100.0;
			}
		}

		/// <summary>How badly a need wants seeing to at <paramref name="value"/> (a share; below 0: the body has no
		/// such stat, so never). <paramref name="damageLevel"/> is where the game starts to hurt, for radiation (the
		/// stat's critical level) and air (the definition's PressureLevelForLowDamage); 0 uses the game's defaults.</summary>
		public static NeedLevel Level(Need need, double value, double threshold, double damageLevel)
		{
			if (value < 0)
				return NeedLevel.Ok;
			if (need == Need.Radiation)
			{
				double critical = damageLevel > threshold ? damageLevel : RadiationDamageLevel;
				return value >= critical ? NeedLevel.Critical : value > threshold ? NeedLevel.Low : NeedLevel.Ok;
			}

			if (need == Need.Air)
			{
				double critical = damageLevel > 0 && damageLevel < 1 ? damageLevel : AirDamageLevel;
				return value <= critical ? NeedLevel.Critical : value < threshold ? NeedLevel.Low : NeedLevel.Ok;
			}

			return value < threshold / 2 ? NeedLevel.Critical : value < threshold ? NeedLevel.Low : NeedLevel.Ok;
		}

		/// <summary>
		/// Whether a need being seen to by <paramref name="step"/> is done: a block fills it (energy and gas to
		/// <see cref="FullAt"/>, health to <see cref="CareRules.HealedAt"/>); radiation is done at half its threshold;
		/// anything else once it is back past its threshold.
		/// </summary>
		public static bool Done(Need need, double value, double threshold, CareStep step)
		{
			if (value < 0)
				return true;
			if (need == Need.Radiation)
				return value <= threshold / 2;
			if (need == Need.Rest)
				return value >= Math.Max(RestedAt, threshold); // a threshold set above it: sleep past that too
			if (step == CareStep.Block)
				return value >= (need == Need.Health ? CareRules.HealedAt : FullAt);
			return value >= threshold;
		}

		/// <summary>
		/// The ways to see to a need, in order (user, 2026-11-28). Out of a fight and short of critical, supplies are
		/// spared: free recovery first (<paramref name="freeRecovery"/>: health regenerating in breathable air,
		/// radiation decaying while sheltered), then a meal that helps, then a block or shelter, and a kit last. In a
		/// fight or at critical, kits come first. In a fight the walks stay for a need that <see cref="Retreats"/>
		/// (falling back, user 2026-12-03); hydrogen waits. Starving with nothing to eat, out of a fight: rest in a bed or
		/// cryopod, where hunger stops, until food comes.
		/// </summary>
		public static List<CareStep> Steps(Need need, NeedLevel level, bool fighting, bool freeRecovery)
		{
			var steps = new List<CareStep>();
			bool spare = !fighting && level != NeedLevel.Critical;
			bool walk = !fighting || Retreats(need);
			switch (need)
			{
				case Need.Health:
					if (spare)
					{
						if (freeRecovery)
							steps.Add(CareStep.Recovering);
						steps.Add(CareStep.Eat);
						steps.Add(CareStep.Block);
						steps.Add(CareStep.Kit);
					}
					else
					{
						steps.Add(CareStep.Kit);
						steps.Add(CareStep.Eat);
						if (walk)
							steps.Add(CareStep.Block);
					}

					break;
				case Need.Radiation:
					if (freeRecovery && spare)
						steps.Add(CareStep.Recovering);
					if (spare)
					{
						steps.Add(CareStep.Shelter);
						steps.Add(CareStep.Eat);
						steps.Add(CareStep.Kit);
					}
					else
					{
						steps.Add(CareStep.Kit);
						steps.Add(CareStep.Eat);
						if (walk)
							steps.Add(CareStep.Shelter);
					}

					break;
				case Need.Energy:
					if (spare)
					{
						steps.Add(CareStep.Block);
						steps.Add(CareStep.Kit);
					}
					else
					{
						steps.Add(CareStep.Kit);
						if (walk)
							steps.Add(CareStep.Block);
					}

					break;
				case Need.Air:
					// Nothing carried helps a body without a helmet (bottles fill the suit's tank, which it never
					// uses): it goes where there is air, in a fight too.
					steps.Add(CareStep.Air);
					break;
				case Need.Food:
					steps.Add(CareStep.Eat);
					if (walk)
						steps.Add(CareStep.Stores);
					if (level == NeedLevel.Critical && !fighting)
						steps.Add(CareStep.Rest);
					break;
				case Need.Thirst:
				case Need.Diet:
					// iSurvival: drink or eat what is carried, else fetch from the stores. Its hunger doesn't stop in a
					// bed, so no resting it out.
					steps.Add(CareStep.Eat);
					if (walk)
						steps.Add(CareStep.Stores);
					break;
				case Need.Rest:
					// iSurvival's Fatigue comes back only in a bed or cryopod: sleep there, never in a fight.
					if (!fighting)
						steps.Add(CareStep.Rest);
					break;
				default:
					// Oxygen and hydrogen: bottles in the inventory refill the suit by themselves (the game's own), so
					// a low tank means none is left.
					if (walk)
					{
						steps.Add(CareStep.Block);
						steps.Add(CareStep.Stores);
					}

					break;
			}

			return steps;
		}

		/// <summary>The most urgent need, or null: air first whenever it is low (a body without a helmet dies within
		/// seconds without it, Phase 16), then critical before low, in <see cref="All"/>'s order (health, energy,
		/// oxygen, hydrogen, food, radiation). <paramref name="levels"/> holds each need's level.</summary>
		public static Need? Worst(IDictionary<Need, NeedLevel> levels)
		{
			NeedLevel air;
			if (levels.TryGetValue(Need.Air, out air) && air != NeedLevel.Ok)
				return Need.Air;
			Need? low = null;
			foreach (var n in All)
			{
				NeedLevel l;
				if (!levels.TryGetValue(n, out l))
					continue;
				if (l == NeedLevel.Critical)
					return n;
				if (l == NeedLevel.Low && low == null)
					low = n;
			}

			return low;
		}

		/// <summary>The radio event for a need turning low (empty: none; energy has "low-power", health the injured
		/// branch's own).</summary>
		public static string LowEvent(Need need)
		{
			switch (need)
			{
				case Need.Energy: return FieldRules.LowPowerEvent;
				case Need.Oxygen: return "low-oxygen";
				case Need.Hydrogen: return "low-hydrogen";
				case Need.Food: return HungryEvent;
				case Need.Diet: return HungryEvent;
				case Need.Thirst: return ThirstyEvent;
				case Need.Rest: return TiredEvent;
				case Need.Radiation: return "irradiated";
				case Need.Air: return ShortOfAirEvent;
				default: return string.Empty;
			}
		}
	}
}
