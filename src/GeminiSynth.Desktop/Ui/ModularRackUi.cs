using System.Numerics;
using GeminiSynth.Core.Engine;
using GeminiSynth.Core.Math;
using GeminiSynth.Core.Modules;
using GeminiSynth.Core.Patches;
using ImGuiNET;

namespace GeminiSynth.Desktop.Ui;

/// <summary>
/// Renders the full Eurorack modular synthesizer workspace in Dear ImGui:
/// toolbar, scrollable module panels with rotary knobs & jacks, draggable Bézier patch cables,
/// live oscilloscope, and clickable piano keyboard.
/// </summary>
public sealed class ModularRackUi
{
    private static readonly uint[] CablePalette =
    [
        0xFF5C7CFF, // Electric Blue
        0xFFFF6B6B, // Coral Red
        0xFF4CE0A8, // Mint Green
        0xFFFFBE55, // Amber Gold
        0xFFD96BFF, // Neon Violet
        0xFF4CE0FF, // Cyan
        0xFFFF78B4, // Hot Pink
    ];

    private readonly WasapiSynthHost _audioHost;
    private readonly SynthPatch[] _patches;
    private readonly Dictionary<Port, Vector2> _jackPositions = [];

    private int _patchIndex;
    private SynthPatch _activePatch;
    private Port? _draggingPort;
    private Port? _hoveredPort;
    private float _cableOpacity = 0.86f;
    private int _spawnCounter = 1;
    private int? _mousePianoNote;

    public int BaseOctave { get; set; } = 4;
    public SynthPatch ActivePatch => _activePatch;

    public ModularRackUi(WasapiSynthHost audioHost, SynthPatch[] patches)
    {
        _audioHost = audioHost;
        _patches = patches;
        _activePatch = patches[0];
    }

    public void SelectPatch(int index)
    {
        if (index < 0 || index >= _patches.Length || index == _patchIndex)
        {
            return;
        }

        _activePatch.Keyboard.NoteOff();
        _patchIndex = index;
        _activePatch = _patches[index];
        _draggingPort = null;
        _audioHost.SwapPatch(_activePatch.Rack, _activePatch.Output);
    }

    public void Render(int windowWidth, int windowHeight, IReadOnlyCollection<int> heldMidiNotes)
    {
        _jackPositions.Clear();
        _hoveredPort = null;

        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(new Vector2(windowWidth, windowHeight));

        ImGuiWindowFlags rootFlags =
            ImGuiWindowFlags.NoTitleBar |
            ImGuiWindowFlags.NoResize |
            ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoCollapse |
            ImGuiWindowFlags.NoBringToFrontOnFocus;

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(10f, 8f));
        ImGui.Begin("GeminiSynthRoot", rootFlags);

        RenderTopBar();
        ImGui.Separator();

        float keyboardHeight = 116f;
        float rackHeight = MathF.Max(260f, ImGui.GetContentRegionAvail().Y - keyboardHeight - 10f);

        // Scrollable Eurorack module rail
        ImGui.BeginChild("RackRail", new Vector2(0, rackHeight), ImGuiChildFlags.None, ImGuiWindowFlags.HorizontalScrollbar);
        RenderModules();
        ImGui.EndChild();

        // Draw patch cables over the rack rail
        RenderPatchCables();

        ImGui.Separator();
        RenderPianoKeyboard(heldMidiNotes);

