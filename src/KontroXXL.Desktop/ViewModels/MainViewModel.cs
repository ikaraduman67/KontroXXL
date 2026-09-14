using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KontroXXL.Core.Ipc;
using KontroXXL.Desktop.Services;

namespace KontroXXL.Desktop.ViewModels;

/// <summary>Gezinme sekmeleri.</summary>
public enum DesktopPage { Pc, Nas, Apps, Quick, Settings }

/// <summary>
/// Pencerenin koku: baglanti durumu, gezinme ve alt ViewModel'ler.
/// </summary>
/// <remarks>
/// Avalonia tipine DOKUNMAZ (yalnizca CommunityToolkit.Mvvm), boylece ekran olmadan
/// test edilir. Arayuz thread'ine gecis cagiran tarafin isidir.
/// </remarks>
public sealed partial class MainViewModel : ObservableObject
{
    readonly ICommandSink _sink;

    public MainViewModel(ICommandSink sink, Func<string, Task<bool>>? confirm = null)
    {
        _sink = sink;
        confirm ??= _ => Task.FromResult(false);   // onay saglanmadiysa YIKICI komut GECMEZ

        Pc = new PcViewModel();
        Nas = new NasViewModel();
        Apps = new AppsViewModel(sink, Report);
        Quick = new QuickActionsViewModel(sink, Report, confirm);
        Settings = new SettingsViewModel(sink, Report);
    }

    public PcViewModel Pc { get; }
    public NasViewModel Nas { get; }
    public AppsViewModel Apps { get; }
    public QuickActionsViewModel Quick { get; }
    public SettingsViewModel Settings { get; }

    [ObservableProperty] DesktopPage _page = DesktopPage.Pc;
    [ObservableProperty] bool _isConnected;
    [ObservableProperty] string _serviceVersion = "";
    [ObservableProperty] string _lastMessage = "";

    /// <summary>Hic durum karesi geldi mi. false iken ekranda "veri bekleniyor" durur.</summary>
    [ObservableProperty] bool _hasState;

    /// <summary>Son karenin zamani (Unix saniye); 0 = hic gelmedi.</summary>
    [ObservableProperty] long _lastStateAt;

    /// <summary>Ust seritteki tek satirlik ozet.</summary>
    public string ConnectionText => IsConnected
        ? "Servise bağlı"
        : "Servis çalışmıyor — systemctl --user start kontroxxl";

    /// <summary>Komut dugmeleri aktif mi. Servis yoksa hicbiri calismaz.</summary>
    public bool CanCommand => IsConnected;

    public bool IsPcPage => Page == DesktopPage.Pc;
    public bool IsNasPage => Page == DesktopPage.Nas;
    public bool IsAppsPage => Page == DesktopPage.Apps;
    public bool IsQuickPage => Page == DesktopPage.Quick;
    public bool IsSettingsPage => Page == DesktopPage.Settings;

    [RelayCommand] void ShowPc() => Page = DesktopPage.Pc;
    [RelayCommand] void ShowNas() => Page = DesktopPage.Nas;
    [RelayCommand] void ShowApps() => Page = DesktopPage.Apps;
    [RelayCommand] void ShowQuick() => Page = DesktopPage.Quick;
    [RelayCommand] void ShowSettings() => Page = DesktopPage.Settings;

    /// <summary>Servisten gelen bir durum karesini tum alt ekranlara dagitir.</summary>
    public void Apply(StateMessage? state)
    {
        if (state is null) return;

        Pc.Apply(state.Pc);
        Nas.Apply(state.Nas);
        Apps.Apply(state.Nas);
        Quick.Apply(state.Lcd);
        Settings.Apply(state.Config);

        LastStateAt = state.Timestamp;
        HasState = true;
    }

    public void SetConnected(bool connected)
    {
        IsConnected = connected;
        if (!connected) LastMessage = "Servisle bağlantı yok.";
    }

    public void SetHello(HelloMessage hello) => ServiceVersion = hello.Service;

    void Report(string message) => LastMessage = message;

    partial void OnIsConnectedChanged(bool value)
    {
        OnPropertyChanged(nameof(ConnectionText));
        OnPropertyChanged(nameof(CanCommand));
    }

    partial void OnPageChanged(DesktopPage value)
    {
        OnPropertyChanged(nameof(IsPcPage));
        OnPropertyChanged(nameof(IsNasPage));
        OnPropertyChanged(nameof(IsAppsPage));
        OnPropertyChanged(nameof(IsQuickPage));
        OnPropertyChanged(nameof(IsSettingsPage));
    }
}
