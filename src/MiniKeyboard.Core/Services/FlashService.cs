using MiniKeyboard.Abstractions;
using MiniKeyboard.Models;
using MiniKeyboard.Protocol;

namespace MiniKeyboard.Services;

public sealed class FlashOutcome
{
    public bool Success { get; set; }
    public int Written { get; set; }
    public List<string> Lines { get; } = new();
}

/// <summary>
/// Заливка: последовательность повторяет оригинал — на каждое действие
/// смена слоя (0xA1) → пакеты → flash-save (как Download в оригинале).
/// План и выполнение обходят один и тот же <see cref="BuildOperations"/> (MK-03),
/// поэтому число отчётов в плане совпадает с фактом.
/// </summary>
public sealed class FlashService : IFlashService
{
    private readonly IDeviceService _device;
    private const int DelayMs = 12;

    public FlashService(IDeviceService device) => _device = device;

    /// <summary>Одно действие заливки. <c>Packets == null</c> → пропуск с причиной.</summary>
    private sealed record FlashOp(
        int Layer, string Label, string Trigger, ActionDef Action,
        List<byte[]>? Packets, string? Skip);

    /// <summary>Число отчётов на действие: смена слоя + пакеты + flash-save (MK-03).</summary>
    private static int ReportsOf(FlashOp op) => (op.Packets?.Count ?? 0) + 2;

    /// <summary>Единый источник для плана и выполнения (MK-03): один обход проекта.</summary>
    private static List<FlashOp> BuildOperations(Project project)
    {
        var ops = new List<FlashOp>();
        for (int layer = 1; layer <= 3; layer++)
        {
            foreach (var ctrl in project.Controls)
            {
                if (!ctrl.HasAnyAssignment(layer)) continue;

                foreach (var trigger in ctrl.TriggersOf())
                {
                    var action = ctrl.GetAssignment(layer, trigger);
                    if (action is null || action.Type == ActionType.None) continue;

                    int slotIndex = SlotIndex(ctrl.Kind, trigger);
                    int? slot = slotIndex < ctrl.Slots.Length ? ctrl.Slots[slotIndex] : null;
                    if (slot is null)
                    {
                        ops.Add(new FlashOp(layer, ctrl.Label, Triggers.Title(trigger), action, null,
                            string.Format(LangService.T("⚠ L{0} · {1} · {2}: слот неизвестен — пропущен"),
                                layer, ctrl.Label, Triggers.Title(trigger)))); // MK-41
                        continue;
                    }

                    var packets = BuildPackets(action, slot.Value, layer, out string? error);
                    if (packets is null)
                    {
                        ops.Add(new FlashOp(layer, ctrl.Label, Triggers.Title(trigger), action, null,
                            string.Format(LangService.T("⚠ L{0} · {1}: {2}"), layer, ctrl.Label, error ?? ""))); // MK-41
                        continue;
                    }

                    ops.Add(new FlashOp(layer, ctrl.Label, Triggers.Title(trigger), action, packets, null));
                }
            }
        }
        return ops;
    }

    /// <summary>Строка действия: план добавляет число отчётов, лог — галочку (MK-41: шаблон-перевод).</summary>
    private static string LineOf(FlashOp op, bool forPlan)
    {
        string core = string.Format(LangService.T("L{0} · {1} · {2} → {3}"),
            op.Layer, op.Label, op.Trigger, op.Action.Display());
        return forPlan
            ? string.Format(LangService.T("L{0} · {1} · {2} → {3}  [{4} отч.]"),
                op.Layer, op.Label, op.Trigger, op.Action.Display(), ReportsOf(op))
            : "✓ " + core;
    }

