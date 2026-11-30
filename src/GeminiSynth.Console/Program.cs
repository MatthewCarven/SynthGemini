using System.Diagnostics;
using GeminiSynth.Console;
using GeminiSynth.Core.Math;
using GeminiSynth.Core.Patches;

using var host = new WasapiSynthHost(latencyMs: 20);
int sampleRate = host.SampleRate;

SynthPatch[] patches =
[
    FactoryPatches.CreateClassicSubtractive(sampleRate),
    FactoryPatches.CreateFmBell(sampleRate),
    FactoryPatches.CreateWobbleBass(sampleRate)
];

int patchIndex = 0;
SynthPatch active = patches[patchIndex];

int baseOctave = 4; // C4 = MIDI 60 = 0.00V
bool autoGate = true;
string lastNoteName = "---";
long gateReleaseAtMs = 0;
var clock = Stopwatch.StartNew();

// Piano layout: A W S E D F T G Y H U J K (C to C)
Dictionary<ConsoleKey, (int Semitone, string Name)> keyMap = new()
{
    [ConsoleKey.A] = (0, "C"),
    [ConsoleKey.W] = (1, "C#"),
    [ConsoleKey.S] = (2, "D"),
    [ConsoleKey.E] = (3, "D#"),
    [ConsoleKey.D] = (4, "E"),
    [ConsoleKey.F] = (5, "F"),
    [ConsoleKey.T] = (6, "F#"),
    [ConsoleKey.G] = (7, "G"),
    [ConsoleKey.Y] = (8, "G#"),
    [ConsoleKey.H] = (9, "A"),
    [ConsoleKey.U] = (10, "A#"),
    [ConsoleKey.J] = (11, "B"),
    [ConsoleKey.K] = (12, "C+1"),
};

host.Initialize(active.Rack, active.Output);
host.Start();

Console.CursorVisible = false;
RenderUi(active, patchIndex, baseOctave, autoGate, lastNoteName, sampleRate);

bool running = true;
long lastUiRefreshMs = 0;

try
{
    while (running)
    {
        long nowMs = clock.ElapsedMilliseconds;

        if (autoGate && active.Keyboard.IsGateOpen && gateReleaseAtMs > 0 && nowMs >= gateReleaseAtMs)
        {
            active.Keyboard.NoteOff();
            gateReleaseAtMs = 0;
        }

        if (Console.KeyAvailable)
        {
            ConsoleKeyInfo keyInfo = Console.ReadKey(intercept: true);
            bool uiChanged = true;

            if (keyMap.TryGetValue(keyInfo.Key, out var note))
            {
                int midiNote = (baseOctave + 1) * 12 + note.Semitone;
                active.Keyboard.NoteOn(midiNote);
                lastNoteName = $"{note.Name}{baseOctave + (note.Semitone >= 12 ? 1 : 0)}";
                gateReleaseAtMs = autoGate ? nowMs + 420 : 0;
            }
            else
            {
                switch (keyInfo.Key)
                {
                    case ConsoleKey.Escape:
                        running = false;
                        break;

                    case ConsoleKey.Spacebar:
                        active.Keyboard.NoteOff();
                        gateReleaseAtMs = 0;
                        break;

                    case ConsoleKey.Tab:
                        autoGate = !autoGate;
                        if (autoGate)
                        {
                            active.Keyboard.NoteOff();
                        }
                        break;

                    case ConsoleKey.D1:
                    case ConsoleKey.D2:
                    case ConsoleKey.D3:
                        int nextIndex = keyInfo.Key - ConsoleKey.D1;
                        if (nextIndex != patchIndex)
                        {
                            active.Keyboard.NoteOff();
                            patchIndex = nextIndex;
                            active = patches[patchIndex];
                            host.SwapPatch(active.Rack, active.Output);
                        }
                        break;

                    case ConsoleKey.Z:
                        baseOctave = Math.Clamp(baseOctave - 1, 1, 7);
                        break;

                    case ConsoleKey.X:
                        baseOctave = Math.Clamp(baseOctave + 1, 1, 7);
                        break;

                    case ConsoleKey.LeftArrow:
                        if (active.Filter is not null)
                        {
                            active.Filter.CutoffHz *= 0.85f;
                        }
                        break;

                    case ConsoleKey.RightArrow:
                        if (active.Filter is not null)
                        {
                            active.Filter.CutoffHz *= 1.18f;
                        }
                        break;

                    case ConsoleKey.DownArrow:
                        if (active.Filter is not null)
                        {
                            active.Filter.Resonance -= 0.05f;
                        }
                        break;

                    case ConsoleKey.UpArrow:
                        if (active.Filter is not null)
                        {
                            active.Filter.Resonance += 0.05f;
                        }
                        break;

                    case ConsoleKey.Oem4: // [
                        active.MainVco.FmDepth -= 0.1f;
                        break;

                    case ConsoleKey.Oem6: // ]
                        active.MainVco.FmDepth += 0.1f;
                        break;

                    case ConsoleKey.OemMinus:
                        if (active.Lfo is not null)
                        {
                            active.Lfo.FrequencyHz *= 0.85f;
                        }
                        break;

                    case ConsoleKey.OemPlus:
                        if (active.Lfo is not null)
                        {
                            active.Lfo.FrequencyHz *= 1.18f;
                        }
                        break;

                    default:
                        uiChanged = false;
                        break;
                }
            }

            if (uiChanged)
            {
                RenderUi(active, patchIndex, baseOctave, autoGate, lastNoteName, sampleRate);
                lastUiRefreshMs = nowMs;
            }
        }
        else if (nowMs - lastUiRefreshMs >= 80)
        {
            RenderUi(active, patchIndex, baseOctave, autoGate, lastNoteName, sampleRate);
            lastUiRefreshMs = nowMs;
        }

        Thread.Sleep(10);
    }
}
finally
{
    Console.CursorVisible = true;
    Console.ResetColor();
    Console.WriteLine();
}

