using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using KontroXXL.Core.Ipc;

namespace KontroXXL.Desktop.ViewModels;

/// <summary>NAS sekmesi: ozet, havuzlar, uyarilar, servisler.</summary>
public sealed partial class NasViewModel : ObservableObject
{
    [ObservableProperty] bool _online;
    [ObservableProperty] bool _keyUsable;
    [ObservableProperty] bool _moduleEnabled;
    [ObservableProperty] int _cpu;
    [ObservableProperty] int _temp;
    [ObservableProperty] double _load;
    [ObservableProperty] double _rx;
    [ObservableProperty] double _tx;
    [ObservableProperty] int _alertCount;
    [ObservableProperty] string _uptime = "";
    [ObservableProperty] string _memory = "";

    public ObservableCollection<PoolRow> Pools { get; } = new();
    public ObservableCollection<AlertRow> Alerts { get; } = new();
    public ObservableCollection<ServiceRow> Services { get; } = new();

    public HistorySeries NetHistory { get; } = new();

    /// <summary>Ust seritte gorunen tek satirlik durum.</summary>
    public string StatusText =>
        !ModuleEnabled ? "NAS modülü kapalı"
        : !KeyUsable ? "API anahtarı yok veya geçersiz"
        : Online ? "Bağlı" : "Bağlantı yok";

    /// <summary>
    /// Ag etkinligi. WinForms surumunun kurali korundu: toplam 0,1 Mbps'in altinda
    /// KB/s gosterilir, yoksa Mbps.
    /// </summary>
    public string NetText => Rx + Tx < 0.1
        ? $"{Rx * 1024:F0} RX / {Tx * 1024:F0} TX KB/s"
        : $"{Rx:F1} RX / {Tx:F1} TX Mbps";

    public string LoadText => $"Load Avg: {Load:F2}";

    /// <summary>Listede gosterilecek uyari var mi (bos liste icin "uyari yok" metni).</summary>
    public bool HasAlerts => Alerts.Count > 0;

    public void Apply(NasState nas)
    {
        Online = nas.Online;
        KeyUsable = nas.KeyUsable;
        ModuleEnabled = nas.Enabled;
        Cpu = nas.Cpu;
        Temp = nas.Temp;
        Load = nas.Load;
        Rx = nas.Rx;
        Tx = nas.Tx;
        AlertCount = nas.AlertCount;
        Uptime = nas.Uptime;
        Memory = nas.Memory;

        NetHistory.Add(nas.Rx + nas.Tx);

        Sync(Pools, nas.Pools, (row, p) => { row.Name = p.Name; row.UsedPercent = p.UsedPercent; },
             p => new PoolRow { Name = p.Name, UsedPercent = p.UsedPercent });

        Sync(Alerts, nas.Alerts, (row, a) => { row.Level = a.Level; row.Text = a.Text; },
             a => new AlertRow { Level = a.Level, Text = a.Text });

        Sync(Services, nas.Services, (row, s) => { row.Name = s.Name; row.Running = s.Running; },
             s => new ServiceRow { Name = s.Name, Running = s.Running });

        OnPropertyChanged(nameof(HasAlerts));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(NetText));
        OnPropertyChanged(nameof(LoadText));
    }

    /// <summary>
    /// Listeyi YERINDE gunceller: ayni uzunlukta kalirsa tek bir satir bile yeniden
    /// olusturulmaz. WinForms'taki "imza karsilastir, degismediyse dokunma" hilesinin
    /// karsiligi; saniyede bir tum listeyi yeniden kurmak secimi ve kaydirmayi sifirlar.
    /// </summary>
    static void Sync<TRow, TSrc>(ObservableCollection<TRow> target, IList<TSrc> source,
                                 Action<TRow, TSrc> update, Func<TSrc, TRow> create)
    {
        for (int i = 0; i < source.Count; i++)
        {
            if (i < target.Count) update(target[i], source[i]);
            else target.Add(create(source[i]));
        }
        while (target.Count > source.Count) target.RemoveAt(target.Count - 1);
    }
}
