using System;
using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// Every radio line set and conversation the server loaded (<see cref="RadioLineFile"/>), and the choice of what one
	/// crew member says.
	/// <para>A line for a speaker and an event: the sets that match the speaker; if any of them is a Replace set with
	/// lines for the event, only the Replace sets' lines; of those, lines for the listener's gender or none, and lines
	/// with "{0}" only when there is a detail. Empty texts are never said.</para>
	/// <para>A conversation is cast from the crew in free time, one speaker per part. A speaker whose banter a Replace
	/// set takes over (a droid, say) only takes parts that name its model, so it never joins small talk written for
	/// others.</para>
	/// </summary>
	public class RadioCatalog
	{
		public const int MaxTextLength = 200;

		private readonly List<RadioLineSet> m_sets = new List<RadioLineSet>();
		private readonly List<RadioConversation> m_conversations = new List<RadioConversation>();

		public int SetCount
		{
			get { return m_sets.Count; }
		}

		public int ConversationCount
		{
			get { return m_conversations.Count; }
		}

		public int LineCount
		{
			get
			{
				int n = 0;
				foreach (var s in m_sets)
					n += s.Lines.Count;
				foreach (var c in m_conversations)
					n += c.Lines.Count;
				return n;
			}
		}

		/// <summary>Adds a file's sets and conversations after repairing or dropping what is wrong, one warning each
		/// (prefixed with <paramref name="source"/>). Returns how many sets and conversations were added.</summary>
		public int Add(RadioLineFile file, string source, List<string> warnings)
		{
			bool noSets = file == null || file.Sets == null || file.Sets.Count == 0;
			bool noTalks = file == null || file.Conversations == null || file.Conversations.Count == 0;
			if (noSets && noTalks)
			{
				Warn(warnings, source, "no <Set> or <Conversation> entries.");
				return 0;
			}

			int added = 0;
			for (int i = 0; !noSets && i < file.Sets.Count; i++)
			{
				var set = Clean(file.Sets[i], source + " set " + (i + 1), warnings);
				if (set != null)
				{
					m_sets.Add(set);
					added++;
				}
			}

			for (int i = 0; !noTalks && i < file.Conversations.Count; i++)
			{
				var talk = Clean(file.Conversations[i], source + " conversation " + (i + 1), warnings);
				if (talk != null)
				{
					m_conversations.Add(talk);
					added++;
				}
			}

			return added;
		}

		/// <summary>Which switch an event falls under: greetings, banter, or a work report when any set has lines for
		/// it; <see cref="RadioKind.None"/> otherwise.</summary>
		public RadioKind KindOf(string eventName)
		{
			if (string.IsNullOrEmpty(eventName))
				return RadioKind.None;
			if (Same(eventName, RadioLines.Greeted))
				return RadioKind.Greeting;
			if (Same(eventName, RadioLines.Banter))
				return RadioKind.Banter;
			foreach (var s in m_sets)
			{
				if (Covers(s, eventName))
					return RadioKind.WorkReport;
			}

			return RadioKind.None;
		}

		/// <summary>A line for <paramref name="speaker"/> about <paramref name="eventName"/>, picked by
		/// <paramref name="roll"/> in [0,1); null when there is nothing to say.</summary>
		/// <param name="listener">The gender of the player spoken to (greetings), or empty.</param>
		public string Line(RadioSpeaker speaker, string eventName, string detail, string listener, double roll)
		{
			if (speaker == null || string.IsNullOrEmpty(eventName))
				return null;
			var matching = new List<RadioLineSet>();
			bool replaced = false;
			foreach (var s in m_sets)
			{
				if (!Matches(s.Models, s.Genders, s.Roles, speaker))
					continue;
				matching.Add(s);
				if (s.Replace && Covers(s, eventName))
					replaced = true;
			}

			bool hasDetail = !string.IsNullOrWhiteSpace(detail);
			var usable = new List<string>();
			foreach (var s in matching)
			{
				if (replaced && !s.Replace)
					continue;
				foreach (var l in s.Lines)
				{
					if (!Same(l.Event, eventName) || l.Text.Length == 0)
						continue;
					if (l.Listener.Length > 0 && !Same(l.Listener, listener))
						continue;
					if (l.Mood.Length > 0 && !Same(l.Mood, speaker.Mood))
						continue;
					if (!hasDetail && l.Text.Contains("{0}"))
						continue;
					usable.Add(l.Text);

					// A line in the speaker's mood comes up twice as often as a plain one.
					if (l.Mood.Length > 0)
						usable.Add(l.Text);
				}
			}

			if (usable.Count == 0)
				return null;
			string line = usable[Index(usable.Count, roll)];
			return hasDetail ? line.Replace("{0}", detail.Trim()) : line;
		}

		/// <summary>
		/// A conversation among <paramref name="speakers"/>, each speaking at most one part: of those that can be cast,
		/// the one <paramref name="pick"/> chooses, with speakers tried from the one <paramref name="first"/> chooses.
		/// Null when none can be cast. Each line's <see cref="RadioScriptLine.Speaker"/> indexes
		/// <paramref name="speakers"/>.
		/// </summary>
		public List<RadioScriptLine> Converse(List<RadioSpeaker> speakers, double pick, double first)
		{
			if (speakers == null || speakers.Count < 2)
				return null;
			int start = Index(speakers.Count, first);
			var castable = new List<RadioConversation>();
			var casts = new List<int[]>();
			foreach (var c in m_conversations)
			{
				var cast = Cast(c, speakers, start);
				if (cast != null)
				{
					castable.Add(c);
					casts.Add(cast);
				}
			}

			if (castable.Count == 0)
				return null;
			int k = Index(castable.Count, pick);
			return Script(castable[k], casts[k], speakers);
		}

		private static int Index(int count, double roll)
		{
			return Math.Max(0, Math.Min(count - 1, (int)(roll * count)));
		}

		private static List<RadioScriptLine> Script(RadioConversation c, int[] cast, List<RadioSpeaker> speakers)
		{
			var script = new List<RadioScriptLine>();
			for (int i = 0; i < c.Lines.Count; i++)
			{
				int who = cast[c.Lines[i].Part - 1];
				int other = -1;
				if (i > 0)
					other = cast[c.Lines[i - 1].Part - 1];
				for (int j = i + 1; other < 0 && j < c.Lines.Count; j++)
				{
					int next = cast[c.Lines[j].Part - 1];
					if (next != who)
						other = next;
				}

				string name = other >= 0 ? speakers[other].Name : string.Empty;
				script.Add(new RadioScriptLine { Speaker = who, Text = c.Lines[i].Text.Replace("{0}", name ?? string.Empty) });
			}

			return script;
		}

		private static bool Matches(List<string> models, List<string> genders, List<string> roles, RadioSpeaker speaker)
		{
			if (roles.Count > 0 && !Contains(roles, speaker.Role.ToString()))
				return false;
			if (genders.Count > 0 && !Contains(genders, speaker.Gender))
				return false;
			if (models.Count == 0)
				return true;
			foreach (string m in speaker.Models)
			{
				if (Contains(models, m))
					return true;
			}

			return false;
		}

		private static bool Covers(RadioLineSet s, string eventName)
		{
			foreach (var l in s.Lines)
			{
				if (Same(l.Event, eventName))
					return true;
			}

			return false;
		}

		private static bool Contains(List<string> list, string value)
		{
			foreach (string s in list)
			{
				if (Same(s, value))
					return true;
			}

			return false;
		}

		private static bool Same(string a, string b)
		{
			return string.Equals(a ?? string.Empty, b ?? string.Empty, StringComparison.OrdinalIgnoreCase);
		}

		private static void Warn(List<string> warnings, string where, string text)
		{
			if (warnings != null)
				warnings.Add("Radio lines, " + where + ": " + text);
		}

		/// <summary>A trimmed copy of the set, or null when nothing of it can be used.</summary>
		private static RadioLineSet Clean(RadioLineSet given, string where, List<string> warnings)
		{
			if (given == null)
				return null;
			var s = new RadioLineSet { Name = (given.Name ?? string.Empty).Trim(), Replace = given.Replace };
			if (s.Name.Length > 0)
				where += " (" + s.Name + ")";
			s.Models = Names(given.Models);
			s.Genders = Names(given.Genders);
			if (!CleanRoles(given.Roles, s.Roles, where, warnings))
			{
				Warn(warnings, where, "none of its roles exist; the set is skipped.");
				return null;
			}

			foreach (var l in given.Lines ?? new List<RadioLineEntry>())
			{
				var line = CleanLine(l, where, true, warnings);
				if (line != null)
					s.Lines.Add(line);
			}

			if (s.Lines.Count == 0)
			{
				Warn(warnings, where, "no usable <Line> entries; the set is skipped.");
				return null;
			}

			return s;
		}

		/// <summary>A trimmed copy of the conversation, or null (with a warning) when it can't be spoken as written.</summary>
		private static RadioConversation Clean(RadioConversation given, string where, List<string> warnings)
		{
			if (given == null)
				return null;
			var c = new RadioConversation { Name = (given.Name ?? string.Empty).Trim() };
			if (c.Name.Length > 0)
				where += " (" + c.Name + ")";
			var parts = given.Parts ?? new List<RadioConversationPart>();
			if (parts.Count < 2 || parts.Count > RadioConversation.MaxParts)
			{
				Warn(warnings, where, "needs 2 to " + RadioConversation.MaxParts + " <Part> entries; it is skipped.");
				return null;
			}

			foreach (var p in parts)
			{
				var part = new RadioConversationPart();
				if (p != null)
				{
					part.Models = Names(p.Models);
					part.Genders = Names(p.Genders);
					if (!CleanRoles(p.Roles, part.Roles, where, warnings))
					{
						Warn(warnings, where, "a part's roles don't exist; it is skipped.");
						return null;
					}
				}

				c.Parts.Add(part);
			}

			var spoke = new bool[c.Parts.Count];
			foreach (var l in given.Lines ?? new List<RadioLineEntry>())
			{
				var line = CleanLine(l, where, false, warnings);
				if (line == null)
					continue;
				if (line.Part < 1 || line.Part > c.Parts.Count)
				{
					Warn(warnings, where, "'" + line.Text + "' has Part " + line.Part + ", not 1 to " + c.Parts.Count + "; it is skipped.");
					continue;
				}

				if (line.Text.Length == 0)
					continue;
				spoke[line.Part - 1] = true;
				c.Lines.Add(line);
			}

			for (int i = 0; i < spoke.Length; i++)
			{
				if (!spoke[i])
				{
					Warn(warnings, where, "part " + (i + 1) + " never speaks; it is skipped.");
					return null;
				}
			}

			return c;
		}

		/// <summary>Copies the known role names; false when roles were listed but none is known.</summary>
		private static bool CleanRoles(List<string> given, List<string> into, string where, List<string> warnings)
		{
			var names = Names(given);
			foreach (string r in names)
			{
				CrewRole role;
				if (CrewRoles.TryParse(r, out role))
					into.Add(role.ToString());
				else
					Warn(warnings, where, "'" + r + "' is not a role; it is ignored.");
			}

			return names.Count == 0 || into.Count > 0;
		}

		private static RadioLineEntry CleanLine(RadioLineEntry l, string where, bool needsEvent, List<string> warnings)
		{
			if (l == null)
				return null;
			var line = new RadioLineEntry
			{
				Event = (l.Event ?? string.Empty).Trim(),
				Listener = (l.Listener ?? string.Empty).Trim(),
				Mood = (l.Mood ?? string.Empty).Trim(),
				Text = (l.Text ?? string.Empty).Trim(),
				Part = l.Part,
			};
			if (needsEvent && line.Event.Length == 0)
			{
				Warn(warnings, where, "a line without an Event is skipped: '" + line.Text + "'.");
				return null;
			}

			string rest = line.Text.Replace("{0}", string.Empty);
			if (rest.Contains("{") || rest.Contains("}") || line.Text.IndexOf("{0}", StringComparison.Ordinal) != line.Text.LastIndexOf("{0}", StringComparison.Ordinal))
			{
				Warn(warnings, where, "'" + line.Text + "' may use {0} once and no other braces; it is skipped.");
				return null;
			}

			if (line.Text.Length > MaxTextLength)
			{
				Warn(warnings, where, "'" + line.Text.Substring(0, 40) + "...' is longer than " + MaxTextLength + " characters; it is cut.");
				line.Text = line.Text.Substring(0, MaxTextLength);
			}

			return line;
		}

		private static List<string> Names(List<string> given)
		{
			var list = new List<string>();
			if (given == null)
				return list;
			foreach (string n in given)
			{
				if (!string.IsNullOrWhiteSpace(n))
					list.Add(n.Trim());
			}

			return list;
		}

		/// <summary>Whether every line of the part that has a mood is in the speaker's mood.</summary>
		private static bool MoodFits(RadioConversation c, int part, RadioSpeaker speaker)
		{
			foreach (var l in c.Lines)
			{
				if (l.Part == part && l.Mood.Length > 0 && !Same(l.Mood, speaker.Mood))
					return false;
			}

			return true;
		}

		/// <summary>One distinct speaker per part, trying speakers from <paramref name="start"/> on; null if no
		/// assignment gives every part a speaker. An earlier part gives up its speaker when a later part needs it (at most
		/// four parts, so trying every assignment is cheap).</summary>
		private int[] Cast(RadioConversation c, List<RadioSpeaker> speakers, int start)
		{
			if (c.Parts.Count > speakers.Count)
				return null;
			var cast = new int[c.Parts.Count];
			var used = new bool[speakers.Count];
			return CastFrom(c, speakers, start, 0, cast, used) ? cast : null;
		}

		/// <summary>Casts part <paramref name="p"/> and the ones after it; false when they can't all be cast.</summary>
		private bool CastFrom(RadioConversation c, List<RadioSpeaker> speakers, int start, int p, int[] cast, bool[] used)
		{
			if (p == c.Parts.Count)
				return true;
			for (int n = 0; n < speakers.Count; n++)
			{
				int i = (start + n) % speakers.Count;
				if (used[i] || !MayTake(c.Parts[p], speakers[i]) || !MoodFits(c, p + 1, speakers[i]))
					continue;
				cast[p] = i;
				used[i] = true;
				if (CastFrom(c, speakers, start, p + 1, cast, used))
					return true;
				used[i] = false;
			}

			cast[p] = -1;
			return false;
		}

		private bool MayTake(RadioConversationPart part, RadioSpeaker speaker)
		{
			if (!Matches(part.Models, part.Genders, part.Roles, speaker))
				return false;
			if (part.Models.Count > 0)
				return true;
			foreach (var s in m_sets)
			{
				if (s.Replace && Covers(s, RadioLines.Banter) && Matches(s.Models, s.Genders, s.Roles, speaker))
					return false;
			}

			return true;
		}
	}
}
