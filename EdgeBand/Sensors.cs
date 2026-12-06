using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using LibreHardwareMonitor.Hardware;
using static EdgeBand.Native;

namespace EdgeBand;

/// <summary>Instantané des mesures. null = capteur indisponible.</summary>
public sealed class Snapshot
{
    public string CpuName = "CPU";
    public float? CpuLoad, CpuTemp, CpuClockMHz, CpuPower;

    public string GpuName = "GPU";
    public float? GpuLoad, GpuTemp, GpuHotSpot, GpuClockMHz, GpuPower, GpuFanRpm;
    public float? VramUsedMB, VramTotalMB;

    public double? RamUsedGB, RamTotalGB;
}

/// <summary>
/// Lecture des capteurs. Charge CPU et RAM via Win32 (toujours disponibles, sans admin) ;
/// températures / GPU / fréquences via LibreHardwareMonitorLib.
/// </summary>
public sealed class Sensors : IDataSource<Snapshot>
{
    private Computer? _computer;
    private bool _lhmFailed;
    private long _prevIdle, _prevKernel, _prevUser;
    private IntPtr _pdhQuery, _pdhPerf, _pdhFreq;

    public void Open()
    {
        // Fréquence CPU effective sans admin : fréquence de base × % de performance.
        try
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out _pdhQuery) == 0
                && PdhAddEnglishCounter(_pdhQuery, @"\Processor Information(_Total)\% Processor Performance", IntPtr.Zero, out _pdhPerf) == 0
                && PdhAddEnglishCounter(_pdhQuery, @"\Processor Information(_Total)\Processor Frequency", IntPtr.Zero, out _pdhFreq) == 0)
                PdhCollectQueryData(_pdhQuery);
            else
                ClosePdh();
        }
        catch (Exception ex) { Log.Write("PDH indisponible : " + ex.Message); ClosePdh(); }

        try
        {
            _computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = false };
            _computer.Open();
            foreach (var h in _computer.Hardware)
                Log.Write($"Capteurs : {h.HardwareType} « {h.Name} » ({h.Sensors.Length} capteurs)");
        }
        catch (Exception ex)
        {
            _lhmFailed = true;
            Log.Write("LibreHardwareMonitor indisponible : " + ex.Message);
        }
        GetSystemTimes(out _prevIdle, out _prevKernel, out _prevUser);
    }

    public Snapshot Read()
    {
        var s = new Snapshot();

        // --- Win32 : charge CPU et mémoire ---
        if (GetSystemTimes(out long idle, out long kernel, out long user))
        {
            long dIdle = idle - _prevIdle, dTotal = (kernel - _prevKernel) + (user - _prevUser);
            if (dTotal > 0) s.CpuLoad = (float)Math.Clamp(100.0 * (dTotal - dIdle) / dTotal, 0, 100);
            _prevIdle = idle; _prevKernel = kernel; _prevUser = user;
        }
        var mem = new MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (GlobalMemoryStatusEx(ref mem))
        {
            s.RamTotalGB = mem.ullTotalPhys / 1073741824.0;
            s.RamUsedGB = (mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824.0;
        }
        if (_pdhQuery != IntPtr.Zero && PdhCollectQueryData(_pdhQuery) == 0
            && PdhGetFormattedCounterValue(_pdhPerf, PDH_FMT_DOUBLE, out _, out var perf) == 0
            && PdhGetFormattedCounterValue(_pdhFreq, PDH_FMT_DOUBLE, out _, out var freq) == 0
            && perf.doubleValue > 0 && freq.doubleValue > 0)
            s.CpuClockMHz = (float)(freq.doubleValue * perf.doubleValue / 100.0);

        if (_computer == null || _lhmFailed) return s;

        // --- LibreHardwareMonitor ---
        try
        {
            foreach (var h in _computer.Hardware) UpdateDeep(h);

            var cpu = _computer.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);
            if (cpu != null)
            {
                s.CpuName = CleanName(cpu.Name);
                var all = Flatten(cpu).ToList();
                s.CpuTemp = Pick(all, SensorType.Temperature, "Core (Tctl/Tdie)", "Tctl/Tdie", "CPU Package", "Tdie", "Tctl", "Core Average")
                            ?? all.Where(x => x.SensorType == SensorType.Temperature && x.Value > 0).Select(x => x.Value).Max();
                s.CpuPower = Pick(all, SensorType.Power, "Package", "CPU Package");
                var clocks = all.Where(x => x.SensorType == SensorType.Clock && x.Name.StartsWith("Core #", StringComparison.Ordinal) && x.Value > 0)
                                .Select(x => x.Value!.Value).ToList();
                if (clocks.Count > 0) s.CpuClockMHz = clocks.Average();   // sinon : valeur PDH ci-dessus
                // La charge LHM est plus précise si disponible.
                s.CpuLoad = Pick(all, SensorType.Load, "CPU Total") ?? s.CpuLoad;
            }

            var gpu = PickGpu(_computer.Hardware);
            if (gpu != null)
            {
                s.GpuName = CleanName(gpu.Name);
                var all = Flatten(gpu).ToList();
                s.GpuLoad = Pick(all, SensorType.Load, "GPU Core", "D3D 3D");
                s.GpuTemp = Pick(all, SensorType.Temperature, "GPU Core", "GPU Edge");
                s.GpuHotSpot = Pick(all, SensorType.Temperature, "GPU Hot Spot", "GPU Hotspot");
                s.GpuClockMHz = Pick(all, SensorType.Clock, "GPU Core");
                s.GpuPower = Pick(all, SensorType.Power, "GPU Package", "GPU Core", "GPU Total");
                s.GpuFanRpm = Pick(all, SensorType.Fan, "GPU Fan");
                s.VramUsedMB = Pick(all, SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used");
                s.VramTotalMB = Pick(all, SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total");
            }
        }
        catch (Exception ex) { Log.Write("Lecture capteurs : " + ex.Message); }

        return s;
    }

    private static void UpdateDeep(IHardware h)
    {
        h.Update();
        foreach (var sub in h.SubHardware) UpdateDeep(sub);
    }

    private static IEnumerable<ISensor> Flatten(IHardware h) =>
        h.Sensors.Concat(h.SubHardware.SelectMany(Flatten));

    private static float? Pick(List<ISensor> sensors, SensorType type, params string[] names)
    {
        foreach (var n in names)
        {
            var hit = sensors.FirstOrDefault(x => x.SensorType == type && x.Value.HasValue
                                                  && x.Name.Equals(n, StringComparison.OrdinalIgnoreCase));
            if (hit != null) return hit.Value;
        }
        return null;
    }

    /// <summary>Le Ryzen 9800X3D a un iGPU : on préfère la carte dédiée (RX…, plus de VRAM).</summary>
    private static IHardware? PickGpu(IEnumerable<IHardware> hardware)
    {
        var gpus = hardware.Where(h => h.HardwareType is HardwareType.GpuAmd or HardwareType.GpuNvidia or HardwareType.GpuIntel).ToList();
        return gpus.OrderByDescending(g =>
        {
            double score = 0;
            if (Regex.IsMatch(g.Name, @"\b(RX|RTX|GTX|Arc)\b", RegexOptions.IgnoreCase)) score += 1e9;
            var total = Flatten(g).FirstOrDefault(x => x.SensorType == SensorType.SmallData
                                                     && x.Name.Contains("Memory Total", StringComparison.OrdinalIgnoreCase));
            score += total?.Value ?? 0;
            return score;
        }).FirstOrDefault();
    }

    private static string CleanName(string name)
    {
        name = Regex.Replace(name, @"\s+\d+-Core Processor", "", RegexOptions.IgnoreCase);
        name = Regex.Replace(name, @"\((TM|R)\)", "", RegexOptions.IgnoreCase);
        name = Regex.Replace(name, @"^(AMD|Intel|NVIDIA)\s+", "", RegexOptions.IgnoreCase);
        return Regex.Replace(name, @"\s{2,}", " ").Trim();
    }

    private void ClosePdh()
    {
        if (_pdhQuery != IntPtr.Zero) PdhCloseQuery(_pdhQuery);
        _pdhQuery = _pdhPerf = _pdhFreq = IntPtr.Zero;
    }

    public void Dispose()
    {
        try { _computer?.Close(); } catch { }
        _computer = null;
        ClosePdh();
    }
}
