using System;
using Windows.System.Power;

namespace DynamicIsland.Services;

internal sealed record BatteryState(bool HasBattery, int Percent, bool Charging);

/// <summary>Raises <see cref="Plugged"/>, <see cref="Low"/> on a background thread.</summary>
internal sealed class BatteryService : IDisposable
{
    private bool _wasCharging;
    private int _lastWarned = 101;

    public event Action<BatteryState>? Plugged;
    public event Action<BatteryState>? Unplugged;
    public event Action<BatteryState>? Low;

    public BatteryState Current
    {
        get
        {
            try
            {
                bool has = PowerManager.BatteryStatus != BatteryStatus.NotPresent;
                bool charging = PowerManager.PowerSupplyStatus != PowerSupplyStatus.NotPresent;
                return new BatteryState(has, PowerManager.RemainingChargePercent, charging);
            }
            catch
            {
                return new BatteryState(false, 100, true);
            }
        }
    }

    public void Start()
    {
        _wasCharging = Current.Charging;
        PowerManager.PowerSupplyStatusChanged += OnChanged;
        PowerManager.RemainingChargePercentChanged += OnChanged;
    }

    private void OnChanged(object? sender, object e)
    {
        var s = Current;
        if (!s.HasBattery) return;

        if (s.Charging != _wasCharging)
        {
            _wasCharging = s.Charging;
            if (s.Charging) { _lastWarned = 101; Plugged?.Invoke(s); }
            else Unplugged?.Invoke(s);
            return;
        }

        if (!s.Charging && (s.Percent == 20 || s.Percent == 10 || s.Percent == 5) && s.Percent < _lastWarned)
        {
            _lastWarned = s.Percent;
            Low?.Invoke(s);
        }
    }

    public void Dispose()
    {
        PowerManager.PowerSupplyStatusChanged -= OnChanged;
        PowerManager.RemainingChargePercentChanged -= OnChanged;
    }
}
