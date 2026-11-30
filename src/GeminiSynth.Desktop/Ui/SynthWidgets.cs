using System.Numerics;
using GeminiSynth.Core.Engine;
using GeminiSynth.Core.Modules;
using ImGuiNET;

namespace GeminiSynth.Desktop.Ui;

public readonly record struct JackInteraction(Vector2 Center, bool Hovered, bool DragStarted, bool RightClicked);

/// <summary>
/// Custom Eurorack-style ImGui widgets: rotary knobs, 3.5mm jacks with live CV LEDs,
/// sagging Bézier patch cables, and a CRT-style oscilloscope.
/// </summary>
public static class SynthWidgets
{
    private static readonly float[] ScopeBuffer = new float[512];
    private static readonly Dictionary<uint, float> SteppedDragState = [];

    public static bool Knob(
        string id,
        string label,
        ref float value,
        float min,
        float max,
        float defaultValue,
        string format = "F2",
        bool logarithmic = false,
        float radius = 19f,
        uint accentColor = 0xFF55D6FF,
        float stepSize = 0f)
    {
        ImGui.BeginGroup();

        float lineHeight = ImGui.GetTextLineHeight();
        float diameter = radius * 2f;
        float widgetWidth = MathF.Max(diameter + 10f, 54f);
        Vector2 startPos = ImGui.GetCursorScreenPos();
        Vector2 center = new(startPos.X + widgetWidth * 0.5f, startPos.Y + radius + 2f);

        ImGui.InvisibleButton(id, new Vector2(widgetWidth, diameter + 4f));
        uint itemId = ImGui.GetItemID();
        bool isActive = ImGui.IsItemActive();
        bool isHovered = ImGui.IsItemHovered();

        float normalized = logarithmic && min > 0f
            ? MathF.Log(Math.Clamp(value, min, max) / min) / MathF.Log(max / min)
            : (Math.Clamp(value, min, max) - min) / (max - min);

        bool changed = false;

        if (isHovered && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
        {
            value = defaultValue;
            SteppedDragState.Remove(itemId);
            changed = true;
        }
        else if (isHovered && MathF.Abs(ImGui.GetIO().MouseWheel) > 0f)
        {
            float wheel = ImGui.GetIO().MouseWheel;
            if (stepSize > 0f)
            {
                value = Math.Clamp(value + MathF.Sign(wheel) * stepSize, min, max);
            }
            else
            {
                float wheelStep = ImGui.GetIO().KeyShift ? 0.01f : 0.04f;
                normalized = Math.Clamp(normalized + wheel * wheelStep, 0f, 1f);
                value = logarithmic && min > 0f
                    ? min * MathF.Pow(max / min, normalized)
                    : min + normalized * (max - min);
            }
            changed = true;
        }
        else if (isActive && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
        {
            float deltaY = ImGui.GetIO().MouseDelta.Y;
            if (MathF.Abs(deltaY) > 0f)
            {
                float sensitivity = ImGui.GetIO().KeyShift ? 0.0012f : 0.0055f;
                if (stepSize > 0f)
                {
                    float accum = SteppedDragState.TryGetValue(itemId, out float prev) ? prev : normalized;
                    accum = Math.Clamp(accum - deltaY * sensitivity, 0f, 1f);
                    SteppedDragState[itemId] = accum;

                    float raw = min + accum * (max - min);
                    float snapped = MathF.Round(raw / stepSize) * stepSize;
                    snapped = Math.Clamp(snapped, min, max);
                    if (MathF.Abs(snapped - value) > 0.0001f)
                    {
                        value = snapped;
                        changed = true;
                    }
                }
                else
                {
                    normalized = Math.Clamp(normalized - deltaY * sensitivity, 0f, 1f);
                    value = logarithmic && min > 0f
                        ? min * MathF.Pow(max / min, normalized)
                        : min + normalized * (max - min);
                    changed = true;
                }
            }
        }
        else if (!isActive)
        {
            SteppedDragState.Remove(itemId);
        }

        // Recompute normalized angle after any value change
        normalized = logarithmic && min > 0f
            ? MathF.Log(Math.Clamp(value, min, max) / min) / MathF.Log(max / min)
            : (Math.Clamp(value, min, max) - min) / (max - min);

        // Draw knob body, value arc, and indicator line
        ImDrawListPtr dl = ImGui.GetWindowDrawList();
        const float angleMin = MathF.PI * 0.75f;
        const float angleMax = MathF.PI * 2.25f;
        float angle = angleMin + normalized * (angleMax - angleMin);

        // Background track arc
        dl.PathArcTo(center, radius + 2.5f, angleMin, angleMax, 24);
        dl.PathStroke(0xFF343844, ImDrawFlags.None, 2.5f);

        // Active value arc
        if (normalized > 0.002f)
        {
            dl.PathArcTo(center, radius + 2.5f, angleMin, angle, 24);
            dl.PathStroke(isActive ? 0xFFFFFFFF : accentColor, ImDrawFlags.None, 2.8f);
        }

        // Knob cap
        uint capColor = isActive ? 0xFF3E4454 : (isHovered ? 0xFF343947 : 0xFF282C36);
        dl.AddCircleFilled(center, radius - 1f, capColor, 28);
        dl.AddCircle(center, radius - 1f, 0xFF565E70, 28, 1.3f);

        // Pointer tick
        Vector2 dir = new(MathF.Cos(angle), MathF.Sin(angle));
        dl.AddLine(center + dir * (radius * 0.25f), center + dir * (radius - 3f), 0xFFF4F6FA, 2.2f);

        // Centered label & numeric value
        Vector2 labelSize = ImGui.CalcTextSize(label);
        dl.AddText(new Vector2(center.X - labelSize.X * 0.5f, startPos.Y + diameter + 5f), 0xFFB8C0D0, label);

        string valText = value.ToString(format);
        Vector2 valSize = ImGui.CalcTextSize(valText);
        dl.AddText(new Vector2(center.X - valSize.X * 0.5f, startPos.Y + diameter + 5f + lineHeight - 1f), 0xFF8892A6, valText);

        ImGui.Dummy(new Vector2(widgetWidth, lineHeight * 2f + 3f));
        ImGui.EndGroup();

        return changed;
    }

    public static JackInteraction DrawJack(Port port, bool isOutput, bool isHighlighted)
    {
        ImGui.BeginGroup();

        const float radius = 10.5f;
        const float boxWidth = 48f;
        float lineHeight = ImGui.GetTextLineHeight();

        Vector2 startPos = ImGui.GetCursorScreenPos();
        Vector2 center = new(startPos.X + boxWidth * 0.5f, startPos.Y + radius + 2f);

        ImGui.InvisibleButton($"##jack_{port.Owner.Name}_{port.Name}_{(isOutput ? "O" : "I")}", new Vector2(boxWidth, radius * 2f + 4f));
        bool hovered = ImGui.IsItemHovered();
        bool dragStarted = hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left);
        bool rightClicked = hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Right);

        ImDrawListPtr dl = ImGui.GetWindowDrawList();

        // Live CV LED ring color (green = +V, coral = -V)
        float voltage = port.PeekVoltage();
        float intensity = Math.Clamp(MathF.Abs(voltage) / 5.0f, 0f, 1f);
        uint ledColor = voltage >= 0f
            ? ImGui.ColorConvertFloat4ToU32(new Vector4(0.15f, 0.35f + 0.65f * intensity, 0.25f + 0.35f * intensity, 1f))
            : ImGui.ColorConvertFloat4ToU32(new Vector4(0.45f + 0.55f * intensity, 0.18f, 0.22f, 1f));

        // Outer metallic hex/nut ring
        uint outerRing = isHighlighted
            ? 0xFF4CE0FF
            : (hovered ? 0xFFE6ECF5 : (isOutput ? 0xFF6B778D : 0xFF525A6B));

        if (isOutput)
        {
            // Subtle dark badge behind output jacks (Eurorack convention)
            dl.AddRectFilled(
                new Vector2(startPos.X + 4f, startPos.Y),
                new Vector2(startPos.X + boxWidth - 4f, startPos.Y + radius * 2f + lineHeight + 5f),
                0xFF181B22, 4f);
        }

        dl.AddCircleFilled(center, radius, outerRing, 20);
        dl.AddCircleFilled(center, radius - 2.2f, 0xFF1A1D24, 20);
        dl.AddCircle(center, radius - 3.2f, ledColor, 20, 1.8f);
        dl.AddCircleFilled(center, radius - 5.2f, 0xFF0A0B0E, 16);

        // Label below jack
        Vector2 textSize = ImGui.CalcTextSize(port.Name);
        uint textCol = isOutput ? 0xFFE2E8F0 : 0xFFA9B4C7;
        dl.AddText(new Vector2(center.X - textSize.X * 0.5f, startPos.Y + radius * 2f + 4f), textCol, port.Name);

        ImGui.Dummy(new Vector2(boxWidth, lineHeight + 2f));
        ImGui.EndGroup();

        if (hovered)
        {
            ImGui.BeginTooltip();
            ImGui.Text($"{port.Owner.Name} • {port.Name} ({(isOutput ? "OUT" : "IN")})");
            ImGui.TextColored(new Vector4(0.45f, 0.92f, 0.65f, 1f), $"Voltage: {voltage:+0.00;-0.00; 0.00} V");
            ImGui.TextDisabled("Drag to patch • Right-click to unplug");
            ImGui.EndTooltip();
        }

        return new JackInteraction(center, hovered, dragStarted, rightClicked);
    }

