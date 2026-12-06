using System;
using VRage.Utils;

namespace HiredHands.Game
{
	/// <summary>Lines in SpaceEngineers.log (and the dedicated server console), prefixed so they are easy to find.</summary>
	public static class Log
	{
		private const string Prefix = "[Hired Hands] ";

		public static void Info(string message)
		{
			MyLog.Default.WriteLineAndConsole(Prefix + message);
		}

		public static void Error(string where, Exception e)
		{
			MyLog.Default.WriteLineAndConsole(Prefix + "ERROR in " + where + ": " + e);
		}

		/// <summary>A problem with this mod itself, not with what a player or another mod gave it.</summary>
		public static void Error(string message)
		{
			MyLog.Default.WriteLineAndConsole(Prefix + "ERROR: " + message);
		}
	}
}
