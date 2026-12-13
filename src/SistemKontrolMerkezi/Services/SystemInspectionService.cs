using System.Diagnostics;
using System.Management;
using System.Security.Cryptography;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>Read-only Windows inventory and diagnostics.</summary>
public sealed class SystemInspectionService
{
    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustFileInfo
    {
        public uint StructSize;
        public nint FilePath;
        public nint FileHandle;
        public nint KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustData
    {
        public uint StructSize;
        public nint PolicyCallbackData;
        public nint SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public nint FileInfo;
        public uint StateAction;
        public nint StateData;
        public nint UrlReference;
        public uint ProviderFlags;
        public uint UiContext;
        public nint SignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(nint window, in Guid action, ref WinTrustData data);

    public Task<IReadOnlyList<SystemInspectionItem>> SecurityAsync(CancellationToken ct) => Task.Run<IReadOnlyList<SystemInspectionItem>>(() =>
    {
        ct.ThrowIfCancellationRequested(); var rows = new List<SystemInspectionItem>();
        try
        {
            using var q = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName FROM AntiVirusProduct");
            using var items = q.Get();
            bool found = false;
            foreach (ManagementObject x in items)
            {
                using (x)
                {
                ct.ThrowIfCancellationRequested();
                rows.Add(new(L.T("Kayıtlı antivirüs", "Registered antivirus"), Convert.ToString(x["displayName"]) ?? L.T("Adı okunamadı.", "Name unavailable.")));
                found = true;
                }
            }
            if (!found) rows.Add(new(L.T("Kayıtlı antivirüs", "Registered antivirus"), L.T("Windows Güvenlik Merkezi bir sağlayıcı bildirmedi.", "Windows Security Center reported no provider.")));
        }
        catch (Exception ex) when (IsManagementReadError(ex)) { rows.Add(new(L.T("Kayıtlı antivirüs", "Registered antivirus"), L.T("Durum okunamadı veya sağlayıcı desteklenmiyor.", "Status unavailable or provider unsupported."))); }
        try
        {
            using var q = new ManagementObjectSearcher(@"root\CIMV2\Security\MicrosoftTpm", "SELECT IsEnabled_InitialValue, IsActivated_InitialValue FROM Win32_Tpm");
            using var items = q.Get();
            bool found = false;
            foreach (ManagementObject x in items)
            {
                using (x)
                {
                ct.ThrowIfCancellationRequested();
                rows.Add(new("TPM", L.T($"Etkin: {x["IsEnabled_InitialValue"]}, Aktif: {x["IsActivated_InitialValue"]}", $"Enabled: {x["IsEnabled_InitialValue"]}, activated: {x["IsActivated_InitialValue"]}")));
                found = true;
                }
            }
            if (!found) rows.Add(new("TPM", L.T("Aygıt bulunamadı veya sağlayıcı desteklemiyor.", "Device not found or provider unsupported.")));
        }
        catch (Exception ex) when (IsManagementReadError(ex)) { rows.Add(new("TPM", L.T("Durum okunamadı veya desteklenmiyor.", "Status unavailable or unsupported."))); }
        try
        {
            using var q = new ManagementObjectSearcher(@"root\StandardCimv2", "SELECT Name, Enabled FROM MSFT_NetFirewallProfile");
            using var items = q.Get();
            bool found = false;
            foreach (ManagementObject x in items)
            {
                using (x)
                {
                ct.ThrowIfCancellationRequested();
                ushort enabled = Convert.ToUInt16(x["Enabled"]);
                string state = enabled switch
                {
                    1 => L.T("Açık", "On"),
                    2 => L.T("Yapılandırılmamış", "Not configured"),
                    _ => L.T("Kapalı", "Off")
                };
                rows.Add(new(L.T("Güvenlik duvarı ", "Firewall ") + Convert.ToString(x["Name"]), state));
                found = true;
                }
            }
            if (!found) rows.Add(new(L.T("Güvenlik duvarı", "Firewall"), L.T("Profil bilgisi alınamadı.", "Profile information unavailable.")));
        }
        catch (Exception ex) when (IsManagementReadError(ex)) { rows.Add(new(L.T("Güvenlik duvarı", "Firewall"), L.T("Durum okunamadı.", "Status unavailable."))); }
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", false);
            object? value = key?.GetValue("UEFISecureBootEnabled");
            rows.Add(new("Secure Boot", value is null ? L.T("Durum okunamadı veya UEFI desteklenmiyor.", "Status unavailable or UEFI unsupported.") : Convert.ToInt64(value) == 1 ? L.T("Açık", "On") : L.T("Kapalı", "Off")));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or InvalidCastException or FormatException or OverflowException) { rows.Add(new("Secure Boot", L.T("Durum okunamadı.", "Status unavailable."))); }
        return rows;
    }, ct);

    private static bool IsManagementReadError(Exception ex) => ex is ManagementException
        or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or InvalidOperationException
        or InvalidCastException or FormatException or OverflowException;

    public Task<IReadOnlyList<SystemInspectionItem>> ProcessesAsync(CancellationToken ct) => Task.Run<IReadOnlyList<SystemInspectionItem>>(async () =>
    {
        var before = new Dictionary<int, (TimeSpan Cpu, long Timestamp, DateTime Started)>();
        Process[] firstSnapshot = Process.GetProcesses();
        try
        {
            foreach (var process in firstSnapshot)
            {
                ct.ThrowIfCancellationRequested();
                try { before[process.Id] = (process.TotalProcessorTime, Stopwatch.GetTimestamp(), process.StartTime); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        }
        finally
        {
            foreach (var process in firstSnapshot) process.Dispose();
        }
        await Task.Delay(1000, ct).ConfigureAwait(false);
        var rows = new List<(SystemInspectionItem Item, double Cpu)>();
        Process[] secondSnapshot = Process.GetProcesses();
        try
        {
            foreach (var process in secondSnapshot)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if (before.TryGetValue(process.Id, out var previous) && process.StartTime == previous.Started)
                    {
                        TimeSpan totalCpu = process.TotalProcessorTime;
                        double elapsedMs = Stopwatch.GetElapsedTime(previous.Timestamp).TotalMilliseconds;
                        double cpu = Math.Clamp((totalCpu - previous.Cpu).TotalMilliseconds * 100d
                            / (Environment.ProcessorCount * Math.Max(1d, elapsedMs)), 0d, 100d);
                        rows.Add((new(process.ProcessName, $"PID {process.Id} • CPU {cpu:F1}% • RAM {FormatBytes(process.WorkingSet64)}"), cpu));
                    }
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        }
        finally
        {
            foreach (var process in secondSnapshot) process.Dispose();
        }
        return rows.OrderByDescending(x => x.Cpu).Take(100).Select(x => x.Item).ToList();
    }, ct);

    public async Task<IReadOnlyList<SystemInspectionItem>> VerifyFileAsync(string path, string? expectedSha256, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        long initialLength = stream.Length;
        DateTime initialWriteTime = File.GetLastWriteTimeUtc(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); byte[] buffer = new byte[81920]; int n;
        while ((n = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0) hash.AppendData(buffer, 0, n);
        if (stream.Length != initialLength || File.GetLastWriteTimeUtc(path) != initialWriteTime)
            throw new IOException(L.T("Dosya doğrulama sırasında değişti; sonuç geçersiz olabilir.", "The file changed during verification; the result may be invalid."));
        string actualHash = Convert.ToHexString(hash.GetHashAndReset());
        var rows = new List<SystemInspectionItem> { new("SHA-256", actualHash) };
        if (!string.IsNullOrWhiteSpace(expectedSha256))
        {
            string expected = expectedSha256.Trim();
            bool validExpected = expected.Length == 64 && expected.All(Uri.IsHexDigit);
            rows.Add(new(L.T("Özet karşılaştırması", "Hash comparison"), !validExpected ? L.T("Girilen SHA-256 biçimi geçersiz.", "Invalid SHA-256 format.") : string.Equals(actualHash, expected, StringComparison.OrdinalIgnoreCase) ? L.T("Eşleşiyor", "Matches") : L.T("Eşleşmiyor", "Does not match")));
        }

        ct.ThrowIfCancellationRequested();
        int trust = await Task.Run(() => VerifyAuthenticode(path), ct).ConfigureAwait(false);
        rows.Add(new(L.T("Dijital imza", "Digital signature"), trust switch
        {
            0 => L.T("Windows imzayı doğruladı; iptal durumu çevrimiçi sorgulanmadı.", "Windows verified the signature; revocation was not checked online."),
            unchecked((int)0x800B0100) => L.T("Dijital imza bulunamadı.", "No digital signature found."),
            unchecked((int)0x800B0101) => L.T("Sertifika süresi geçersiz.", "Certificate validity period is invalid."),
            unchecked((int)0x800B0109) => L.T("Sertifika güven zinciri doğrulanamadı.", "Certificate trust chain could not be verified."),
            _ => L.T($"Windows güven denetimi başarısız (0x{trust:X8}).", $"Windows trust verification failed (0x{trust:X8}).")
        }));
        return rows;
    }

    private static int VerifyAuthenticode(string path)
    {
        nint pathPtr = Marshal.StringToCoTaskMemUni(path);
        nint fileInfoPtr = nint.Zero;
        try
        {
            var fileInfo = new WinTrustFileInfo { StructSize = (uint)Marshal.SizeOf<WinTrustFileInfo>(), FilePath = pathPtr };
            fileInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf<WinTrustFileInfo>());
            Marshal.StructureToPtr(fileInfo, fileInfoPtr, false);
            var data = new WinTrustData
            {
                StructSize = (uint)Marshal.SizeOf<WinTrustData>(),
                UiChoice = 2,
                RevocationChecks = 0,
                UnionChoice = 1,
                FileInfo = fileInfoPtr,
                StateAction = 0,
                ProviderFlags = 0x00001000
            };
            return WinVerifyTrust(new nint(-1), in GenericVerifyV2, ref data);
        }
        finally
        {
            if (fileInfoPtr != nint.Zero) Marshal.FreeHGlobal(fileInfoPtr);
            Marshal.FreeCoTaskMem(pathPtr);
        }
    }

    private static string FormatBytes(long n) => n < 1024 ? $"{n} B" : $"{n / 1024d:N1} KB";
}
