// Copyright (c) VolcanicArts. Licensed under the GPL-3.0 License.
// See the LICENSE file in the repository root for full license text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using LibreHardwareMonitor.Hardware;
using VRCOSC.App.Utils;

// ReSharper disable InconsistentNaming

namespace VRCOSC.App.SDK.Providers.Hardware;

public sealed class HardwareStatsProvider
{
    private readonly Computer computer = new()
    {
        IsCpuEnabled = true,
        IsGpuEnabled = true,
        IsMemoryEnabled = true
    };

    private readonly Dictionary<string, HardwareComponent> knownHardware = new();
    private int auditedHardwareCount;

    public bool CanAcceptQueries { get; private set; }

    public readonly Dictionary<int, CPU> CPUs = new();
    public readonly Dictionary<int, GPU> GPUs = new();
    public RAM? RAM { get; private set; }

    public void Init() => Task.Run(() =>
    {
        computer.Open();
        CanAcceptQueries = true;
    });

    public void Shutdown() => Task.Run(() =>
    {
        CanAcceptQueries = false;
        knownHardware.Clear();
        auditedHardwareCount = 0;
        CPUs.Clear();
        GPUs.Clear();
        RAM = null;

        computer.Close();
    });

    public Task Update() => Task.Run(() =>
    {
        auditHardware();

        computer.Hardware.ForEach(hardware =>
        {
            updateHardware(hardware);

            if (!knownHardware.TryGetValue(hardware.Identifier.ToString()!, out var component)) return;

            hardware.Sensors.ForEach(component.Update);
        });
    });

    private void updateHardware(IHardware hardware)
    {
        hardware.Update();
        hardware.SubHardware.ForEach(updateHardware);
    }

    private void auditHardware()
    {
        var hardwareCount = computer.Hardware.Count();
        if (hardwareCount == auditedHardwareCount) return;

        auditedHardwareCount = hardwareCount;

        var cpus = new List<(long SortKey, CPU Component)>();
        var gpus = new List<(long SortKey, GPU Component)>();

        computer.Hardware.ForEach(hardware =>
        {
            var identifier = hardware.Identifier.ToString()!;

            if (!knownHardware.TryGetValue(identifier, out var component))
            {
                component = createComponent(hardware, identifier);
                if (component is null) return;

                knownHardware.Add(identifier, component);
            }

            switch (component)
            {
                case CPU cpu:
                    cpus.Add((getSortKey(identifier), cpu));
                    break;

                case GPU gpu:
                    gpus.Add((getSortKey(identifier), gpu));
                    break;

                case RAM ram:
                    RAM = ram;
                    break;
            }
        });

        index(CPUs, cpus);
        index(GPUs, gpus);
    }

    /// <summary>
    /// Intel GPUs are identified by their PCI device ID (/gpu-intel/0x56A0) instead of an ordinal,
    /// so it's read as a number and <see cref="index{T}" /> turns the ordering back into an index
    /// </summary>
    private static long getSortKey(string identifier)
    {
        var segment = identifier[(identifier.LastIndexOf('/') + 1)..];

        if (segment.StartsWith("0x", StringComparison.InvariantCultureIgnoreCase))
            return long.TryParse(segment[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var deviceID) ? deviceID : 0;

        return long.TryParse(segment, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ordinal) ? ordinal : 0;
    }

    private static void index<T>(Dictionary<int, T> destination, List<(long SortKey, T Component)> components)
    {
        destination.Clear();

        var hardwareID = 0;
        components.OrderBy(pair => pair.SortKey).ForEach(pair => destination.Add(hardwareID++, pair.Component));
    }

    private HardwareComponent? createComponent(IHardware hardware, string identifier)
    {
        switch (hardware.HardwareType)
        {
            case HardwareType.Cpu:
                if (identifier.Contains("intel", StringComparison.InvariantCultureIgnoreCase))
                {
                    return new IntelCPU
                    {
                        Name = hardware.Name
                    };
                }

                if (identifier.Contains("amd", StringComparison.InvariantCultureIgnoreCase))
                {
                    return new AMDCPU
                    {
                        Name = hardware.Name
                    };
                }

                return null;

            case HardwareType.GpuNvidia:
                return new NvidiaGPU
                {
                    Name = hardware.Name
                };

            case HardwareType.GpuAmd:
                return new AMDGPU
                {
                    Name = hardware.Name
                };

            case HardwareType.GpuIntel:
                return new IntelGPU
                {
                    Name = hardware.Name
                };

            case HardwareType.Memory:
                // virtual memory is also reported as memory hardware, and its sensors
                // share names with system memory, so only accept system memory itself
                if (identifier != "/ram") return null;

                return new RAM
                {
                    // RAM doesn't provide a name
                    Name = string.Empty
                };

            default:
                return null;
        }
    }
}