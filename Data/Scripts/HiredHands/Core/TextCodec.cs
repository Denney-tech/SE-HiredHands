using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace HiredHands.Core
{
	/// <summary>
	/// Lines of tab-separated fields, with backslash escapes for tab, newline and backslash. Used for the world
	/// storage files and for every network message, so one tested format carries all of the mod's data. It needs
	/// nothing beyond strings, which keeps it inside the mod whitelist and runnable by the offline harness.
	/// </summary>
	public static class TextCodec
	{
		public static string Escape(string value)
		{
			if (string.IsNullOrEmpty(value))
				return string.Empty;
			var sb = new StringBuilder(value.Length + 8);
			foreach (char c in value)
			{
				switch (c)
				{
					case '\\': sb.Append("\\\\"); break;
					case '\t': sb.Append("\\t"); break;
					case '\n': sb.Append("\\n"); break;
					case '\r': sb.Append("\\r"); break;
					default: sb.Append(c); break;
				}
			}

			return sb.ToString();
		}

		public static string Unescape(string value)
		{
			if (string.IsNullOrEmpty(value) || value.IndexOf('\\') < 0)
				return value ?? string.Empty;
			var sb = new StringBuilder(value.Length);
			for (int i = 0; i < value.Length; i++)
			{
				char c = value[i];
				if (c != '\\' || i + 1 >= value.Length)
				{
					sb.Append(c);
					continue;
				}

				char n = value[++i];
				switch (n)
				{
					case 't': sb.Append('\t'); break;
					case 'n': sb.Append('\n'); break;
					case 'r': sb.Append('\r'); break;
					default: sb.Append(n); break;
				}
			}

			return sb.ToString();
		}

		/// <summary>Splits a document into lines, then each line into unescaped fields. Blank lines are skipped.</summary>
		public static List<string[]> Parse(string text)
		{
			var rows = new List<string[]>();
			if (string.IsNullOrEmpty(text))
				return rows;
			foreach (string rawLine in text.Split('\n'))
			{
				string line = rawLine.TrimEnd('\r');
				if (line.Length == 0)
					continue;
				string[] parts = line.Split('\t');
				for (int i = 0; i < parts.Length; i++)
					parts[i] = Unescape(parts[i]);
				rows.Add(parts);
			}

			return rows;
		}

		public static string Field(string[] row, int index)
		{
			return row != null && index < row.Length ? row[index] : string.Empty;
		}

		public static long ReadLong(string[] row, int index)
		{
			long v;
			return long.TryParse(Field(row, index), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0L;
		}

		public static int ReadInt(string[] row, int index)
		{
			int v;
			return int.TryParse(Field(row, index), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
		}

		public static float ReadFloat(string[] row, int index)
		{
			float v;
			return float.TryParse(Field(row, index), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0f;
		}

		public static double ReadDouble(string[] row, int index)
		{
			double v;
			return double.TryParse(Field(row, index), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0d;
		}

		public static bool ReadBool(string[] row, int index)
		{
			return Field(row, index) == "1";
		}

		public static LineWriter Line(StringBuilder sb)
		{
			return new LineWriter(sb);
		}

		/// <summary>Builds one line. Values are formatted invariantly and escaped.</summary>
		public class LineWriter
		{
			private readonly StringBuilder m_sb;
			private bool m_first = true;

			public LineWriter(StringBuilder sb)
			{
				m_sb = sb;
			}

			public LineWriter Add(string value)
			{
				if (!m_first)
					m_sb.Append('\t');
				m_first = false;
				m_sb.Append(Escape(value));
				return this;
			}

			public LineWriter Add(long value)
			{
				return Add(value.ToString(CultureInfo.InvariantCulture));
			}

			public LineWriter Add(int value)
			{
				return Add(value.ToString(CultureInfo.InvariantCulture));
			}

			public LineWriter Add(float value)
			{
				return Add(value.ToString("R", CultureInfo.InvariantCulture));
			}

			public LineWriter Add(double value)
			{
				return Add(value.ToString("R", CultureInfo.InvariantCulture));
			}

			public LineWriter Add(bool value)
			{
				return Add(value ? "1" : "0");
			}

			public void End()
			{
				m_sb.Append('\n');
			}
		}
	}
}
