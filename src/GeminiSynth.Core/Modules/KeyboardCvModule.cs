using GeminiSynth.Core.Engine;
using GeminiSynth.Core.Math;

namespace GeminiSynth.Core.Modules;

/// <summary>
/// Monophonic CV/Gate controller (e.g., driven by PC keyboard or MIDI).
/// Outputs 1V/Octave PitchCv (with optional analog portamento glide) and +5V Gate.
/// </summary>
public sealed class KeyboardCvModule : SynthModule
{
    private volatile float _targetPitchVolts;
    private volatile int _gateOpen;
    private volatile float _glideSeconds;
    private float _currentPitchVolts;

    public OutputPort PitchCv { get; }
    public OutputPort Gate { get; }

    /// <summary>
    /// Portamento / glide time in seconds (0 = instant pitch change).
    /// </summary>
    public float GlideSeconds
    {
        get => _glideSeconds;
        set => _glideSeconds = System.Math.Clamp(value, 0.0f, 2.0f);
    }

    public bool IsGateOpen => _gateOpen != 0;
    public float TargetPitchVolts => _targetPitchVolts;

    public KeyboardCvModule(string name = "KeyCV") : base(name)
    {
        PitchCv = AddOutput("V/Oct");
        Gate = AddOutput("Gate");
    }

    public void NoteOn(int midiNote)
    {
        _targetPitchVolts = VoltageMath.MidiNoteToVolts(midiNote);
        _gateOpen = 1;
    }

    public void SetPitchVolts(float volts, bool gateOpen)
    {
        _targetPitchVolts = volts;
        _gateOpen = gateOpen ? 1 : 0;
    }

    public void NoteOff()
    {
        _gateOpen = 0;
    }

    public override void Process(float sampleRate, int blockSize)
    {
        Span<float> pitchOut = PitchCv.GetBuffer(blockSize);
        Span<float> gateOut = Gate.GetBuffer(blockSize);

        float target = _targetPitchVolts;
        float gateVoltage = _gateOpen != 0 ? VoltageMath.GateHighVolts : 0.0f;
        float glide = _glideSeconds;

        if (glide <= 0.0005f)
        {
            _currentPitchVolts = target;
            pitchOut.Fill(target);
        }
        else
        {
            // One-pole exponential slew limiter for smooth analog glide
            float coeff = 1.0f - MathF.Exp(-1.0f / (glide * sampleRate));
            float current = _currentPitchVolts;
            for (int i = 0; i < blockSize; i++)
            {
                current += (target - current) * coeff;
                pitchOut[i] = current;
            }
            _currentPitchVolts = current;
        }

        gateOut.Fill(gateVoltage);
    }
}
