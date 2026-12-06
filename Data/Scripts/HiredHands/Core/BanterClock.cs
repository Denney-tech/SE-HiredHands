using System;
using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// When one grid's crew talk in their free time (user, 2026-11-27): clusters of lines (a conversation, or one
	/// line from a crew member alone), <see cref="MinGapSeconds"/> to <see cref="MaxGapSeconds"/> apart, each line
	/// <see cref="MinPauseSeconds"/> to <see cref="MaxPauseSeconds"/> after the one before, so a long conversation
	/// never arrives all at once.
	/// </summary>
	public class BanterClock
	{
		public const double MinGapSeconds = 240;
		public const double MaxGapSeconds = 480;
		public const double MinPauseSeconds = 5;
		public const double MaxPauseSeconds = 9;

		/// <summary>How soon to look again when nobody could talk or nobody would hear.</summary>
		public const double RetrySeconds = 60;

		private readonly List<BanterLine> m_queue = new List<BanterLine>();
		private double m_nextAt = -1;

		/// <summary>Lines still to be said.</summary>
		public int Pending
		{
			get { return m_queue.Count; }
		}

		/// <summary>Whether a new cluster may start now. The first call only sets the clock: a grid's crew don't talk
		/// the moment they arrive.</summary>
		public bool IsDue(double now, Random rng)
		{
			if (m_nextAt < 0)
			{
				m_nextAt = now + Gap(rng);
				return false;
			}

			return m_queue.Count == 0 && now >= m_nextAt;
		}

		/// <summary>Queues a cluster: (crew id, text) pairs in order, the first now.</summary>
		public void Play(IList<KeyValuePair<string, string>> lines, double now, Random rng)
		{
			double at = now;
			for (int i = 0; i < lines.Count; i++)
			{
				if (i > 0)
					at += MinPauseSeconds + (rng.NextDouble() * (MaxPauseSeconds - MinPauseSeconds));
				m_queue.Add(new BanterLine { CrewId = lines[i].Key, Text = lines[i].Value, At = at });
			}

			m_nextAt = at + Gap(rng);
		}

		/// <summary>Nobody could talk or hear: look again in <see cref="RetrySeconds"/>.</summary>
		public void Skip(double now)
		{
			m_nextAt = now + RetrySeconds;
		}

		/// <summary>The lines whose time has come, oldest first.</summary>
		public List<BanterLine> TakeDue(double now)
		{
			var due = new List<BanterLine>();
			while (m_queue.Count > 0 && m_queue[0].At <= now)
			{
				due.Add(m_queue[0]);
				m_queue.RemoveAt(0);
			}

			return due;
		}

		/// <summary>Drops what a crew member had still to say (it left, died, or went back to work).</summary>
		public void Silence(string crewId)
		{
			m_queue.RemoveAll(l => l.CrewId == crewId);
		}

		private static double Gap(Random rng)
		{
			return MinGapSeconds + (rng.NextDouble() * (MaxGapSeconds - MinGapSeconds));
		}
	}
}
