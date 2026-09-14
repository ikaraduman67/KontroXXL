using System.Collections;
using System.Collections.Specialized;

namespace KontroXXL.Desktop.ViewModels;

/// <summary>
/// Kucuk gecmis grafiklerini besleyen halka tampon.
/// </summary>
/// <remarks>
/// Gecmis SERVISTE tutulmuyor: servisin isi LCD, arayuz ise her an kapanip acilabilir.
/// Bu yuzden gecmis istemci tarafinda yasar ve arayuz kapatilinca kaybolur — bilincli
/// bir takas, cunku alternatifi servise bir zaman serisi deposu eklemek olurdu.
/// </remarks>
public sealed class HistorySeries : IEnumerable<double>, INotifyCollectionChanged
{
    readonly double[] _values;
    int _count;
    int _head;

    public HistorySeries(int capacity = 60)
    {
        Capacity = Math.Max(2, capacity);
        _values = new double[Capacity];
    }

    public int Capacity { get; }

    public event NotifyCollectionChangedEventHandler? CollectionChanged;

    /// <summary>En eskiden en yeniye dogru degerler.</summary>
    public IReadOnlyList<double> Values
    {
        get
        {
            var copy = new double[_count];
            for (int i = 0; i < _count; i++)
                copy[i] = _values[(_head - _count + i + Capacity) % Capacity];
            return copy;
        }
    }

    public double Latest => _count == 0 ? 0 : _values[(_head - 1 + Capacity) % Capacity];

    public double Max
    {
        get
        {
            double m = 0;
            foreach (double v in Values) if (v > m) m = v;
            return m;
        }
    }

    public IEnumerator<double> GetEnumerator() => Values.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public void Add(double value)
    {
        _values[_head] = value;
        _head = (_head + 1) % Capacity;
        if (_count < Capacity) _count++;

        CollectionChanged?.Invoke(this,
            new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
