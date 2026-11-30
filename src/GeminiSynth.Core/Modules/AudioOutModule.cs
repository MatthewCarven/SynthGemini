using GeminiSynth.Core.Engine;
using GeminiSynth.Core.Math;

namespace GeminiSynth.Core.Modules;

/// <summary>
/// Final stereo output stage. Converts ±5V Eurorack audio into ±1.0 PCM floats
/// with gentle tanh soft-clipping to prevent harsh digital clipping.
/// If Right is unpatched, Left is automatically normalled to both channels (mono-to-stereo).
/// </summary>
public sealed class AudioOutModule : SynthModule
{
    private readonly float[] _renderedLeft = new float[Port.MaxBlockSize];
    private readonly float[] _renderedRight = new float[Port.MaxBlockSize];
    private volatile float _masterGain = 0.65f;
    private volatile float _peakMeter;

    public InputPort Left { get; }
    public InputPort Right { get; }

    public float MasterGain
    {
        get => _masterGain;
        set => _masterGain = System.Math.Clamp(value, 0.0f, 1.5f);
    }

    /// <summary>
    /// Recent peak output level [0.0, 1.0] for UI metering.
    /// </summary>
    public float PeakMeter => _peakMeter;

    public AudioOutModule(string name = "AudioOut") : base(name)
    {
        Left = AddInput("L");
        Right = AddInput("R");
    }

    public ReadOnlySpan<float> RenderedLeft(int blockSize) => _renderedLeft.AsSpan(0, blockSize);
    public ReadOnlySpan<float> RenderedRight(int blockSize) => _renderedRight.AsSpan(0, blockSize);

    public override void Process(float sampleRate, int blockSize)
    {
        ReadOnlySpan<float> leftIn = Left.ReadSpan(blockSize);
        ReadOnlySpan<float> rightIn = Right.IsConnected ? Right.ReadSpan(blockSize) : leftIn;

        float scale = _masterGain / VoltageMath.AudioPeakVolts;
        float peak = 0.0f;

        for (int i = 0; i < blockSize; i++)
        {
            float l = VoltageMath.SoftClip(leftIn[i] * scale);
            float r = VoltageMath.SoftClip(rightIn[i] * scale);

            _renderedLeft[i] = l;
            _renderedRight[i] = r;

            float absMax = MathF.Max(MathF.Abs(l), MathF.Abs(r));
            if (absMax > peak)
            {
                peak = absMax;
            }
        }

        _peakMeter = peak;
    }
}
