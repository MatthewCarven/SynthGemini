using System.Numerics;
using GeminiSynth.Core.Patches;
using GeminiSynth.Desktop;
using GeminiSynth.Desktop.Ui;
using ImGuiNET;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.OpenGL.Extensions.ImGui;
using Silk.NET.Windowing;

// Start low-latency WASAPI audio host at the device's native sample rate
using var audioHost = new WasapiSynthHost(latencyMs: 20);
int sampleRate = audioHost.SampleRate;

SynthPatch[] patches =
[
    FactoryPatches.CreateClassicSubtractive(sampleRate),
    FactoryPatches.CreateFmBell(sampleRate),
    FactoryPatches.CreateWobbleBass(sampleRate)
];

audioHost.Initialize(patches[0].Rack, patches[0].Output);
audioHost.Start();

var rackUi = new ModularRackUi(audioHost, patches);

// PC keyboard -> semitone mapping (A W S E D F T G Y H U J K)
Dictionary<Key, int> keySemitones = new()
{
    [Key.A] = 0,  [Key.W] = 1,  [Key.S] = 2,  [Key.E] = 3,
    [Key.D] = 4,  [Key.F] = 5,  [Key.T] = 6,  [Key.G] = 7,
    [Key.Y] = 8,  [Key.H] = 9,  [Key.U] = 10, [Key.J] = 11,
    [Key.K] = 12
};

// Monophonic last-note-priority stack for smooth legato playing
List<(Key Key, int MidiNote)> heldNotes = [];

WindowOptions options = WindowOptions.Default with
{
    Title = "Gemini Synth — Modular CV Synthesizer",
    Size = new Vector2D<int>(1480, 860),
    VSync = true
};

IWindow window = Window.Create(options);
GL? gl = null;
IInputContext? input = null;
ImGuiController? imgui = null;

window.Load += () =>
{
    gl = window.CreateOpenGL();
    input = window.CreateInput();
    imgui = new ImGuiController(gl, window, input);

    ApplyEurorackDarkTheme();

    foreach (IKeyboard keyboard in input.Keyboards)
    {
        keyboard.KeyDown += (_, key, _) =>
        {
            if (keySemitones.TryGetValue(key, out int semi))
            {
                if (heldNotes.Any(n => n.Key == key))
                {
                    return;
                }

                int midi = (rackUi.BaseOctave + 1) * 12 + semi;
                heldNotes.Add((key, midi));
                rackUi.ActivePatch.Keyboard.NoteOn(midi);
            }
            else if (key == Key.Z)
            {
                rackUi.BaseOctave = Math.Clamp(rackUi.BaseOctave - 1, 1, 6);
            }
            else if (key == Key.X)
            {
                rackUi.BaseOctave = Math.Clamp(rackUi.BaseOctave + 1, 1, 6);
            }
            else if (key == Key.Number1)
            {
                heldNotes.Clear();
                rackUi.SelectPatch(0);
            }
            else if (key == Key.Number2)
            {
                heldNotes.Clear();
                rackUi.SelectPatch(1);
            }
            else if (key == Key.Number3)
            {
                heldNotes.Clear();
                rackUi.SelectPatch(2);
            }
        };

        keyboard.KeyUp += (_, key, _) =>
        {
            int removed = heldNotes.RemoveAll(n => n.Key == key);
            if (removed > 0)
            {
                if (heldNotes.Count > 0)
                {
                    rackUi.ActivePatch.Keyboard.NoteOn(heldNotes[^1].MidiNote);
                }
                else
                {
                    rackUi.ActivePatch.Keyboard.NoteOff();
                }
            }
        };
    }
};

window.FramebufferResize += size =>
{
    gl?.Viewport(size);
};

window.Render += delta =>
{
    if (gl is null || imgui is null)
    {
        return;
    }

    imgui.Update((float)delta);

    gl.ClearColor(0.07f, 0.08f, 0.10f, 1.0f);
    gl.Clear(ClearBufferMask.ColorBufferBit);

    int[] activeMidis = heldNotes.Select(n => n.MidiNote).ToArray();
    rackUi.Render(window.Size.X, window.Size.Y, activeMidis);

    imgui.Render();
};

window.Closing += () =>
{
    imgui?.Dispose();
    input?.Dispose();
    gl?.Dispose();
};

window.Run();

static void ApplyEurorackDarkTheme()
{
    ImGui.StyleColorsDark();
    ImGuiStylePtr style = ImGui.GetStyle();
    style.WindowRounding = 0f;
    style.FrameRounding = 4f;
    style.GrabRounding = 4f;
    style.PopupRounding = 5f;
    style.ScrollbarRounding = 6f;

    style.Colors[(int)ImGuiCol.WindowBg] = new Vector4(0.08f, 0.09f, 0.11f, 1.0f);
    style.Colors[(int)ImGuiCol.Button] = new Vector4(0.18f, 0.21f, 0.27f, 1.0f);
    style.Colors[(int)ImGuiCol.ButtonHovered] = new Vector4(0.26f, 0.31f, 0.40f, 1.0f);
    style.Colors[(int)ImGuiCol.ButtonActive] = new Vector4(0.20f, 0.48f, 0.68f, 1.0f);
    style.Colors[(int)ImGuiCol.FrameBg] = new Vector4(0.15f, 0.17f, 0.22f, 1.0f);
    style.Colors[(int)ImGuiCol.SliderGrab] = new Vector4(0.35f, 0.80f, 1.0f, 1.0f);
    style.Colors[(int)ImGuiCol.PlotHistogram] = new Vector4(0.30f, 0.88f, 0.62f, 1.0f);
}
