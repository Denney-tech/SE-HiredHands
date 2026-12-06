using System.Collections.Generic;
using System.Linq;
using SEOfflineServer;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// The server reads Data/HiredHands/RadioLines.xml from every loaded mod: the mod's own built-in lines and the
    /// scenario test mod's set, whose bad line is reported in the log with the mod's name.
    /// </summary>
    public sealed class RadioLinesFromMods : Scenario
    {
        public override int MaxFrames => 900;

        public override IEnumerable<int> Run()
        {
            List<string> loaded = null;
            while (Frame < 800)
            {
                loaded = GameLogLines("[Hired Hands] Radio lines: ");
                if (loaded.Count >= 2)
                    break;
                yield return 30;
            }

            foreach (string line in loaded)
                Log(line.Trim());
            Check(loaded.Count >= 2, "radio lines were read from two mods");
            Check(loaded.Any(l => l.Contains(" lines from mod ") && Count(l, " lines from") >= 250), "this mod's built-in lines");
            Check(loaded.Any(l => l.Contains("1 sets, 2 lines from mod ")), "the test mod's set, without its bad line");
            var warned = GameLogLines("[Hired Hands] Radio lines, mod ");
            foreach (string line in warned)
                Log(line.Trim());
            Check(warned.Count == 1 && warned[0].Contains("without an Event"), "the bad line is reported, naming the mod");
            Check(GameLogLines("could not be read").Count == 0 && GameLogLines("[Hired Hands] ERROR").Count == 0, "no file failed and the mod logged no errors");
        }

        /// <summary>The number just before <paramref name="unit"/> in a log line ("259 lines from" gives 259).</summary>
        private static int Count(string line, string unit)
        {
            int end = line.IndexOf(unit, System.StringComparison.Ordinal);
            int start = end;
            while (start > 0 && char.IsDigit(line[start - 1]))
                start--;
            int n;
            return end > start && int.TryParse(line.Substring(start, end - start), out n) ? n : 0;
        }
    }
}
