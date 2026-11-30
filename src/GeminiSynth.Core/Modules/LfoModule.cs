using GeminiSynth.Core.Engine;
using GeminiSynth.Core.Math;

namespace GeminiSynth.Core.Modules;

/// <summary>
/// Low-Frequency Oscillator (LFO) outputting ±5V bipolar modulation signals.
/// </summary>
public sealed class LfoModule : SynthModule
{
    private const float TwoPi = MathF.PI * 2.0f;

    private float _phase;
    private volatile float _frequencyHz = 2.0f;
    private volatile float _depth = 1.0f;

    public InputPort RateCv { get; }

    public OutputPort Sine { get; }
    public OutputPort Triangle { get; }
    public OutputPort Saw { get; }
    public OutputPort Square { get; }

    public float FrequencyHz
    {
        get => _frequencyHz;
        set => _frequencyHz = System.Math.Clamp(value, 0.01f, 100.0f);
    }

    public float Depth
    {
        get => _depth;
        set => _depth = System.Math.Clamp(value, 0.0f, 1.0f);
    }

    public LfoModule(string name = "LFO") : base(name)
    {
        RateCv = AddInput("RateCV", normalledVoltage: 0.0f);

        Sine = AddOutput("Sine");
        Triangle = AddOutput("Tri");
        Saw = AddOutput("Saw");
        Square = AddOutput("Square");
    }

    public override void Process(float sampleRate, int blockSize)
    {
        ReadOnlySpan<float> rateCv = RateCv.ReadSpan(blockSize);

        Span<float> sineOut = Sine.GetBuffer(blockSize);
        Span<float> triOut = Triangle.GetBuffer(blockSize);
        Span<float> sawOut = Saw.GetBuffer(blockSize);
        Span<float> sqOut = Square.GetBuffer(blockSize);

        float baseFreq = _frequencyHz;
        float amplitude = VoltageMath.AudioPeakVolts * _depth;
        float invSampleRate = 1.0f / sampleRate;
        float phase = _phase;

        for (int i = 0; i < blockSize; i++)
        {
            float freq = baseFreq * MathF.Pow(2.0f, System.Math.Clamp(rateCv[i], -6.0f, 6.0f));
            freq = System.Math.Clamp(freq, 0.005f, 200.0f);

            sineOut[i] = MathF.Sin(TwoPi * phase) * amplitude;
            triOut[i] = (4.0f * MathF.Abs(phase - 0.5f) - 1.0f) * amplitude;
            sawOut[i] = (2.0f * phase - 1.0f) * amplitude;
            sqOut[i] = (phase < 0.5f ? 1.0f : -1.0f) * amplitude;

            phase += freq * invSampleRate;
            if (phase >= 1.0f)
            {
                phase -= MathF.Floor(phase);
            }
        }

        _phase = phase;
    }
}
