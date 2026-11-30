using GeminiSynth.Core.Engine;

namespace GeminiSynth.Core.Modules;

/// <summary>
/// Voltage-Controlled State Variable Filter (Cytomic ZDF SVF) with simultaneous
/// Low-Pass, Band-Pass, and High-Pass outputs.
/// Cutoff CV uses 1V/Octave scaling for musical filter tracking and envelope sweeps.
/// </summary>
public sealed class VcfModule : SynthModule
{
    private float _ic1eq;
    private float _ic2eq;

    private volatile float _cutoffHz = 1200.0f;
    private volatile float _cutoffCvDepth = 1.0f;
    private volatile float _resonance = 0.25f;
    private volatile float _resonanceCvDepth;

    public InputPort AudioIn { get; }
    public InputPort CutoffCv { get; }
    public InputPort ResonanceCv { get; }

    public OutputPort LowPass { get; }
    public OutputPort BandPass { get; }
    public OutputPort HighPass { get; }

    public float CutoffHz
    {
        get => _cutoffHz;
        set => _cutoffHz = System.Math.Clamp(value, 20.0f, 18_000.0f);
    }

    /// <summary>
    /// Attenuverter for Cutoff CV (-2.0 to +2.0). At 1.0, +1V doubles cutoff frequency (1V/Oct).
    /// </summary>
    public float CutoffCvDepth
    {
        get => _cutoffCvDepth;
        set => _cutoffCvDepth = System.Math.Clamp(value, -2.0f, 2.0f);
    }

    public float Resonance
    {
        get => _resonance;
        set => _resonance = System.Math.Clamp(value, 0.0f, 0.98f);
    }

    public float ResonanceCvDepth
    {
        get => _resonanceCvDepth;
        set => _resonanceCvDepth = System.Math.Clamp(value, -1.0f, 1.0f);
    }

    public VcfModule(string name = "VCF") : base(name)
    {
        AudioIn = AddInput("In", normalledVoltage: 0.0f);
        CutoffCv = AddInput("CutoffCV", normalledVoltage: 0.0f);
        ResonanceCv = AddInput("ResCV", normalledVoltage: 0.0f);

        LowPass = AddOutput("LP");
        BandPass = AddOutput("BP");
        HighPass = AddOutput("HP");
    }

    public override void Process(float sampleRate, int blockSize)
    {
        ReadOnlySpan<float> audioIn = AudioIn.ReadSpan(blockSize);
        ReadOnlySpan<float> cutoffCv = CutoffCv.ReadSpan(blockSize);
        ReadOnlySpan<float> resCv = ResonanceCv.ReadSpan(blockSize);

        Span<float> lpOut = LowPass.GetBuffer(blockSize);
        Span<float> bpOut = BandPass.GetBuffer(blockSize);
        Span<float> hpOut = HighPass.GetBuffer(blockSize);

        float baseCutoff = _cutoffHz;
        float cutoffCvDepth = _cutoffCvDepth;
        float baseRes = _resonance;
        float resCvDepth = _resonanceCvDepth;
        float maxCutoff = sampleRate * 0.45f;
        float piOverSr = MathF.PI / sampleRate;

        float ic1 = _ic1eq;
        float ic2 = _ic2eq;

        for (int i = 0; i < blockSize; i++)
        {
            // 1V/Octave cutoff modulation
            float modOctaves = System.Math.Clamp(cutoffCv[i] * cutoffCvDepth, -8.0f, 8.0f);
            float cutoff = System.Math.Clamp(baseCutoff * MathF.Pow(2.0f, modOctaves), 20.0f, maxCutoff);

            float res = System.Math.Clamp(baseRes + (resCv[i] * 0.1f) * resCvDepth, 0.0f, 0.98f);
            float k = 2.0f - 2.0f * res; // Damping factor (2.0 = flat, ~0.04 = self-oscillating)

            float g = MathF.Tan(piOverSr * cutoff);
            float a1 = 1.0f / (1.0f + g * (g + k));
            float a2 = g * a1;
            float a3 = g * a2;

            float v0 = audioIn[i];
            float v3 = v0 - ic2;
            float v1 = a1 * ic1 + a2 * v3;
            float v2 = ic2 + a2 * ic1 + a3 * v3;

            ic1 = 2.0f * v1 - ic1;
            ic2 = 2.0f * v2 - ic2;

            // Gentle safety clamp to prevent runaway at extreme audio-rate FM + high resonance
            if (!float.IsFinite(ic1) || !float.IsFinite(ic2))
            {
                ic1 = 0.0f;
                ic2 = 0.0f;
            }

            float lp = v2;
            float bp = v1;
            float hp = v0 - k * v1 - v2;

            lpOut[i] = lp;
            bpOut[i] = bp;
            hpOut[i] = hp;
        }

        _ic1eq = ic1;
        _ic2eq = ic2;
    }
}
