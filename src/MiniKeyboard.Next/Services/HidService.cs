using HidLibrary;

namespace MiniKeyboard.Next.Services;

/// <summary>
/// Подключение к макропаду — по оригиналу MINI KeyBoard V02.1.1:
/// Enumerate VID 0x1189, в пути интерфейса ищем "mi_01" (канал конфига),
/// запись отчёта (ReportID + данные, таймаут 500 мс).
/// Пишем ТОЛЬКО в наше устройство — чужие VID не трогаем (см. HID-протокол).
/// </summary>
public sealed class HidService : IDisposable
{
    private const ushort Vid = 0x1189; // 4489 в оригинале

    private HidDevice? _device;

    public bool IsConnected => _device is { IsConnected: true };

    /// <summary>Путь подключённого интерфейса (для статуса/лога).</summary>
    public string DevicePath { get; private set; } = "";

    /// <summary>Найти и открыть MI_01. false — устройства нет.</summary>
    public bool Connect()
    {
        Disconnect();
        try
        {
            var candidates = HidDevices.Enumerate(Vid).ToList();
            Log($"HID: найдено VID 0x{Vid:X4}: {candidates.Count}");
            foreach (var d in candidates)
            {
                if (d.DevicePath.IndexOf("mi_01", StringComparison.OrdinalIgnoreCase) == -1) continue;
                d.OpenDevice();
                _device = d;
                DevicePath = d.DevicePath;
                Log($"HID: открыт {DevicePath} (IsOpen={d.IsOpen})");
                return true;
            }
            Log("HID: интерфейс mi_01 не найден");
        }
        catch (Exception ex) { Log($"HID: исключение {ex.Message}"); }
        return false;
    }

    private static void Log(string msg)
    {
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "MiniKeyboard.Next");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "hid.log"),
                $"{DateTime.Now:HH:mm:ss.fff} {msg}{Environment.NewLine}");
        }
        catch { }
    }

    /// <summary>Проверить, что устройство ещё на месте.</summary>
    public bool CheckStillConnected()
    {
        if (_device is null) return false;
        try
        {
            if (_device.IsConnected) return true;
        }
        catch { }
        Disconnect();
        return false;
    }

    public void Disconnect()
    {
        try { _device?.CloseDevice(); } catch { }
        _device = null;
        DevicePath = "";
    }

    /// <summary>
    /// Записать отчёт: ReportID + данные[0..6].
    /// Оригинал: HidReport, ReportId = id, Data[0..7] = buff[0..7], WriteReport(500).
    /// </summary>
    public bool Write(byte reportId, byte[] data)
    {
        if (_device is null || !IsConnected) return false;
        try
        {
            var report = _device.CreateReport();
            report.ReportId = reportId;
            for (int i = 0; i < Math.Min(8, data.Length); i++)
                report.Data[i] = data[i];
            bool ok = _device.WriteReport(report, 500);
            Log($"WRITE rid={reportId} data=[{string.Join(",", report.Data.Take(8))}] -> {(ok ? "ok" : "fail")}");
            return ok;
        }
        catch (Exception ex)
        {
            Log($"WRITE исключение: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Проба версии/канала — порядок оригинала (WriteMode=1): ReportID 3 → 0 → 2.
    /// Возвращает найденный ReportID или 0.
    /// </summary>
    public byte ProbeReportId()
    {
        var empty = new byte[8];
        foreach (var id in new byte[] { 3, 0, 2 })
        {
            if (Write(id, empty)) return id;
        }
        return 0;
    }

    public void Dispose() => Disconnect();
}
