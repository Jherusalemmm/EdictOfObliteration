using System.Management;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// WMI sorgularını uygulama ömrü boyunca yalnızca 1 kez arka planda çalıştırır ve sonucu önbelleğe alır.
/// </summary>
public sealed class SystemInfoService : ISystemInfoService
{
    private readonly Lazy<Task<SystemSpecs>> _cachedSpecs;

    public SystemInfoService()
    {
        _cachedSpecs = new Lazy<Task<SystemSpecs>>(
            () => Task.Run(ReadSystemSpecsOnce),
            LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public async Task<SystemSpecs> GetSystemSpecsAsync()
    {
        var raw = await _cachedSpecs.Value.ConfigureAwait(false);
        string fallback = L.T("Bilgi okunamadı", "Unavailable");
        return new SystemSpecs(
            string.IsNullOrEmpty(raw.OsVersion) ? fallback : raw.OsVersion,
            string.IsNullOrEmpty(raw.Cpu) ? fallback : raw.Cpu,
            string.IsNullOrEmpty(raw.Gpu) ? fallback : raw.Gpu,
            string.IsNullOrEmpty(raw.Ram) ? fallback : raw.Ram,
            string.IsNullOrEmpty(raw.Motherboard) ? fallback : raw.Motherboard,
            raw.TotalRamBytes);
    }

    private static SystemSpecs ReadSystemSpecsOnce()
    {
        string osVersion = ReadOsInfo();
        string cpu = ReadCpuInfo();
        string gpu = ReadGpuInfo();
        var (ramText, totalRamBytes) = ReadRamInfo();
        string motherboard = ReadMotherboardInfo();

        return new SystemSpecs(osVersion, cpu, gpu, ramText, motherboard, totalRamBytes);
    }

    private static string ReadOsInfo()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Caption, BuildNumber, OSArchitecture FROM Win32_OperatingSystem");
            using var results = searcher.Get();

            foreach (ManagementBaseObject obj in results)
            {
                using (obj)
                {
                    string caption = obj["Caption"]?.ToString()?.Trim() ?? string.Empty;
                    string build = obj["BuildNumber"]?.ToString()?.Trim() ?? string.Empty;
                    string arch = obj["OSArchitecture"]?.ToString()?.Trim() ?? string.Empty;

                    if (caption.StartsWith("Microsoft ", StringComparison.OrdinalIgnoreCase))
                    {
                        caption = caption["Microsoft ".Length..].Trim();
                    }

                    if (!string.IsNullOrWhiteSpace(caption))
                    {
                        string cleaned = NormalizeWhitespace(caption);
                        var details = new List<string>(2);
                        if (!string.IsNullOrWhiteSpace(build))
                        {
                            details.Add(build);
                        }
                        if (!string.IsNullOrWhiteSpace(arch))
                        {
                            details.Add(NormalizeWhitespace(arch));
                        }

                        return details.Count > 0
                            ? $"{cleaned} ({string.Join(", ", details)})"
                            : cleaned;
                    }
                }
            }
        }
        catch
        {
            // WMI erişim hatası durumunda güvenli .NET sürüm bilgisine dönülür.
        }

        return Environment.OSVersion.VersionString;
    }

    private static string ReadCpuInfo()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor");
            using var results = searcher.Get();

