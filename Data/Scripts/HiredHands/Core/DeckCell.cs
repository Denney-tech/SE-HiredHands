using System;

namespace HiredHands.Core
{
	/// <summary>A grid cell in grid coordinates, for walks across a deck (<see cref="DeckPath"/>).</summary>
	public struct DeckCell : IEquatable<DeckCell>
	{
		public readonly int X;
		public readonly int Y;
		public readonly int Z;

		public DeckCell(int x, int y, int z)
		{
			X = x;
			Y = y;
			Z = z;
		}

		public static DeckCell operator +(DeckCell a, DeckCell b)
		{
			return new DeckCell(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
		}

		public static DeckCell operator -(DeckCell a, DeckCell b)
		{
			return new DeckCell(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
		}

		public static bool operator ==(DeckCell a, DeckCell b)
		{
			return a.Equals(b);
		}

		public static bool operator !=(DeckCell a, DeckCell b)
		{
			return !a.Equals(b);
		}

		public bool Equals(DeckCell other)
		{
			return X == other.X && Y == other.Y && Z == other.Z;
		}

		public override bool Equals(object obj)
		{
			return obj is DeckCell && Equals((DeckCell)obj);
		}

		public override int GetHashCode()
		{
			return (((X * 397) ^ Y) * 397) ^ Z;
		}

		public override string ToString()
		{
			return "(" + X + "," + Y + "," + Z + ")";
		}
	}
}