static void RenderUi(SynthPatch patch, int patchIndex, int baseOctave, bool autoGate, string lastNote, int sampleRate)
{
    float pitchV = patch.Keyboard.TargetPitchVolts;
    float freqHz = VoltageMath.VoltsToHz(pitchV);
    string gateStatus = patch.Keyboard.IsGateOpen ? "+5.0V (HIGH)" : " 0.0V (LOW) ";

    int meterBars = (int)MathF.Round(Math.Clamp(patch.Output.PeakMeter, 0f, 1f) * 24);
    string meter = new string('█', meterBars) + new string('░', 24 - meterBars);

    Console.SetCursorPosition(0, 0);
    Console.WriteLine("======================================================================");
    Console.WriteLine($"  GEMINI SYNTH — Modular CV Synthesizer ({sampleRate / 1000.0:F1} kHz / Eurorack)     ");
    Console.WriteLine("======================================================================");
    Console.WriteLine($"  Patch [{patchIndex + 1}/3]: {patch.Name,-52}");
    Console.WriteLine($"  {patch.Description,-66}");
    Console.WriteLine("----------------------------------------------------------------------");
    Console.WriteLine($"  Note: {lastNote,-6}  |  Pitch CV: {pitchV:+0.00;-0.00; 0.00} V ({freqHz,7:F1} Hz)  |  Gate: {gateStatus}");
    Console.WriteLine($"  Octave: C{baseOctave}    |  Gate Mode: {(autoGate ? "Auto-Pluck" : "Hold/Drone"),-12}  |  Out: [{meter}]");
    Console.WriteLine("----------------------------------------------------------------------");
    Console.WriteLine($"  VCF Cutoff : {(patch.Filter?.CutoffHz ?? 0f),7:F0} Hz   |  VCF Resonance : {(patch.Filter?.Resonance ?? 0f),5:F2}");
    Console.WriteLine($"  VCO FM     : {patch.MainVco.FmDepth,+7:F2}      |  LFO Rate      : {(patch.Lfo?.FrequencyHz ?? 0f),5:F2} Hz");
    Console.WriteLine("----------------------------------------------------------------------");
    Console.WriteLine("  KEYS : [A W S E D F T G Y H U J K] Play Notes   [Z/X] Octave -/+    ");
    Console.WriteLine("         [1/2/3] Switch Patch    [Tab] Auto/Hold  [Space] Gate Off    ");
    Console.WriteLine("         [←/→] Filter Cutoff     [↑/↓] Resonance                      ");
    Console.WriteLine("         [[ / ]] FM Depth        [- / =] LFO Rate [Esc] Quit          ");
    Console.WriteLine("======================================================================");
}
