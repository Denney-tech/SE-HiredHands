namespace HiredHands.Core
{
	/// <summary>One key with its modifiers.</summary>
	public sealed class KeyBinding
	{
		public KeyBinding(bool ctrl, bool alt, bool shift, string key)
		{
			Ctrl = ctrl;
			Alt = alt;
			Shift = shift;
			Key = key;
		}

		public bool Ctrl { get; private set; }

		public bool Alt { get; private set; }

		public bool Shift { get; private set; }

		/// <summary>The key's MyKeys name.</summary>
		public string Key { get; private set; }

		/// <summary>Reads "Ctrl+Alt+F" (any case, any order of modifiers; the key last).</summary>
		public static bool TryParse(string text, out KeyBinding binding)
		{
			binding = null;
			if (string.IsNullOrWhiteSpace(text))
				return false;
			var parts = text.Split('+');
			bool ctrl = false, alt = false, shift = false;
			for (int i = 0; i < parts.Length - 1; i++)
			{
				string m = parts[i].Trim().ToLowerInvariant();
				if (m == "ctrl" || m == "control")
					ctrl = true;
				else if (m == "alt")
					alt = true;
				else if (m == "shift")
					shift = true;
				else
					return false;
			}

			string key = parts[parts.Length - 1].Trim();
			if (key.Length == 0)
				return false;
			binding = new KeyBinding(ctrl, alt, shift, key);
			return true;
		}

		public override string ToString()
		{
			return (Ctrl ? "Ctrl+" : string.Empty) + (Alt ? "Alt+" : string.Empty) + (Shift ? "Shift+" : string.Empty) + Key;
		}
	}
}