    public static void DrawCable(ImDrawListPtr dl, Vector2 p0, Vector2 p3, uint baseColor, float opacity = 0.88f)
    {
        float dist = Vector2.Distance(p0, p3);
        float sag = Math.Clamp(dist * 0.28f + 35f, 35f, 190f);

        Vector2 p1 = new(p0.X + (p3.X - p0.X) * 0.25f, MathF.Max(p0.Y, p3.Y) + sag * 0.65f);
        Vector2 p2 = new(p0.X + (p3.X - p0.X) * 0.75f, MathF.Max(p0.Y, p3.Y) + sag * 0.65f);

        // Soft drop shadow
        uint shadowCol = ImGui.ColorConvertFloat4ToU32(new Vector4(0f, 0f, 0f, 0.35f * opacity));
        dl.AddBezierCubic(p0 + new Vector2(2f, 5f), p1 + new Vector2(2f, 7f), p2 + new Vector2(2f, 7f), p3 + new Vector2(2f, 5f), shadowCol, 5.2f, 28);

        // Main colored cable
        Vector4 col = ImGui.ColorConvertU32ToFloat4(baseColor);
        col.W = opacity;
        uint cableCol = ImGui.ColorConvertFloat4ToU32(col);
        dl.AddBezierCubic(p0, p1, p2, p3, cableCol, 3.8f, 28);

        // Plug barrel caps at both ends
        dl.AddCircleFilled(p0, 5.2f, cableCol, 14);
        dl.AddCircleFilled(p0, 2.2f, 0xFF101216, 10);
        dl.AddCircleFilled(p3, 5.2f, cableCol, 14);
        dl.AddCircleFilled(p3, 2.2f, 0xFF101216, 10);
    }

