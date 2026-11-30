using GeminiSynth.Core.Engine;
using GeminiSynth.Core.Math;

namespace GeminiSynth.Core.Modules;

public enum FmMode
{
    Exponential,
    Linear
}

/// <summary>
/// Voltage-Controlled Oscillator (VCO) with 1V/Octave pitch tracking,
/// FM and PWM control voltage inputs, and PolyBLEP anti-aliased waveforms (±5V).
/// </summary>
public sealed class VcoModule : SynthModule
{
    private const float TwoPi = MathF.PI * 2.0f;

    private float _phase;
    private volatile float _coarseOctave;
    private volatile float _fineTuneSemitones;
    private volatile float _fmDepth;
    private volatile float _pulseWidth = 0.5f;
    private volatile float _pwmDepth;
    private volatile int _fmMode = (int)FmMode.Exponential;

    public InputPort PitchCv { get; }
    public InputPort FmCv { get; }
    public InputPort PwmCv { get; }

    public OutputPort Sine { get; }
    public OutputPort Triangle { get; }
    public OutputPort Saw { get; }
    public OutputPort Pulse { get; }

    public float CoarseOctave
    {
        get => _coarseOctave;
        set => _coarseOctave = System.Math.Clamp(value, -5.0f, 5.0f);
    }

    public float FineTuneSemitones
    {
        get => _fineTuneSemitones;
        set => _fineTuneSemitones = System.Math.Clamp(value, -12.0f, 12.0f);
    }

    /// <summary>
    /// Attenuverter for the FM CV input (-2.0 to +2.0).
    /// In Exponential mode, scales ±5V into octaves; in Linear mode, scales Hz proportionally.
    /// </summary>
    public float FmDepth
    {
        get => _fmDepth;
        set => _fmDepth = System.Math.Clamp(value, -2.0f, 2.0f);
    }

    public FmMode FmMode
    {
        get => (FmMode)_fmMode;
        set => _fmMode = (int)value;
    }

    public float PulseWidth
    {
        get => _pulseWidth;
        set => _pulseWidth = System.Math.Clamp(value, 0.05f, 0.95f);
    }

    public float PwmDepth
    {
        get => _pwmDepth;
        set => _pwmDepth = System.Math.Clamp(value, -1.0f, 1.0f);
    }

    public VcoModule(string name = "VCO") : base(name)
    {
        PitchCv = AddInput("V/Oct", normalledVoltage: 0.0f);
        FmCv = AddInput("FM", normalledVoltage: 0.0f);
        PwmCv = AddInput("PWM", normalledVoltage: 0.0f);

        Sine = AddOutput("Sine");
        Triangle = AddOutput("Tri");
        Saw = AddOutput("Saw");
        Pulse = AddOutput("Pulse");
    }

    public override void Process(float sampleRate, int blockSize)
    {
        ReadOnlySpan<float> pitchIn = PitchCv.ReadSpan(blockSize);
        ReadOnlySpan<float> fmIn = FmCv.ReadSpan(blockSize);
        ReadOnlySpan<float> pwmIn = PwmCv.ReadSpan(blockSize);

        Span<float> sineOut = Sine.GetBuffer(blockSize);
        Span<float> triOut = Triangle.GetBuffer(blockSize);
        Span<float> sawOut = Saw.GetBuffer(blockSize);
        Span<float> pulseOut = Pulse.GetBuffer(blockSize);

        float baseTuneVolts = _coarseOctave + VoltageMath.SemitonesToVolts(_fineTuneSemitones);
        float fmDepth = _fmDepth;
        FmMode fmMode = (FmMode)_fmMode;
        float basePw = _pulseWidth;
        float pwmDepth = _pwmDepth;
        float invSampleRate = 1.0f / sampleRate;
        float maxFreq = sampleRate * 0.45f;
        float phase = _phase;

        for (int i = 0; i < blockSize; i++)
        {
            float pitchVolts = pitchIn[i] + baseTuneVolts;
            float freq;

            if (fmMode == FmMode.Exponential)
            {
                // ±5V FM scaled by FmDepth (at FmDepth=1.0, ±5V swings ±1 octave)
                pitchVolts += (fmIn[i] * 0.2f) * fmDepth;
                freq = VoltageMath.VoltsToHz(pitchVolts);
            }
            else
            {
                float baseFreq = VoltageMath.VoltsToHz(pitchVolts);
                // Linear FM scaled relative to carrier frequency for musical timbres
                freq = baseFreq + (fmIn[i] * 0.2f) * fmDepth * baseFreq * 2.0f;
            }

            freq = System.Math.Clamp(freq, -maxFreq, maxFreq);
            float dt = freq * invSampleRate;
            float absDt = MathF.Abs(dt);

            // 1. Sine (±1 -> ±5V)
            float sine = MathF.Sin(TwoPi * phase);
            sineOut[i] = sine * VoltageMath.AudioPeakVolts;

            // 2. Triangle (±1 -> ±5V)
            float tri = 4.0f * MathF.Abs(phase - 0.5f) - 1.0f;
            triOut[i] = tri * VoltageMath.AudioPeakVolts;

            // 3. Sawtooth with PolyBLEP anti-aliasing (±1 -> ±5V)
            float saw = 2.0f * phase - 1.0f;
            saw -= VoltageMath.PolyBlep(phase, absDt);
            sawOut[i] = saw * VoltageMath.AudioPeakVolts;

            // 4. Pulse with PWM & PolyBLEP anti-aliasing (±1 -> ±5V)
            float pw = System.Math.Clamp(basePw + (pwmIn[i] * 0.08f) * pwmDepth, 0.05f, 0.95f);
            float pulse = phase < pw ? 1.0f : -1.0f;
            pulse += VoltageMath.PolyBlep(phase, absDt);
            float shiftedPhase = phase - pw;
            if (shiftedPhase < 0.0f)
            {
                shiftedPhase += 1.0f;
            }
            pulse -= VoltageMath.PolyBlep(shiftedPhase, absDt);
            pulseOut[i] = pulse * VoltageMath.AudioPeakVolts;

            // Advance and wrap phase in [0, 1)
            phase += dt;
            if (phase >= 1.0f)
            {
                phase -= MathF.Floor(phase);
            }
            else if (phase < 0.0f)
            {
                phase -= MathF.Floor(phase);
            }
        }

        _phase = phase;
    }
}
