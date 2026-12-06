using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Shared.Config;

public class PluginConfig : IPluginConfig
{
    public event PropertyChangedEventHandler PropertyChanged;

    protected void SetValue<T>(ref T field, T value, [CallerMemberName] string propName = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;

        field = value;

        OnPropertyChanged(propName);
    }

    protected virtual void OnPropertyChanged([CallerMemberName] string propName = "")
    {
        PropertyChangedEventHandler propertyChanged = PropertyChanged;
        if (propertyChanged == null)
            return;

        propertyChanged(this, new PropertyChangedEventArgs(propName));
    }

    private bool enabled = true;

    // These defaults apply to both the client and the dedicated server, and match the game's own rules.
    private int botRemovalRangeMeters = HiredHands.Core.BotRemoval.GameRangeMeters;
    private bool keepCrewWhenNobodyOnline;

    public bool Enabled
    {
        get => enabled;
        set => SetValue(ref enabled, value);
    }

    public int BotRemovalRangeMeters
    {
        get => botRemovalRangeMeters;
        set => SetValue(ref botRemovalRangeMeters, value);
    }

    public bool KeepCrewWhenNobodyOnline
    {
        get => keepCrewWhenNobodyOnline;
        set => SetValue(ref keepCrewWhenNobodyOnline, value);
    }
}