    public static void DrawOscilloscope(OscilloscopeModule scope, float width, float height)
    {
        scope.CopyTriggeredWaveform(ScopeBuffer);

        Vector2 pos = ImGui.GetCursorScreenPos();
        Vector2 size = new(width, height);
        ImDrawListPtr dl = ImGui.GetWindowDrawList();

        // Dark CRT screen background
        dl.AddRectFilled(pos, pos + size, 0xFF0A1014, 5f);
        dl.AddRect(pos, pos + size, 0xFF2B3A42, 5f, ImDrawFlags.None, 1.5f);

        float midY = pos.Y + height * 0.5f;
        float top5V = pos.Y + height * 0.14f;
        float bot5V = pos.Y + height * 0.86f;

        // Graticule gridlines (+5V, 0V, -5V)
        dl.AddLine(new Vector2(pos.X + 4, midY), new Vector2(pos.X + width - 4, midY), 0xFF1F333B, 1.0f);
        dl.AddLine(new Vector2(pos.X + 4, top5V), new Vector2(pos.X + width - 4, top5V), 0xFF16252B, 1.0f);
        dl.AddLine(new Vector2(pos.X + 4, bot5V), new Vector2(pos.X + width - 4, bot5V), 0xFF16252B, 1.0f);

        for (int g = 1; g < 4; g++)
        {
            float gx = pos.X + (width * g / 4f);
            dl.AddLine(new Vector2(gx, pos.Y + 4), new Vector2(gx, pos.Y + height - 4), 0xFF142127, 1.0f);
        }

        // Waveform trace (±7V full vertical span)
        float halfSpan = height * 0.44f;
        float xStep = (width - 8f) / (ScopeBuffer.Length - 1);

        Vector2 prev = default;
        for (int i = 0; i < ScopeBuffer.Length; i++)
        {
            float x = pos.X + 4f + i * xStep;
            float normY = Math.Clamp(ScopeBuffer[i] / 6.5f, -1.0f, 1.0f);
            float y = midY - normY * halfSpan;
            Vector2 pt = new(x, y);

            if (i > 0)
            {
                dl.AddLine(prev, pt, 0xFF55FF99, 1.8f);
            }
            prev = pt;
        }

        dl.AddText(new Vector2(pos.X + 6, pos.Y + 3), 0xFF4D8070, "+5V");
        dl.AddText(new Vector2(pos.X + 6, pos.Y + height - 16), 0xFF4D8070, "-5V");

        ImGui.Dummy(size);
    }
}
