using MiniKeyboard.Models;
using MiniKeyboard.Services;

namespace MiniKeyboard.ViewModels;

/// <summary>Строки паспорта проекта (MK-21: вычислены из Project без состояния VM).</summary>
public sealed record PassportData(
    string Template,
    int Total,
    int Assigned,
    string AssignedText,
    int L1,
    int L2,
    int L3,
    string Layers,
    string Updated,
    string Binding,
    int Snapshots);

/// <summary>
/// Вычисление паспорта проекта (MK-21: чистые функции, выделены из MainViewModel).
/// Наблюдаемые значения остаются в VM (свойства Raise), здесь — только расчёт.
/// </summary>
public static class PassportService
{
    public static PassportData Compute(Project? current, IEnumerable<DeviceTemplate> templates,
        string? selectedSerial, int snapshots)
    {
        if (current is null)
            return new PassportData("—", 0, 0, "0 / 0", 0, 0, 0,
                "L1 0 · L2 0 · L3 0", "—", "—", 0);

        int total = current.Controls.Count;
        int assigned = current.Controls.Count(c => c.Assignments.Count > 0);
        int l1 = current.Controls.Count(c => c.HasAnyAssignment(1));
        int l2 = current.Controls.Count(c => c.HasAnyAssignment(2));
        int l3 = current.Controls.Count(c => c.HasAnyAssignment(3));

        var template = templates.FirstOrDefault(t => t.Id == current.TemplateId);
        string name = template?.Name ?? "Без шаблона";

        return new PassportData(
            LangService.T(name),
            total,
            assigned,
            $"{assigned} / {total}",
            l1, l2, l3,
            $"L1 {l1} · L2 {l2} · L3 {l3}",
            current.UpdatedUtc.ToLocalTime().ToString("dd.MM.yyyy HH:mm"),
            BindingText(current.Binding, selectedSerial),
            snapshots);
    }

    /// <summary>Строка привязки: VID:PID [+ Serial], при несовпадении — «⚠ другое устройство» (MK-16).</summary>
    public static string BindingText(ProjectBinding binding, string? selectedSerial)
    {
        string vidPid = $"{binding.Vid}:{binding.Pid}";
        var serial = binding.Serial;
        if (string.IsNullOrWhiteSpace(serial)) return vidPid;
        bool match = !string.IsNullOrWhiteSpace(selectedSerial) &&
            string.Equals(selectedSerial, serial, StringComparison.OrdinalIgnoreCase);
        string tail = match ? serial : serial + " " + LangService.T("⚠ другое устройство"); // MK-41
        return $"{vidPid} · {tail}";
    }
}
