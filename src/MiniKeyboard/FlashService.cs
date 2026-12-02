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
/// Заливка: последовательность повторяет оригинал — на каждую запись (ReportID≠0)
/// предварительно шлётся смена слоя, после пачки пакетов — команда flash-save.
/// </summary>
public sealed class FlashService
{
    private readonly DeviceService _device;
    private const int DelayMs = 12;

    public FlashService(DeviceService device) => _device = device;

    /// <summary>Залить все назначения проекта (все слои).</summary>
    public FlashOutcome Flash(Project project)
    {
        var outcome = new FlashOutcome();
        if (!_device.IsConnected)
        {
            outcome.Lines.Add("Нет подключения к устройству — заливка отменена");
            return outcome;
        }

        int written = 0;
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
                        outcome.Lines.Add($"⚠ L{layer} · {ctrl.Label} · {Triggers.Title(trigger)}: слот неизвестен — пропущен");
                        continue;
                    }

                    var packets = BuildPackets(action, slot.Value, layer, out string? error);
                    if (packets is null)
                    {
                        outcome.Lines.Add($"⚠ L{layer} · {ctrl.Label}: {error}");
                        continue;
                    }

                    // как в оригинале: перед каждой записью — смена слоя (0xA1)
                    if (!_device.WritePayload(Pkt.SwLayer(layer))) { outcome.Lines.Add("✗ Запись прервана (нет связи)"); return outcome; }
                    Thread.Sleep(DelayMs);

                    foreach (var packet in packets)
                    {
                        if (!_device.WritePayload(packet)) { outcome.Lines.Add("✗ Запись прервана (нет связи)"); return outcome; }
                        written++;
                        Thread.Sleep(DelayMs);
                    }

                    // flash-save после каждого действия (как Download в оригинале)
                    if (!_device.WritePayload(Pkt.SaveFlash())) { outcome.Lines.Add("✗ Сохранение прервано (нет связи)"); return outcome; }
                    Thread.Sleep(DelayMs);

                    outcome.Lines.Add($"✓ L{layer} · {ctrl.Label} · {Triggers.Title(trigger)} → {action.Display()}");
                }
            }
        }

        outcome.Written = written;
        outcome.Success = written > 0;
        if (!outcome.Success) outcome.Lines.Add("Нечего заливать — нет назначений");
        return outcome;
    }

    /// <summary>План заливки (dry-run): что именно будет отправлено — без записи.</summary>
    public List<string> BuildPlan(Project project)
    {
        var plan = new List<string>();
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
                        plan.Add($"⚠ L{layer} · {ctrl.Label} · {Triggers.Title(trigger)}: слот неизвестен — будет пропущен");
                        continue;
                    }
                    var packets = BuildPackets(action, slot.Value, layer, out string? error);
                    if (packets is null)
                    {
                        plan.Add($"⚠ L{layer} · {ctrl.Label}: {error}");
                        continue;
                    }
                    int reports = packets.Count + 1; // + flash-save
                    plan.Add($"L{layer} · {ctrl.Label} · {Triggers.Title(trigger)} → {action.Display()}  [{reports} отч.]");
                }
            }
        }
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
                    error = $"неизвестная клавиша «{a.Key}»";
                    return null;
                }
                var pairs = new List<(byte, byte)> { (a.ModifierByte(), (byte)code) };
                return Pkt.KeyGroup(slot, layer, pairs).ToList();
            }
            case ActionType.Media:
            {
                if (!Catalog.MediaCodes.TryGetValue(a.Media, out byte code))
                {
                    error = $"неизвестное медиа-действие «{a.Media}»";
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
                error = "действие не задано";
                return null;
        }
    }
}
