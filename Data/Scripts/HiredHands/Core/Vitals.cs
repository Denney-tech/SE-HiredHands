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

		/// <summary>Whether nothing is known (a new hire: its body keeps the definition's starting levels).</summary>
		public bool IsEmpty
		{
			get
			{
				return Health < 0 && Energy < 0 && Oxygen < 0 && Hydrogen < 0 && Food < 0 && Radiation < 0 && Immunity < 0;
			}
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
				default: Radiation = value; break;
			}
		}

		/// <summary>One field: the seven levels, comma-separated, three decimals, empty for <see cref="None"/>.</summary>
		public string Encode()
		{
			if (IsEmpty)
				return string.Empty;
			var sb = new StringBuilder();
			var values = new[] { Health, Energy, Oxygen, Hydrogen, Food, Radiation, Immunity };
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
