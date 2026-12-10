using System;
using System.Globalization;
using System.Text;

namespace HiredHands.Core
{
	/// <summary>
	/// A crew member's levels, each a share of its stat (0 to 1; radiation and immunity are how much there is), or
	/// <see cref="None"/> where the body has no such stat. The plugin reports them, the record keeps them through
	/// standby, and the next body starts with them (user, 2026-11-28: needs carry over).
	/// </summary>
	public class Vitals
	{
		public const double None = -1;

		public double Health = None;
		public double Energy = None;
		public double Oxygen = None;
		public double Hydrogen = None;
		public double Food = None;
		public double Radiation = None;
		public double Immunity = None;

		/// <summary>The air a helmetless body breathes (<see cref="Need.Air"/>), read live; never encoded, since it
		/// belongs to the place, not the body.</summary>
		public double Air = None;

		/// <summary>iSurvival's stats (mod compatibility, 2026-12-09), each a share: Water (<see cref="Need.Thirst"/>),
		/// Fatigue (<see cref="Need.Rest"/>, high is rested) and the four food groups (<see cref="Need.Diet"/> is the
		/// lowest). Encoded after the others only when the body has them.</summary>
		public double Water = None;
		public double Fatigue = None;
		public double Carbs = None;
		public double Protein = None;
		public double Vitamins = None;
		public double Fats = None;

		/// <summary>How full iSurvival's stomach is, read live (crew don't eat into a full one).</summary>
		public double Stomach = None;

		/// <summary>Whether nothing is known (a new hire: its body keeps the definition's starting levels).</summary>
		public bool IsEmpty
		{
			get
			{
				return Health < 0 && Energy < 0 && Oxygen < 0 && Hydrogen < 0 && Food < 0 && Radiation < 0 && Immunity < 0 && !HasModStats;
			}
		}

		/// <summary>The lowest food group, or <see cref="None"/> without them.</summary>
		public double Diet
		{
			get
			{
				if (Carbs < 0 || Protein < 0 || Vitamins < 0 || Fats < 0)
					return None;
				return Math.Min(Math.Min(Carbs, Protein), Math.Min(Vitamins, Fats));
			}
		}

		private bool HasModStats
		{
			get { return Water >= 0 || Fatigue >= 0 || Carbs >= 0 || Protein >= 0 || Vitamins >= 0 || Fats >= 0; }
		}

		/// <summary>Reads <see cref="Encode"/>'s field; anything unreadable is <see cref="None"/>.</summary>
		public static Vitals Decode(string text)
		{
			var v = new Vitals();
			if (string.IsNullOrEmpty(text))
				return v;
			var parts = text.Split(',');
			v.Health = Read(parts, 0);
			v.Energy = Read(parts, 1);
			v.Oxygen = Read(parts, 2);
			v.Hydrogen = Read(parts, 3);
			v.Food = Read(parts, 4);
			v.Radiation = Read(parts, 5);
			v.Immunity = Read(parts, 6);
			v.Water = Read(parts, 7);
			v.Fatigue = Read(parts, 8);
			v.Carbs = Read(parts, 9);
			v.Protein = Read(parts, 10);
			v.Vitamins = Read(parts, 11);
			v.Fats = Read(parts, 12);
			return v;
		}

		public double Get(Need need)
		{
			switch (need)
			{
				case Need.Health: return Health;
				case Need.Energy: return Energy;
				case Need.Oxygen: return Oxygen;
				case Need.Hydrogen: return Hydrogen;
				case Need.Food: return Food;
				case Need.Air: return Air;
				case Need.Thirst: return Water;
				case Need.Rest: return Fatigue;
				case Need.Diet: return Diet;
				default: return Radiation;
			}
		}

		public void Set(Need need, double value)
		{
			switch (need)
			{
				case Need.Health: Health = value; break;
				case Need.Energy: Energy = value; break;
				case Need.Oxygen: Oxygen = value; break;
				case Need.Hydrogen: Hydrogen = value; break;
				case Need.Food: Food = value; break;
				case Need.Air: Air = value; break;
				case Need.Thirst: Water = value; break;
				case Need.Rest: Fatigue = value; break;
				case Need.Diet: break; // four stats: set each group
				default: Radiation = value; break;
			}
		}

		/// <summary>One field: the seven levels, comma-separated, three decimals, empty for <see cref="None"/>.</summary>
		public string Encode()
		{
			if (IsEmpty)
				return string.Empty;
			var sb = new StringBuilder();
			var values = HasModStats
				? new[] { Health, Energy, Oxygen, Hydrogen, Food, Radiation, Immunity, Water, Fatigue, Carbs, Protein, Vitamins, Fats }
				: new[] { Health, Energy, Oxygen, Hydrogen, Food, Radiation, Immunity };
			for (int i = 0; i < values.Length; i++)
			{
				if (i > 0)
					sb.Append(',');
				if (values[i] >= 0)
					sb.Append(Math.Round(Math.Min(values[i], 1), 3).ToString("0.###", CultureInfo.InvariantCulture));
			}

			return sb.ToString();
		}

		private static double Read(string[] parts, int i)
		{
			double d;
			if (i >= parts.Length || !double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out d) || d < 0 || double.IsNaN(d))
				return None;
			return Math.Min(d, 1);
		}
	}
}