    /// <summary>
    /// Залить все назначения проекта (все слои). Вызывается с worker-потока
    /// (см. MainViewModel.ExecuteFlashAsync); паузы отменяемы через <paramref name="ct"/>.
    /// </summary>
    /// <param name="onProgress">Прогресс (сделано отчётов, всего) — вызывается с worker-потока.</param>
    public FlashOutcome Flash(Project project, Action<int, int>? onProgress = null, CancellationToken ct = default)
    {
        var outcome = new FlashOutcome();
        if (!_device.IsConnected)
        {
            outcome.Lines.Add("Нет подключения к устройству — заливка отменена");
            return outcome;
        }

        var ops = BuildOperations(project);
        int total = ops.Where(o => o.Packets is not null).Sum(ReportsOf);
        int done = 0;
        bool cancelled = false; // MK-33: отмена не должна быть успехом

        foreach (var op in ops)
        {
            if (ct.IsCancellationRequested)
            {
                cancelled = true;
                outcome.Lines.Add("✗ Заливка отменена");
                break;
            }

            if (op.Packets is null)
            {
                outcome.Lines.Add(op.Skip!);
                continue;
            }

            // как в оригинале: перед каждой записью — смена слоя (0xA1)
            if (!_device.WritePayload(Pkt.SwLayer(op.Layer))) { outcome.Lines.Add("✗ Запись прервана (нет связи)"); return outcome; }
            done++; onProgress?.Invoke(done, total);
            if (!Pause(ct, outcome)) return outcome;

            foreach (var packet in op.Packets)
            {
                if (!_device.WritePayload(packet)) { outcome.Lines.Add("✗ Запись прервана (нет связи)"); return outcome; }
                done++; onProgress?.Invoke(done, total);
                if (!Pause(ct, outcome)) return outcome;
            }

            // flash-save после каждого действия (как Download в оригинале) — считаем в плане
            if (!_device.WritePayload(Pkt.SaveFlash())) { outcome.Lines.Add("✗ Сохранение прервана (нет связи)"); return outcome; }
            done++; onProgress?.Invoke(done, total);
            if (!Pause(ct, outcome)) return outcome;

            outcome.Written++;
            outcome.Lines.Add(LineOf(op, forPlan: false));
        }

        // MK-33: отмена (cancelled) или ошибка записи (Lines содержит ✗) — не успех
        outcome.Success = outcome.Written > 0 && !cancelled
            && !outcome.Lines.Exists(l => l.StartsWith("✗"));
        if (!outcome.Success && !cancelled && !outcome.Lines.Exists(l => l.StartsWith("✗")))
            outcome.Lines.Add("Нечего заливать — нет назначений");
        return outcome;
    }

    /// <summary>Пауза между отчётами; false = отмена (ct сработал) — MK-02/MK-03.</summary>
    private static bool Pause(CancellationToken ct, FlashOutcome outcome)
    {
        if (!ct.WaitHandle.WaitOne(DelayMs)) return true;
        outcome.Lines.Add("✗ Заливка отменена");
        return false;
    }

    /// <summary>План заливки (dry-run): что именно будет отправлено — без записи.</summary>
    public List<string> BuildPlan(Project project)
    {
        var plan = new List<string>();
        foreach (var op in BuildOperations(project))
            plan.Add(op.Packets is null ? op.Skip! : LineOf(op, forPlan: true));
        return plan;
    }

    /// <summary>Немедленная LED-команда (глобальная, адрес 176 — как LED-страница оригинала).</summary>
    public FlashOutcome SendLed(int layer, int mode)
    {
        var outcome = new FlashOutcome();
        if (!_device.IsConnected)
        {
            outcome.Lines.Add("Нет подключения к устройству");
            return outcome;
        }
        if (!_device.WritePayload(Pkt.SwLayer(layer))) { outcome.Lines.Add("✗ Нет связи"); return outcome; }
        Thread.Sleep(DelayMs);
        if (!_device.WritePayload(Pkt.Led(layer, mode))) { outcome.Lines.Add("✗ Нет связи"); return outcome; }
        Thread.Sleep(DelayMs);
        if (!_device.WritePayload(Pkt.SaveFlashLed())) { outcome.Lines.Add("✗ Нет связи"); return outcome; }
        outcome.Success = true;
        outcome.Written = 1;
        outcome.Lines.Add($"✓ LED-режим {mode} отправлен (адрес {Pkt.LedSlot})");
        return outcome;
    }

    private static int SlotIndex(ControlKind kind, string trigger)
    {
        if (kind == ControlKind.Button) return 0;
        return trigger switch
        {
            Triggers.Ccw => 0,
            Triggers.Cw => 2,
            _ => 1, // press
        };
    }

    private static List<byte[]>? BuildPackets(ActionDef a, int slot, int layer, out string? error)
    {
        error = null;
        switch (a.Type)
        {
            case ActionType.Key:
            {
                if (!KeyCodes.Map.TryGetValue(a.Key, out int code))
                {
                    error = string.Format(LangService.T("неизвестная клавиша «{0}»"), a.Key); // MK-41
                    return null;
                }
                var pairs = new List<(byte, byte)> { (a.ModifierByte(), (byte)code) };
                return Pkt.KeyGroup(slot, layer, pairs).ToList();
            }
            case ActionType.Media:
            {
                if (!Catalog.MediaCodes.TryGetValue(a.Media, out byte code))
                {
                    error = string.Format(LangService.T("неизвестное медиа-действие «{0}»"), a.Media); // MK-41
                    return null;
                }
                return new List<byte[]> { Pkt.Media(slot, layer, code) };
            }
            case ActionType.Mouse:
            {
                var (buttons, wheel, wheelMod) = Catalog.MousePayload(a.Mouse);
                return new List<byte[]> { Pkt.Mouse(slot, layer, buttons, 0, 0, wheel, wheelMod) };
            }
            default:
                error = LangService.T("действие не задано"); // MK-41
                return null;
        }
    }
}
