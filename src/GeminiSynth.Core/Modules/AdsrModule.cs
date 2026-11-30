using GeminiSynth.Core.Engine;
using GeminiSynth.Core.Math;

namespace GeminiSynth.Core.Modules;

/// <summary>
/// Attack-Decay-Sustain-Release (ADSR) envelope generator.
/// Triggered by a Gate CV (+5V high / 0V low) and outputs 0V to +10V.
/// </summary>
public sealed class AdsrModule : SynthModule
{
    private enum Stage { Idle, Attack, Decay, Sustain, Release }

    private Stage _stage = Stage.Idle;
    private float _level; // Normalized [0, 1]
    private bool _gateHigh;

    private volatile float _attackSeconds = 0.01f;
    private volatile float _decaySeconds = 0.2f;
    private volatile float _sustainLevel = 0.7f;
    private volatile float _releaseSeconds = 0.3f;

    public InputPort Gate { get; }
    public OutputPort Envelope { get; }

    public float AttackSeconds
    {
        get => _attackSeconds;
        set => _attackSeconds = System.Math.Clamp(value, 0.001f, 10.0f);
    }

    public float DecaySeconds
    {
        get => _decaySeconds;
        set => _decaySeconds = System.Math.Clamp(value, 0.001f, 10.0f);
    }

    public float SustainLevel
    {
        get => _sustainLevel;
        set => _sustainLevel = System.Math.Clamp(value, 0.0f, 1.0f);
    }

    public float ReleaseSeconds
    {
        get => _releaseSeconds;
        set => _releaseSeconds = System.Math.Clamp(value, 0.001f, 15.0f);
    }

    public AdsrModule(string name = "ADSR") : base(name)
    {
        Gate = AddInput("Gate", normalledVoltage: 0.0f);
        Envelope = AddOutput("Env");
    }

    public override void Process(float sampleRate, int blockSize)
    {
        ReadOnlySpan<float> gateIn = Gate.ReadSpan(blockSize);
        Span<float> envOut = Envelope.GetBuffer(blockSize);

        float attackRate = 1.0f / (_attackSeconds * sampleRate);
        float decayRate = 1.0f / (_decaySeconds * sampleRate);
        float sustain = _sustainLevel;
        float releaseRate = 1.0f / (_releaseSeconds * sampleRate);

        for (int i = 0; i < blockSize; i++)
        {
            float g = gateIn[i];

            if (!_gateHigh && g >= VoltageMath.GateThresholdHigh)
            {
                _gateHigh = true;
                _stage = Stage.Attack;
            }
            else if (_gateHigh && g <= VoltageMath.GateThresholdLow)
            {
                _gateHigh = false;
                if (_stage != Stage.Idle)
                {
                    _stage = Stage.Release;
                }
            }

            switch (_stage)
            {
                case Stage.Idle:
                    _level = 0.0f;
                    break;

                case Stage.Attack:
                    _level += attackRate;
                    if (_level >= 1.0f)
                    {
                        _level = 1.0f;
                        _stage = Stage.Decay;
                    }
                    break;

                case Stage.Decay:
                    _level -= (1.0f - sustain) * decayRate;
                    if (_level <= sustain)
                    {
                        _level = sustain;
                        _stage = Stage.Sustain;
                    }
                    break;

                case Stage.Sustain:
                    _level = sustain;
                    break;

                case Stage.Release:
                    _level -= MathF.Max(sustain, 0.1f) * releaseRate;
                    if (_level <= 0.0f)
                    {
                        _level = 0.0f;
                        _stage = Stage.Idle;
                    }
                    break;
            }

            envOut[i] = _level * VoltageMath.EnvelopeMaxVolts;
        }
    }
}
