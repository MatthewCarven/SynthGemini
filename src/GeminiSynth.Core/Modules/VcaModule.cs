using GeminiSynth.Core.Engine;
using GeminiSynth.Core.Math;

namespace GeminiSynth.Core.Modules;

/// <summary>
/// Linear Voltage-Controlled Amplifier (VCA).
/// Scales AudioIn by (Bias + (CvIn / 10V) * CvDepth).
/// </summary>
public sealed class VcaModule : SynthModule
{
    private volatile float _bias;
    private volatile float _cvDepth = 1.0f;

    public InputPort AudioIn { get; }
    public InputPort CvIn { get; }
    public OutputPort AudioOut { get; }

    /// <summary>
    /// Base open level [0.0, 1.0] when CvIn is 0V.
    /// </summary>
    public float Bias
    {
        get => _bias;
        set => _bias = System.Math.Clamp(value, 0.0f, 1.0f);
    }

    /// <summary>
    /// Modulation depth for CvIn [0.0, 1.0] (10V CV = unity gain at depth 1.0).
    /// </summary>
    public float CvDepth
    {
        get => _cvDepth;
        set => _cvDepth = System.Math.Clamp(value, 0.0f, 1.0f);
    }

    public VcaModule(string name = "VCA") : base(name)
    {
        AudioIn = AddInput("In", normalledVoltage: 0.0f);
        CvIn = AddInput("CV", normalledVoltage: 0.0f);
        AudioOut = AddOutput("Out");
    }

    public override void Process(float sampleRate, int blockSize)
    {
        ReadOnlySpan<float> audioIn = AudioIn.ReadSpan(blockSize);
        ReadOnlySpan<float> cvIn = CvIn.ReadSpan(blockSize);
        Span<float> audioOut = AudioOut.GetBuffer(blockSize);

        float bias = _bias;
        float cvScale = _cvDepth / VoltageMath.EnvelopeMaxVolts;

        for (int i = 0; i < blockSize; i++)
        {
            float gain = System.Math.Clamp(bias + cvIn[i] * cvScale, 0.0f, 2.0f);
            audioOut[i] = audioIn[i] * gain;
        }
    }
}