            foreach (ManagementBaseObject obj in results)
            {
                using (obj)
                {
                    string? name = obj["Name"]?.ToString()?.Trim();
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        continue;
                    }

                    string cores = obj["NumberOfCores"]?.ToString() ?? string.Empty;
                    string threads = obj["NumberOfLogicalProcessors"]?.ToString() ?? string.Empty;

                    if (!string.IsNullOrEmpty(cores) && !string.IsNullOrEmpty(threads))
                    {
                        return $"{NormalizeWhitespace(name)} ({cores}C/{threads}T)";
                    }

                    return NormalizeWhitespace(name);
                }
            }
        }
        catch
        {
            // WMI erişim hatası durumunda güvenli varsayılan metin dönülür.
        }

        return string.Empty;
    }

    private static string ReadGpuInfo()
    {
        try
        {
            var gpus = new List<string>();
            using var searcher = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController");
            using var results = searcher.Get();

            foreach (ManagementBaseObject obj in results)
            {
                using (obj)
                {
                    string? name = obj["Name"]?.ToString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        string normalized = NormalizeWhitespace(name);
                        if (!gpus.Contains(normalized, StringComparer.OrdinalIgnoreCase))
                        {
                            gpus.Add(normalized);
                        }
                    }
                }
            }

            if (gpus.Count > 0)
            {
                return string.Join(" + ", gpus);
            }
        }
        catch
        {
            // WMI erişim hatası durumunda güvenli varsayılan metin dönülür.
        }

        return string.Empty;
    }

    private static (string DisplayText, ulong TotalBytes) ReadRamInfo()
    {
        ulong totalBytes = 0;
        uint? speedMhz = null;
        int stickCount = 0;

        try
        {
            using var memSearcher = new ManagementObjectSearcher("SELECT Capacity, Speed FROM Win32_PhysicalMemory");
            using var memResults = memSearcher.Get();

            foreach (ManagementBaseObject obj in memResults)
            {
                using (obj)
                {
                    if (obj["Capacity"] is not null && ulong.TryParse(obj["Capacity"].ToString(), out ulong capacity))
                    {
                        totalBytes += capacity;
                        stickCount++;
                    }

                    if (speedMhz is null && obj["Speed"] is not null && uint.TryParse(obj["Speed"].ToString(), out uint speed) && speed > 0)
                    {
                        speedMhz = speed;
                    }
                }
            }
        }
        catch
        {
            // Win32_PhysicalMemory okunamazsa Win32_ComputerSystem'e geçilir.
        }

        if (totalBytes == 0)
        {
            try
            {
                using var csSearcher = new ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem");
                using var csResults = csSearcher.Get();

                foreach (ManagementBaseObject obj in csResults)
                {
                    using (obj)
                    {
                        if (obj["TotalPhysicalMemory"] is not null && ulong.TryParse(obj["TotalPhysicalMemory"].ToString(), out ulong total))
                        {
                            totalBytes = total;
                            break;
                        }
                    }
                }
            }
            catch
            {
                // Güvenli varsayılan dönülür.
            }
        }

        if (totalBytes == 0)
        {
            return (string.Empty, 0);
        }

        double totalGb = totalBytes / (1024d * 1024d * 1024d);
        string gbText = totalGb >= 10
            ? $"{Math.Round(totalGb, 1):0.#} GB"
            : $"{totalGb:0.##} GB";

        var extras = new List<string>();
        if (speedMhz is > 0)
        {
            extras.Add($"{speedMhz} MHz");
        }
        if (stickCount > 0)
        {
            extras.Add($"{stickCount} slot");
        }

        string display = extras.Count > 0
            ? $"{gbText} ({string.Join(", ", extras)})"
            : gbText;

        return (display, totalBytes);
    }

    private static string ReadMotherboardInfo()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard");
            using var results = searcher.Get();

            foreach (ManagementBaseObject obj in results)
            {
                using (obj)
                {
                    string manufacturer = obj["Manufacturer"]?.ToString()?.Trim() ?? string.Empty;
                    string product = obj["Product"]?.ToString()?.Trim() ?? string.Empty;

                    string combined = $"{manufacturer} {product}".Trim();
                    if (!string.IsNullOrWhiteSpace(combined))
                    {
                        return NormalizeWhitespace(combined);
                    }
                }
            }
        }
        catch
        {
            // WMI erişim hatası durumunda güvenli varsayılan metin dönülür.
        }

        return string.Empty;
    }

    private static string NormalizeWhitespace(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
