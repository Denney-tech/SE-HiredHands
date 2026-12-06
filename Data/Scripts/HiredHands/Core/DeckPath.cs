using System;
using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// A walk across a vehicle's deck, cell by cell. Near a planet the game's pathfinder maps only voxels and static grids
	/// (MyRDPathfinding.GetNavigationArea, MyNavigationInputMesh), so crew can't plan a path on a rover or a landed ship;
	/// they find their way over its floor cells instead and still walk every step (Phase 8). Moves stay on one level:
	/// the four sides, and a diagonal only when both sides beside it are open (no cutting corners).
	/// </summary>
	public static class DeckPath
	{
		/// <summary>Cells searched at most, so a big ship can't stall an update.</summary>
		public const int MaxCells = 4000;

		/// <summary>
		/// The shortest walk from <paramref name="start"/> to the nearest cell <paramref name="isGoal"/> accepts, over
		/// cells <paramref name="walkable"/> accepts, on the level square to <paramref name="down"/> (a unit axis). Fills
		/// <paramref name="path"/> with the cells after the start, the goal last; false when there is none.
		/// </summary>
		public static bool Find(
			DeckCell start,
			DeckCell down,
			Func<DeckCell, bool> walkable,
			Func<DeckCell, bool> isGoal,
			List<DeckCell> path)
		{
			path.Clear();
			if (isGoal(start))
				return true;
			var sides = Sides(down);
			var from = new Dictionary<DeckCell, DeckCell>();
			var queue = new Queue<DeckCell>();
			from[start] = start;
			queue.Enqueue(start);
			while (queue.Count > 0 && from.Count < MaxCells)
			{
				var c = queue.Dequeue();
				for (int i = 0; i < 8; i++)
				{
					var n = c + sides[i];
					if (from.ContainsKey(n) || !walkable(n))
						continue;
					if (i >= 4 && !(walkable(c + sides[i - 4]) && walkable(c + sides[(i - 3) % 4])))
						continue;
					from[n] = c;
					if (isGoal(n))
					{
						for (var p = n; p != start; p = from[p])
							path.Add(p);
						path.Reverse();
						return true;
					}

					queue.Enqueue(n);
				}
			}

			return false;
		}

		/// <summary>The four sides on the level square to <paramref name="down"/>, in turn, then the four diagonals (each
		/// between side i and side i + 1).</summary>
		public static DeckCell[] Sides(DeckCell down)
		{
			DeckCell a;
			DeckCell b;
			if (down.X != 0)
			{
				a = new DeckCell(0, 1, 0);
				b = new DeckCell(0, 0, 1);
			}
			else if (down.Y != 0)
			{
				a = new DeckCell(1, 0, 0);
				b = new DeckCell(0, 0, 1);
			}
			else
			{
				a = new DeckCell(1, 0, 0);
				b = new DeckCell(0, 1, 0);
			}

			var na = new DeckCell(0, 0, 0) - a;
			var nb = new DeckCell(0, 0, 0) - b;
			return new[] { a, b, na, nb, a + b, b + na, na + nb, nb + a };
		}
	}
}
