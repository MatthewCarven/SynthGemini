using GeminiSynth.Core.Engine;

namespace GeminiSynth.Core.Modules;

/// <summary>
/// 4-channel voltage mixer with per-channel gain (attenuverter) and master gain.
/// Works equally well for audio signals and CV signals.
/// </summary>
public sealed class MixerModule : SynthModule
{
    private volatile float _gain1 = 0.5f;
    private volatile float _gain2 = 0.5f;
    private volatile float _gain3 = 0.5f;
    private volatile float _gain4 = 0.5f;
    private volatile float _masterGain = 1.0f;

    public InputPort In1 { get; }
    public InputPort In2 { get; }
    public InputPort In3 { get; }
    public InputPort In4 { get; }
    public OutputPort Out { get; }

    public float Gain1 { get => _gain1; set => _gain1 = System.Math.Clamp(value, -2.0f, 2.0f); }
    public float Gain2 { get => _gain2; set => _gain2 = System.Math.Clamp(value, -2.0f, 2.0f); }
    public float Gain3 { get => _gain3; set => _gain3 = System.Math.Clamp(value, -2.0f, 2.0f); }
    public float Gain4 { get => _gain4; set => _gain4 = System.Math.Clamp(value, -2.0f, 2.0f); }
    public float MasterGain { get => _masterGain; set => _masterGain = System.Math.Clamp(value, 0.0f, 2.0f); }

    public MixerModule(string name = "Mixer") : base(name)
    {
        In1 = AddInput("In1");
        In2 = AddInput("In2");
        In3 = AddInput("In3");
        In4 = AddInput("In4");
        Out = AddOutput("Out");
    }

    public override void Process(float sampleRate, int blockSize)
    {
        ReadOnlySpan<float> in1 = In1.ReadSpan(blockSize);
        ReadOnlySpan<float> in2 = In2.ReadSpan(blockSize);
        ReadOnlySpan<float> in3 = In3.ReadSpan(blockSize);
        ReadOnlySpan<float> in4 = In4.ReadSpan(blockSize);
        Span<float> output = Out.GetBuffer(blockSize);

        float g1 = _gain1;
        float g2 = _gain2;
        float g3 = _gain3;
        float g4 = _gain4;
        float master = _masterGain;

        for (int i = 0; i < blockSize; i++)
        {
            output[i] = (in1[i] * g1 + in2[i] * g2 + in3[i] * g3 + in4[i] * g4) * master;
        }
    }
}
