using System.ComponentModel;

namespace Shared.Config;

public interface IPluginConfig : INotifyPropertyChanged
{
    // Enables the plugin
    bool Enabled { get; set; }

    // Bots farther than this from every player who controls something are removed every 2 minutes (the game: 400 m).
    // Fauna cleanup near planets with fauna reaches 600 m further (the game: 1 km). Applies to every bot.
    int BotRemovalRangeMeters { get; set; }

    // Keep Hired Hands crew when nobody is online (the game removes every bot then, so crew go on standby).
    bool KeepCrewWhenNobodyOnline { get; set; }
}
