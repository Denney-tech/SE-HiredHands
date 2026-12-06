using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// Which engineer has which blocks on its work list, so engineers repair different blocks (user, 2026-11-26). An
	/// engineer may hold several blocks (its batch); one of them is the block it works on now, its active block. A
	/// block held but not active can be taken over by an engineer with nothing else to do; an active one cannot (that
	/// engineer can only help). A reservation not renewed for <see cref="ExpirySeconds"/> lapses, so an engineer who
	/// dies or is recalled never blocks a repair for long. Blocks are keyed by grid and cell, because armour blocks have
	/// no entity id of their own.
	/// </summary>
	public sealed class BlockReservations
	{
		public const double ExpirySeconds = 10;

		private readonly Dictionary<string, Holder> m_byBlock = new Dictionary<string, Holder>();

		private readonly Dictionary<long, HashSet<string>> m_byOwner = new Dictionary<long, HashSet<string>>();

		private readonly Dictionary<long, string> m_active = new Dictionary<long, string>();

		public int Count
		{
			get { return m_byBlock.Count; }
		}

		public static string Key(long gridId, int x, int y, int z)
		{
			return gridId + ":" + x + ":" + y + ":" + z;
		}

		/// <summary>Adds the block to <paramref name="owner"/>'s list, or renews it. False when another engineer holds
		/// it.</summary>
		public bool TryReserve(long owner, string block, double now)
		{
			if (IsHeldByOther(owner, block, now))
				return false;
			Take(owner, block, now);
			return true;
		}

		/// <summary>Takes the block from another engineer's list, unless it is that engineer's active block.</summary>
		public bool TryTakeOver(long owner, string block, double now)
		{
			if (IsActiveForOther(owner, block, now))
				return false;
			Take(owner, block, now);
			return true;
		}

		/// <summary>Marks the block <paramref name="owner"/> works on now (null: none). It must hold it.</summary>
		public void SetActive(long owner, string block)
		{
			if (block != null && IsHeldBy(owner, block))
				m_active[owner] = block;
			else
				m_active.Remove(owner);
		}

		/// <summary>Whether an engineer other than <paramref name="owner"/> holds a live reservation on the block.</summary>
		public bool IsHeldByOther(long owner, string block, double now)
		{
			Holder holder;
			return m_byBlock.TryGetValue(block, out holder) && holder.Owner != owner && now - holder.RenewedAt < ExpirySeconds;
		}

		/// <summary>Whether another engineer holds the block live and works on it now.</summary>
		public bool IsActiveForOther(long owner, string block, double now)
		{
			Holder holder;
			string active;
			return IsHeldByOther(owner, block, now) && m_byBlock.TryGetValue(block, out holder)
				&& m_active.TryGetValue(holder.Owner, out active) && active == block;
		}

		public bool IsHeldBy(long owner, string block)
		{
			HashSet<string> blocks;
			return m_byOwner.TryGetValue(owner, out blocks) && blocks.Contains(block);
		}

		/// <summary>How many blocks <paramref name="owner"/> holds.</summary>
		public int CountHeldBy(long owner)
		{
			HashSet<string> blocks;
			return m_byOwner.TryGetValue(owner, out blocks) ? blocks.Count : 0;
		}

		/// <summary>Frees one block of <paramref name="owner"/>'s list.</summary>
		public void Release(long owner, string block)
		{
			HashSet<string> blocks;
			if (!m_byOwner.TryGetValue(owner, out blocks) || !blocks.Remove(block))
				return;
			m_byBlock.Remove(block);
			string active;
			if (m_active.TryGetValue(owner, out active) && active == block)
				m_active.Remove(owner);
			if (blocks.Count == 0)
				m_byOwner.Remove(owner);
		}

		/// <summary>Frees <paramref name="owner"/>'s whole list.</summary>
		public void Release(long owner)
		{
			HashSet<string> blocks;
			if (m_byOwner.TryGetValue(owner, out blocks))
			{
				foreach (var block in blocks)
					m_byBlock.Remove(block);
				m_byOwner.Remove(owner);
			}

			m_active.Remove(owner);
		}

		public void Clear()
		{
			m_byBlock.Clear();
			m_byOwner.Clear();
			m_active.Clear();
		}

		private void Take(long owner, string block, double now)
		{
			Holder holder;
			if (m_byBlock.TryGetValue(block, out holder) && holder.Owner != owner)
				Release(holder.Owner, block); // lapsed, or taken over
			m_byBlock[block] = new Holder { Owner = owner, RenewedAt = now };
			HashSet<string> blocks;
			if (!m_byOwner.TryGetValue(owner, out blocks))
				m_byOwner[owner] = blocks = new HashSet<string>();
			blocks.Add(block);
		}

		private sealed class Holder
		{
			public long Owner;

			public double RenewedAt;
		}
	}
}
