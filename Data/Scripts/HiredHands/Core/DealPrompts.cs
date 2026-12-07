using System;
using System.Collections.Generic;
using System.Globalization;

namespace HiredHands.Core
{
	/// <summary>
	/// The deals waiting on the player (user, 2026-12-06: answered by clicking on the prompt). The server sends each
	/// proposal to whoever may answer it and withdraws it when the deal closes; a prompt also lapses when the crew
	/// member stops waiting (<see cref="AnswerSeconds"/>, the plugin's 2 minutes). A new proposal from the same crew
	/// member replaces its old one of the same kind: a deal and a raise from one crew member show side by side.
	/// </summary>
	public class DealPrompts
	{
		/// <summary>How long a crew member waits for an answer.</summary>
		public const float AnswerSeconds = 120f;

		/// <summary>The most shown at once; older ones give way.</summary>
		public const int MaxShown = 4;

		/// <summary>The kind of a raise's prompt (<see cref="DealPrompt.Kind"/>).</summary>
		public const string RaiseKind = "raise";

		private readonly List<DealPrompt> m_open = new List<DealPrompt>();

		/// <summary>Oldest first.</summary>
		public IList<DealPrompt> Open
		{
			get { return m_open.AsReadOnly(); }
		}

		/// <summary>The answer to send: yes or no to that crew member's deal.</summary>
		public static Request Answer(DealPrompt p, bool yes)
		{
			return new Request { Kind = RequestKind.DealAnswer, CrewId = p != null ? p.CrewId : string.Empty, Name = p != null ? p.Kind ?? string.Empty : string.Empty, Proposal = p != null ? p.Proposal : 0, Flag = yes };
		}

		/// <summary>"1:45" left.</summary>
		public static string TimeLeft(DealPrompt p, float now)
		{
			int s = p == null ? 0 : Math.Max(0, (int)Math.Ceiling(p.Until - now));
			return (s / 60).ToString(CultureInfo.InvariantCulture) + ":" + (s % 60).ToString("00", CultureInfo.InvariantCulture);
		}

		public void Add(string crewId, string name, string text, float now, string kind = "", long proposal = 0)
		{
			if (string.IsNullOrEmpty(crewId))
				return;
			Close(crewId, kind);
			m_open.Add(new DealPrompt { CrewId = crewId, Name = name ?? string.Empty, Text = text ?? string.Empty, Kind = kind ?? string.Empty, Proposal = proposal, Until = now + AnswerSeconds });
			while (m_open.Count > MaxShown)
				m_open.RemoveAt(0);
		}

		/// <summary>Takes the crew member's prompt of that kind away (with <paramref name="proposal"/> not 0, only that
		/// proposal's: a late close never takes a newer prompt); whether there was one.</summary>
		public bool Close(string crewId, string kind = "", long proposal = 0)
		{
			string k = kind ?? string.Empty;
			return m_open.RemoveAll(p => p.CrewId == crewId && p.Kind == k && (proposal == 0 || p.Proposal == proposal)) > 0;
		}

		/// <summary>Drops the prompts that lapsed; whether any did.</summary>
		public bool Expire(float now)
		{
			return m_open.RemoveAll(p => p.Until <= now) > 0;
		}
	}
}
