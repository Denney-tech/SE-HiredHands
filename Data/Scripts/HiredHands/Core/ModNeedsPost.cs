using System.Collections.Generic;
using System.Text;

namespace HiredHands.Core
{
	/// <summary>
	/// iSurvival's NEEDS channel (mod compatibility, 2026-12-09; its published format, used without its code): it skips
	/// bots unless a mod lists them. A post "PEPCONEEDS1|source|rate|id,id,..." replaces that source's list, holds at most
	/// 64 character entity ids, and is dropped after 20 s of silence, so the list is posted every
	/// <see cref="EverySeconds"/>. Rate 1 is exactly a player's pace.
	/// </summary>
	public static class ModNeedsPost
	{
		/// <summary>The mod-message channel (on this machine, no network).</summary>
		public const long Channel = 7311012002L;

		public const string Source = "HiredHands";

		public const int MaxIds = 64;

		public const int EverySeconds = 5;

		/// <summary>The posts for <paramref name="ids"/>: one per 64 ids, the first as "HiredHands", then "HiredHands2"
		/// and on; <paramref name="lastPosts"/> sources posted last time and not needed now get an empty list.</summary>
		public static List<string> Messages(IList<long> ids, int lastPosts)
		{
			var result = new List<string>();
			int count = ids == null ? 0 : ids.Count;
			int posts = (count + MaxIds - 1) / MaxIds;
			for (int p = 0; p < posts || p < lastPosts; p++)
			{
				var sb = new StringBuilder("PEPCONEEDS1|").Append(Source);
				if (p > 0)
					sb.Append(p + 1);
				sb.Append("|1|");
				for (int i = p * MaxIds; i < count && i < (p + 1) * MaxIds; i++)
				{
					if (i > p * MaxIds)
						sb.Append(',');
					sb.Append(ids[i]);
				}

				result.Add(sb.ToString());
			}

			return result;
		}

		/// <summary>How many sources <see cref="Messages"/> used (the next call's lastPosts).</summary>
		public static int Posts(int count)
		{
			return (count + MaxIds - 1) / MaxIds;
		}
	}
}