        ImGui.End();
        ImGui.PopStyleVar();
    }

    private void RenderTopBar()
    {
        ImGui.TextColored(new Vector4(0.35f, 0.85f, 1.0f, 1.0f), "GEMINI SYNTH");
        ImGui.SameLine(0, 14f);

        // Patch selector buttons
        for (int i = 0; i < _patches.Length; i++)
        {
            bool selected = i == _patchIndex;
            if (selected)
            {
                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.20f, 0.52f, 0.72f, 1f));
            }

            if (ImGui.Button($"{i + 1}: {_patches[i].Name}"))
            {
                SelectPatch(i);
            }

            if (selected)
            {
                ImGui.PopStyleColor();
            }

            ImGui.SameLine();
        }

        ImGui.SameLine(0, 14f);
        if (ImGui.Button("+ Add Module"))
        {
            ImGui.OpenPopup("AddModulePopup");
        }

        if (ImGui.BeginPopup("AddModulePopup"))
        {
            Rack rack = _activePatch.Rack;
            if (ImGui.MenuItem("VCO (Oscillator)"))
                rack.EnqueueCommand(() => rack.AddModule(new VcoModule($"VCO {_spawnCounter++}")));
            if (ImGui.MenuItem("VCF (ZDF Filter)"))
                rack.EnqueueCommand(() => rack.AddModule(new VcfModule($"VCF {_spawnCounter++}")));
            if (ImGui.MenuItem("LFO (Modulator)"))
                rack.EnqueueCommand(() => rack.AddModule(new LfoModule($"LFO {_spawnCounter++}")));
            if (ImGui.MenuItem("ADSR (Envelope)"))
                rack.EnqueueCommand(() => rack.AddModule(new AdsrModule($"ADSR {_spawnCounter++}")));
            if (ImGui.MenuItem("VCA (Amplifier)"))
                rack.EnqueueCommand(() => rack.AddModule(new VcaModule($"VCA {_spawnCounter++}")));
            if (ImGui.MenuItem("Mixer (4-Ch)"))
                rack.EnqueueCommand(() => rack.AddModule(new MixerModule($"Mix {_spawnCounter++}")));
            if (ImGui.MenuItem("Oscilloscope"))
                rack.EnqueueCommand(() => rack.AddModule(new OscilloscopeModule($"Scope {_spawnCounter++}")));
            ImGui.EndPopup();
        }

        ImGui.SameLine(0, 14f);
        ImGui.SetNextItemWidth(90f);
        ImGui.SliderFloat("Cables", ref _cableOpacity, 0.15f, 1.0f, "%.2f");

        // Right-aligned status badge
        string status = $"{_audioHost.SampleRate / 1000.0:F1} kHz • {(_audioHost.LowLatencyActive ? "Low-Latency" : "WASAPI")}";
        float statusWidth = ImGui.CalcTextSize(status).X;
        float availX = ImGui.GetContentRegionAvail().X;
        if (availX > statusWidth + 10f)
        {
            ImGui.SameLine(ImGui.GetCursorPosX() + availX - statusWidth);
        }
        else
        {
            ImGui.SameLine(0, 14f);
        }
        ImGui.TextDisabled(status);
    }

    private void RenderModules()
    {
        IReadOnlyList<SynthModule> modules = _activePatch.Rack.Modules;
        float panelHeight = MathF.Max(380f, ImGui.GetContentRegionAvail().Y - 14f);

        for (int i = 0; i < modules.Count; i++)
        {
            if (i > 0)
            {
                ImGui.SameLine(0, 8f);
            }

            RenderModulePanel(modules[i], panelHeight, i);
        }
    }

    private void RenderModulePanel(SynthModule module, float height, int index)
    {
        (float width, uint accent) = module switch
        {
            KeyboardCvModule => (145f, 0xFFFFD166),
            VcoModule => (195f, 0xFFFF8C42),
            LfoModule => (145f, 0xFFC77DFF),
            VcfModule => (185f, 0xFF2EC4B6),
            AdsrModule => (170f, 0xFFFFCA3A),
            VcaModule => (140f, 0xFFFF595E),
            MixerModule => (175f, 0xFF56CFE1),
            OscilloscopeModule => (240f, 0xFF55FF99),
            AudioOutModule => (145f, 0xFFE63946),
            _ => (150f, 0xFF90A4AE)
        };

        ImGui.PushID(index);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0.12f, 0.135f, 0.165f, 1.0f));
        ImGui.PushStyleColor(ImGuiCol.Border, new Vector4(0.24f, 0.27f, 0.33f, 1.0f));
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 6f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(8f, 8f));

        ImGui.BeginChild($"mod_{module.Name}_{index}", new Vector2(width, height), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar);

        // Colored Eurorack header strip
        Vector2 p0 = ImGui.GetWindowPos();
        ImDrawListPtr dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(p0, new Vector2(p0.X + width, p0.Y + 26f), accent, 6f, ImDrawFlags.RoundCornersTop);
        dl.AddText(new Vector2(p0.X + 10f, p0.Y + 6f), 0xFF0E1015, module.Name.ToUpperInvariant());

        ImGui.Dummy(new Vector2(0, 22f));

        // Module-specific controls
        switch (module)
        {
            case KeyboardCvModule key:
                RenderKeyboardControls(key, accent);
                break;
            case VcoModule vco:
                RenderVcoControls(vco, accent);
                break;
            case LfoModule lfo:
                RenderLfoControls(lfo, accent);
                break;
            case VcfModule vcf:
                RenderVcfControls(vcf, accent);
                break;
            case AdsrModule adsr:
                RenderAdsrControls(adsr, accent);
                break;
            case VcaModule vca:
                RenderVcaControls(vca, accent);
                break;
            case MixerModule mix:
                RenderMixerControls(mix, accent);
                break;
            case OscilloscopeModule scope:
                SynthWidgets.DrawOscilloscope(scope, width - 16f, 150f);
                break;
            case AudioOutModule audioOut:
                RenderAudioOutControls(audioOut, accent);
                break;
        }

        // Push jacks neatly toward the bottom of the module faceplate
        float jackAreaHeight = ((module.Inputs.Count + module.Outputs.Count + 2) / 3) * 46f + 10f;
        float spacer = ImGui.GetContentRegionAvail().Y - jackAreaHeight;
        if (spacer > 4f)
        {
            ImGui.Dummy(new Vector2(0, spacer));
        }

        ImGui.Separator();
        RenderModuleJacks(module);

        ImGui.EndChild();
        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor(2);
        ImGui.PopID();
    }

    private static void RenderKeyboardControls(KeyboardCvModule key, uint accent)
    {
        float glide = key.GlideSeconds;
        if (SynthWidgets.Knob("##glide", "Glide", ref glide, 0f, 0.5f, 0.015f, "0.00s", false, 20f, accent))
        {
            key.GlideSeconds = glide;
        }

        ImGui.Spacing();
        float pitchV = key.TargetPitchVolts;
        ImGui.TextDisabled("Pitch CV");
        ImGui.Text($"{pitchV:+0.00;-0.00; 0.00} V");
        ImGui.TextDisabled($"{VoltageMath.VoltsToHz(pitchV):F1} Hz");
        ImGui.Spacing();
        ImGui.TextColored(
            key.IsGateOpen ? new Vector4(0.35f, 1f, 0.55f, 1f) : new Vector4(0.45f, 0.5f, 0.55f, 1f),
            key.IsGateOpen ? "● GATE +5V" : "○ GATE 0V");
    }

    private static void RenderVcoControls(VcoModule vco, uint accent)
    {
        float coarse = vco.CoarseOctave;
        if (SynthWidgets.Knob("##oct", "Octave", ref coarse, -3f, 3f, 0f, "+0;-0;0", false, 18f, accent, stepSize: 1.0f))
            vco.CoarseOctave = coarse;

        ImGui.SameLine();
        float fine = vco.FineTuneSemitones;
        if (SynthWidgets.Knob("##fine", "Semi", ref fine, -12f, 12f, 0f, "+0.0;-0.0;0", false, 18f, accent))
            vco.FineTuneSemitones = fine;

        float fm = vco.FmDepth;
        if (SynthWidgets.Knob("##fm", "FM", ref fm, -2f, 2f, 0f, "F2", false, 18f, accent))
            vco.FmDepth = fm;

        ImGui.SameLine();
        float pw = vco.PulseWidth;
        if (SynthWidgets.Knob("##pw", "PW", ref pw, 0.05f, 0.95f, 0.5f, "F2", false, 18f, accent))
            vco.PulseWidth = pw;

        float pwm = vco.PwmDepth;
        if (SynthWidgets.Knob("##pwm", "PWM", ref pwm, -1f, 1f, 0f, "F2", false, 16f, accent))
            vco.PwmDepth = pwm;

        ImGui.SameLine();
        ImGui.BeginGroup();
        ImGui.Dummy(new Vector2(0, 8f));
        bool isLinear = vco.FmMode == FmMode.Linear;
        if (ImGui.Button(isLinear ? "FM: Lin" : "FM: Exp", new Vector2(68f, 24f)))
        {
            vco.FmMode = isLinear ? FmMode.Exponential : FmMode.Linear;
        }
        ImGui.EndGroup();
    }

    private static void RenderLfoControls(LfoModule lfo, uint accent)
    {
        float rate = lfo.FrequencyHz;
        if (SynthWidgets.Knob("##rate", "Rate Hz", ref rate, 0.05f, 30f, 2f, "F2", true, 20f, accent))
            lfo.FrequencyHz = rate;

        float depth = lfo.Depth;
        if (SynthWidgets.Knob("##depth", "Depth", ref depth, 0f, 1f, 1f, "F2", false, 18f, accent))
            lfo.Depth = depth;
    }

    private static void RenderVcfControls(VcfModule vcf, uint accent)
    {
        float cutoff = vcf.CutoffHz;
        if (SynthWidgets.Knob("##cut", "Cutoff", ref cutoff, 30f, 16000f, 1000f, "F0", true, 21f, accent))
            vcf.CutoffHz = cutoff;

        ImGui.SameLine();
        float res = vcf.Resonance;
        if (SynthWidgets.Knob("##res", "Res", ref res, 0f, 0.96f, 0.25f, "F2", false, 21f, accent))
            vcf.Resonance = res;

        float cvDepth = vcf.CutoffCvDepth;
        if (SynthWidgets.Knob("##cvd", "Cut CV", ref cvDepth, -2f, 2f, 0.5f, "F2", false, 17f, accent))
            vcf.CutoffCvDepth = cvDepth;

        ImGui.SameLine();
        float resCv = vcf.ResonanceCvDepth;
        if (SynthWidgets.Knob("##rcvd", "Res CV", ref resCv, -1f, 1f, 0f, "F2", false, 17f, accent))
            vcf.ResonanceCvDepth = resCv;
    }

    private static void RenderAdsrControls(AdsrModule adsr, uint accent)
    {
        float a = adsr.AttackSeconds;
        if (SynthWidgets.Knob("##a", "Atk", ref a, 0.002f, 4f, 0.01f, "0.00", true, 17f, accent))
            adsr.AttackSeconds = a;

        ImGui.SameLine();
        float d = adsr.DecaySeconds;
        if (SynthWidgets.Knob("##d", "Dec", ref d, 0.005f, 5f, 0.25f, "0.00", true, 17f, accent))
            adsr.DecaySeconds = d;

        float s = adsr.SustainLevel;
        if (SynthWidgets.Knob("##s", "Sus", ref s, 0f, 1f, 0.7f, "F2", false, 17f, accent))
            adsr.SustainLevel = s;

        ImGui.SameLine();
        float r = adsr.ReleaseSeconds;
        if (SynthWidgets.Knob("##r", "Rel", ref r, 0.005f, 6f, 0.3f, "0.00", true, 17f, accent))
            adsr.ReleaseSeconds = r;
    }

    private static void RenderVcaControls(VcaModule vca, uint accent)
    {
        float bias = vca.Bias;
        if (SynthWidgets.Knob("##bias", "Bias", ref bias, 0f, 1f, 0f, "F2", false, 19f, accent))
            vca.Bias = bias;

        float depth = vca.CvDepth;
        if (SynthWidgets.Knob("##cv", "CV Amt", ref depth, 0f, 1f, 1f, "F2", false, 19f, accent))
            vca.CvDepth = depth;
    }

    private static void RenderMixerControls(MixerModule mix, uint accent)
    {
        float g1 = mix.Gain1;
        if (SynthWidgets.Knob("##g1", "Ch 1", ref g1, 0f, 1.5f, 0.5f, "F2", false, 16f, accent)) mix.Gain1 = g1;
        ImGui.SameLine();
        float g2 = mix.Gain2;
        if (SynthWidgets.Knob("##g2", "Ch 2", ref g2, 0f, 1.5f, 0.5f, "F2", false, 16f, accent)) mix.Gain2 = g2;

        float g3 = mix.Gain3;
        if (SynthWidgets.Knob("##g3", "Ch 3", ref g3, 0f, 1.5f, 0.5f, "F2", false, 16f, accent)) mix.Gain3 = g3;
        ImGui.SameLine();
        float g4 = mix.Gain4;
        if (SynthWidgets.Knob("##g4", "Ch 4", ref g4, 0f, 1.5f, 0.5f, "F2", false, 16f, accent)) mix.Gain4 = g4;

        float master = mix.MasterGain;
        if (SynthWidgets.Knob("##gm", "Master", ref master, 0f, 1.5f, 1f, "F2", false, 16f, accent)) mix.MasterGain = master;
    }

    private static void RenderAudioOutControls(AudioOutModule audioOut, uint accent)
    {
        float gain = audioOut.MasterGain;
        if (SynthWidgets.Knob("##gain", "Volume", ref gain, 0f, 1.2f, 0.7f, "F2", false, 22f, accent))
            audioOut.MasterGain = gain;

        ImGui.Spacing();
        ImGui.TextDisabled("Output Level");
        ImGui.ProgressBar(audioOut.PeakMeter, new Vector2(-1f, 14f), string.Empty);
    }

    private void RenderModuleJacks(SynthModule module)
    {
        int col = 0;
        const int colsPerRow = 3;

        foreach (InputPort input in module.Inputs)
        {
            if (col > 0 && col % colsPerRow != 0)
            {
                ImGui.SameLine(0, 4f);
            }

            bool highlight = _draggingPort is OutputPort;
            JackInteraction jack = SynthWidgets.DrawJack(input, isOutput: false, highlight);
            HandleJackInteraction(input, jack);
            col++;
        }

        foreach (OutputPort output in module.Outputs)
        {
            if (col > 0 && col % colsPerRow != 0)
            {
                ImGui.SameLine(0, 4f);
            }

            bool highlight = _draggingPort is InputPort;
            JackInteraction jack = SynthWidgets.DrawJack(output, isOutput: true, highlight);
            HandleJackInteraction(output, jack);
            col++;
        }
    }

    private void HandleJackInteraction(Port port, JackInteraction interaction)
    {
        _jackPositions[port] = interaction.Center;

        if (interaction.Hovered)
        {
            _hoveredPort = port;
        }

        if (interaction.DragStarted)
        {
            _draggingPort = port;
        }

        if (interaction.RightClicked)
        {
            Rack rack = _activePatch.Rack;
            rack.EnqueueCommand(() => rack.DisconnectPort(port));
        }
    }

    private void RenderPatchCables()
    {
        ImDrawListPtr fg = ImGui.GetForegroundDrawList();
        IReadOnlyList<PatchCable> cables = _activePatch.Rack.Cables;

        for (int i = 0; i < cables.Count; i++)
        {
            PatchCable cable = cables[i];
            if (_jackPositions.TryGetValue(cable.Source, out Vector2 a) &&
                _jackPositions.TryGetValue(cable.Destination, out Vector2 b))
            {
                uint color = CablePalette[i % CablePalette.Length];
                SynthWidgets.DrawCable(fg, a, b, color, _cableOpacity);
            }
        }

        // Active cable being dragged by the user
        if (_draggingPort is not null)
        {
            if (_jackPositions.TryGetValue(_draggingPort, out Vector2 startPos))
            {
                Vector2 endPos = _hoveredPort is not null && _jackPositions.TryGetValue(_hoveredPort, out Vector2 snap)
                    ? snap
                    : ImGui.GetMousePos();

                SynthWidgets.DrawCable(fg, startPos, endPos, 0xFFFFFFFF, 0.95f);
            }

            if (ImGui.IsMouseReleased(ImGuiMouseButton.Left))
            {
                if (_hoveredPort is not null && _hoveredPort != _draggingPort)
                {
                    OutputPort? src = _draggingPort as OutputPort ?? _hoveredPort as OutputPort;
                    InputPort? dst = _draggingPort as InputPort ?? _hoveredPort as InputPort;

                    if (src is not null && dst is not null)
                    {
                        Rack rack = _activePatch.Rack;
                        rack.EnqueueCommand(() => rack.Connect(src, dst));
                    }
                }

                _draggingPort = null;
            }
        }
    }

    private void RenderPianoKeyboard(IReadOnlyCollection<int> heldMidiNotes)
    {
        ImGui.BeginGroup();
        ImGui.TextDisabled($"Octave: C{BaseOctave}");
        if (ImGui.Button("Oct -", new Vector2(56f, 24f))) BaseOctave = Math.Clamp(BaseOctave - 1, 1, 6);
        if (ImGui.Button("Oct +", new Vector2(56f, 24f))) BaseOctave = Math.Clamp(BaseOctave + 1, 1, 6);
        ImGui.TextDisabled("Keys: A-K");
        ImGui.EndGroup();

        ImGui.SameLine(0, 12f);

        // 2-octave clickable piano (14 white keys + 10 black keys)
        Vector2 origin = ImGui.GetCursorScreenPos();
        float availWidth = MathF.Max(420f, ImGui.GetContentRegionAvail().X - 4f);
        const int numWhiteKeys = 14;
        float whiteW = MathF.Min(56f, availWidth / numWhiteKeys);
        float whiteH = 92f;
        float blackW = whiteW * 0.62f;
        float blackH = whiteH * 0.58f;

        int startMidi = (BaseOctave + 1) * 12;
        int[] whiteOffsets = [0, 2, 4, 5, 7, 9, 11, 12, 14, 16, 17, 19, 21, 23];
        (int WhiteIdx, int Semitone)[] blackKeys =
        [
            (0, 1), (1, 3), (3, 6), (4, 8), (5, 10),
            (7, 13), (8, 15), (10, 18), (11, 20), (12, 22)
        ];

        ImDrawListPtr dl = ImGui.GetWindowDrawList();
        Vector2 mouse = ImGui.GetMousePos();
        bool mouseDown = ImGui.IsMouseDown(ImGuiMouseButton.Left) && _draggingPort is null;

        // Hit-test black keys first (they sit on top)
        int? clickedNote = null;
        if (mouseDown)
        {
            foreach ((int wi, int semi) in blackKeys)
            {
                Vector2 p0 = new(origin.X + (wi + 1) * whiteW - blackW * 0.5f, origin.Y);
                Vector2 p1 = new(p0.X + blackW, p0.Y + blackH);
                if (mouse.X >= p0.X && mouse.X <= p1.X && mouse.Y >= p0.Y && mouse.Y <= p1.Y)
                {
                    clickedNote = startMidi + semi;
                    break;
                }
            }

            if (clickedNote is null)
            {
                for (int i = 0; i < numWhiteKeys; i++)
                {
                    Vector2 p0 = new(origin.X + i * whiteW, origin.Y);
                    Vector2 p1 = new(p0.X + whiteW, p0.Y + whiteH);
                    if (mouse.X >= p0.X && mouse.X <= p1.X && mouse.Y >= p0.Y && mouse.Y <= p1.Y)
                    {
                        clickedNote = startMidi + whiteOffsets[i];
                        break;
                    }
                }
            }
        }

        if (clickedNote != _mousePianoNote)
        {
            _mousePianoNote = clickedNote;
            if (clickedNote is int note)
            {
                _activePatch.Keyboard.NoteOn(note);
            }
            else if (heldMidiNotes.Count == 0)
            {
                _activePatch.Keyboard.NoteOff();
            }
        }

        // Draw white keys
        for (int i = 0; i < numWhiteKeys; i++)
        {
            int midi = startMidi + whiteOffsets[i];
            bool active = _mousePianoNote == midi || heldMidiNotes.Contains(midi);
            Vector2 p0 = new(origin.X + i * whiteW, origin.Y);
            Vector2 p1 = new(p0.X + whiteW - 2f, p0.Y + whiteH);

            uint fill = active ? 0xFF55D6FF : 0xFFE6EBF2;
            dl.AddRectFilled(p0, p1, fill, 3f, ImDrawFlags.RoundCornersBottom);
            dl.AddRect(p0, p1, 0xFF20242C, 3f, ImDrawFlags.RoundCornersBottom);
        }

        // Draw black keys
        foreach ((int wi, int semi) in blackKeys)
        {
            int midi = startMidi + semi;
            bool active = _mousePianoNote == midi || heldMidiNotes.Contains(midi);
            Vector2 p0 = new(origin.X + (wi + 1) * whiteW - blackW * 0.5f, origin.Y);
            Vector2 p1 = new(p0.X + blackW, p0.Y + blackH);

            uint fill = active ? 0xFF33B5E5 : 0xFF1A1D24;
            dl.AddRectFilled(p0, p1, fill, 2f, ImDrawFlags.RoundCornersBottom);
            dl.AddRect(p0, p1, 0xFF0A0C10, 2f, ImDrawFlags.RoundCornersBottom);
        }

        ImGui.Dummy(new Vector2(numWhiteKeys * whiteW, whiteH));
    }
}
