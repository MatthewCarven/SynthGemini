using GeminiSynth.Core.Engine;
using GeminiSynth.Core.Math;
using GeminiSynth.Core.Modules;
using GeminiSynth.Core.Patches;

namespace GeminiSynth.Tests;

public class SynthEngineTests
{
    [Fact]
    public void VoltageMath_OneVoltPerOctave_IsAccurate()
    {
        Assert.InRange(VoltageMath.VoltsToHz(0.0f), 261.62f, 261.63f);   // C4
        Assert.InRange(VoltageMath.VoltsToHz(1.0f), 523.24f, 523.26f);   // C5
        Assert.InRange(VoltageMath.VoltsToHz(-1.0f), 130.80f, 130.82f);  // C3
        Assert.Equal(0.0f, VoltageMath.MidiNoteToVolts(60), precision: 5);
        Assert.Equal(1.0f, VoltageMath.MidiNoteToVolts(72), precision: 5);
        Assert.InRange(VoltageMath.VoltsToHz(VoltageMath.MidiNoteToVolts(69)), 439.99f, 440.01f); // A4 = 440 Hz
    }

    [Fact]
    public void VcoModule_ProducesNominalFiveVoltPeakAudio_WithNoNaNs()
    {
        var rack = new Rack(48_000f);
        var vco = rack.AddModule(new VcoModule());

        float maxSine = 0f;
        float maxSaw = 0f;
        float maxPulse = 0f;

        for (int b = 0; b < 20; b++)
        {
            rack.ProcessBlock(64);
            foreach (float s in vco.Sine.ReadSpan(64))
            {
                Assert.True(float.IsFinite(s));
                maxSine = MathF.Max(maxSine, MathF.Abs(s));
            }
            foreach (float s in vco.Saw.ReadSpan(64))
            {
                Assert.True(float.IsFinite(s));
                maxSaw = MathF.Max(maxSaw, MathF.Abs(s));
            }
            foreach (float s in vco.Pulse.ReadSpan(64))
            {
                Assert.True(float.IsFinite(s));
                maxPulse = MathF.Max(maxPulse, MathF.Abs(s));
            }
        }

        Assert.InRange(maxSine, 4.9f, 5.05f);
        Assert.InRange(maxSaw, 4.5f, 5.1f);
        Assert.InRange(maxPulse, 4.5f, 5.2f);
    }

    [Fact]
    public void Rack_SumsMultipleCablesIntoSingleInput()
    {
        var rack = new Rack(48_000f);
        var src1 = rack.AddModule(new ConstantVoltageModule("Src1", 2.0f));
        var src2 = rack.AddModule(new ConstantVoltageModule("Src2", 3.5f));
        var vca = rack.AddModule(new VcaModule("VCA") { Bias = 1.0f, CvDepth = 0.0f });

        rack.Connect(src1.Out, vca.AudioIn);
        rack.Connect(src2.Out, vca.AudioIn);

        rack.ProcessBlock(64);
        ReadOnlySpan<float> result = vca.AudioOut.ReadSpan(64);
        Assert.Equal(5.5f, result[0], precision: 4);
    }

    [Fact]
    public void Rack_HandlesFeedbackLoopsWithoutCrashing()
    {
        var rack = new Rack(48_000f);
        var vco1 = rack.AddModule(new VcoModule("VCO1") { FmDepth = 0.5f });
        var vco2 = rack.AddModule(new VcoModule("VCO2") { FmDepth = 0.5f });

        // Mutual FM feedback cycle
        rack.Connect(vco1.Sine, vco2.FmCv);
        rack.Connect(vco2.Sine, vco1.FmCv);

        for (int i = 0; i < 10; i++)
        {
            rack.ProcessBlock(64);
        }

        foreach (float s in vco1.Sine.ReadSpan(64))
        {
            Assert.True(float.IsFinite(s));
        }
    }

    [Fact]
    public void AdsrModule_RisesToTenVoltsOnGateAndDecaysToZeroOnRelease()
    {
        var rack = new Rack(48_000f);
        var key = rack.AddModule(new KeyboardCvModule());
        var adsr = rack.AddModule(new AdsrModule
        {
            AttackSeconds = 0.005f,
            DecaySeconds = 0.01f,
            SustainLevel = 0.5f,
            ReleaseSeconds = 0.01f
        });

        rack.Connect(key.Gate, adsr.Gate);

        key.NoteOn(60);
        float peak = 0f;
        for (int i = 0; i < 30; i++)
        {
            rack.ProcessBlock(64);
            foreach (float v in adsr.Envelope.ReadSpan(64))
            {
                peak = MathF.Max(peak, v);
            }
        }

        Assert.InRange(peak, 9.8f, 10.01f);
        // After attack + decay, should settle near 5.0V sustain
        Assert.InRange(adsr.Envelope.ReadSpan(64)[63], 4.8f, 5.2f);

        key.NoteOff();
        for (int i = 0; i < 30; i++)
        {
            rack.ProcessBlock(64);
        }

        Assert.Equal(0.0f, adsr.Envelope.ReadSpan(64)[63], precision: 4);
    }

    [Fact]
    public void VcfModule_RemainsStableAtHighResonance()
    {
        var rack = new Rack(48_000f);
        var vco = rack.AddModule(new VcoModule());
        var vcf = rack.AddModule(new VcfModule { CutoffHz = 800f, Resonance = 0.96f });

        rack.Connect(vco.Saw, vcf.AudioIn);

        for (int i = 0; i < 100; i++)
        {
            rack.ProcessBlock(64);
            foreach (float s in vcf.LowPass.ReadSpan(64))
            {
                Assert.True(float.IsFinite(s));
            }
        }
    }

    [Fact]
    public void FactoryPatches_RenderValidStereoAudioWhenNotePlayed()
    {
        SynthPatch[] patches =
        [
            FactoryPatches.CreateClassicSubtractive(48_000f),
            FactoryPatches.CreateFmBell(48_000f),
            FactoryPatches.CreateWobbleBass(48_000f)
        ];

        float[] stereoBuffer = new float[2048];

        foreach (SynthPatch patch in patches)
        {
            patch.Keyboard.NoteOn(60);
            patch.Rack.RenderInterleavedStereo(stereoBuffer, patch.Output);

            float maxAbs = 0f;
            foreach (float sample in stereoBuffer)
            {
                Assert.True(float.IsFinite(sample));
                Assert.InRange(sample, -1.0f, 1.0f);
                maxAbs = MathF.Max(maxAbs, MathF.Abs(sample));
            }

            Assert.True(maxAbs > 0.05f, $"Patch '{patch.Name}' produced silence.");
        }
    }

    private sealed class ConstantVoltageModule : SynthModule
    {
        private readonly float _voltage;
        public OutputPort Out { get; }

        public ConstantVoltageModule(string name, float voltage) : base(name)
        {
            _voltage = voltage;
            Out = AddOutput("Out");
        }

        public override void Process(float sampleRate, int blockSize)
        {
            Out.GetBuffer(blockSize).Fill(_voltage);
        }
    }
}
