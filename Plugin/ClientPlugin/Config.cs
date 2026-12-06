using System.Xml.Serialization;
using ClientPlugin.Settings;
using ClientPlugin.Settings.Elements;
using HiredHands.Core;
using Shared.Config;

namespace ClientPlugin;

/// <summary>
/// The Pulsar settings screen. The values live in <see cref="PluginConfig"/>, shared with the dedicated server build;
/// these properties only carry the screen's controls, so they are not saved a second time.
/// </summary>
public class Config : PluginConfig
{
    public readonly string Title = "Hired Hands";

    [Separator("Bots far from players")]
    [Slider(
        BotRemoval.MinRangeMeters,
        5000f,
        50f,
        SliderAttribute.SliderType.Integer,
        description: "The game removes any bot farther than this from every player every 2 minutes (game default 400 m). " +
            "Near planets with fauna, removal starts 600 m further out. Applies to every bot. " +
            "Crew come back from standby within this range minus 150 m.",
        unit: "m"
    )]
    [XmlIgnore]
    public int RemovalRange
    {
        get => BotRemovalRangeMeters;
        set => BotRemovalRangeMeters = value;
    }

    [Checkbox(description: "With nobody online the game removes every bot, so crew go on standby. Tick to keep Hired Hands crew working.")]
    [XmlIgnore]
    public bool KeepCrewOnEmptyServer
    {
        get => KeepCrewWhenNobodyOnline;
        set => KeepCrewWhenNobodyOnline = value;
    }

    public static readonly Config Default = new Config();
    public static readonly Config Current = ConfigStorage.Load();
}
