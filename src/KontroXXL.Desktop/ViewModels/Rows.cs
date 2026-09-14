using CommunityToolkit.Mvvm.ComponentModel;

namespace KontroXXL.Desktop.ViewModels;

/// <summary>Listelerdeki tek satirlar. Ekran icin sade gorunumler; mantik tasimazlar.</summary>
public sealed partial class PoolRow : ObservableObject
{
    [ObservableProperty] string _name = "";
    [ObservableProperty] int _usedPercent;
}

public sealed partial class AppRow : ObservableObject
{
    [ObservableProperty] string _name = "";
    [ObservableProperty] string _state = "";
    [ObservableProperty] bool _running;
}

public sealed partial class AlertRow : ObservableObject
{
    [ObservableProperty] string _level = "";
    [ObservableProperty] string _text = "";
}

public sealed partial class ServiceRow : ObservableObject
{
    [ObservableProperty] string _name = "";
    [ObservableProperty] bool _running;
}
