using GeminiSynth.Core.Engine;
using GeminiSynth.Core.Modules;

namespace GeminiSynth.Core.Patches;

/// <summary>
/// A complete wired modular synthesizer patch with handles to key live controls.
/// </summary>
public sealed class SynthPatch
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required Rack Rack { get; init; }
    public required KeyboardCvModule Keyboard { get; init; }
    public required AudioOutModule Output { get; init; }
    public required VcoModule MainVco { get; init; }
    public VcfModule? Filter { get; init; }
    public LfoModule? Lfo { get; init; }
    public AdsrModule? AmpEnvelope { get; init; }
    public OscilloscopeModule? Scope { get; init; }
}

public static class FactoryPatches
{
    /// <summary>
    /// Dual-oscillator analog subtractive synth:
    /// KeyCV -> VCO1 (Saw) + VCO2 (Detuned Pulse, -1 oct) -> Mixer -> ZDF VCF -> VCA -> Out
    /// ADSR1 -> VCA, ADSR2 -> VCF Cutoff, LFO -> PWM
    /// </summary>
    public static SynthPatch CreateClassicSubtractive(float sampleRate = 48_000f)
    {
        var rack = new Rack(sampleRate);
        var key = rack.AddModule(new KeyboardCvModule("Keyboard") { GlideSeconds = 0.015f });
        var vco1 = rack.AddModule(new VcoModule("VCO1"));
        var vco2 = rack.AddModule(new VcoModule("VCO2") { CoarseOctave = -1.0f, FineTuneSemitones = 0.12f, PwmDepth = 0.6f });
        var lfo = rack.AddModule(new LfoModule("LFO") { FrequencyHz = 1.8f, Depth = 0.8f });
        var mixer = rack.AddModule(new MixerModule("Mixer") { Gain1 = 0.6f, Gain2 = 0.45f });
        var vcf = rack.AddModule(new VcfModule("VCF") { CutoffHz = 650f, CutoffCvDepth = 0.35f, Resonance = 0.45f });
        var ampEnv = rack.AddModule(new AdsrModule("AmpADSR") { AttackSeconds = 0.01f, DecaySeconds = 0.25f, SustainLevel = 0.7f, ReleaseSeconds = 0.35f });
        var filterEnv = rack.AddModule(new AdsrModule("FilterADSR") { AttackSeconds = 0.015f, DecaySeconds = 0.35f, SustainLevel = 0.25f, ReleaseSeconds = 0.3f });
        var vca = rack.AddModule(new VcaModule("VCA"));
        var scope = rack.AddModule(new OscilloscopeModule("Scope"));
        var audioOut = rack.AddModule(new AudioOutModule("Out") { MasterGain = 0.7f });

        // Pitch & Gate routing
        rack.Connect(key.PitchCv, vco1.PitchCv);
        rack.Connect(key.PitchCv, vco2.PitchCv);
        rack.Connect(key.PitchCv, vcf.CutoffCv); // Keyboard tracking on filter!
        rack.Connect(key.Gate, ampEnv.Gate);
        rack.Connect(key.Gate, filterEnv.Gate);

        // Modulation routing
        rack.Connect(lfo.Sine, vco2.PwmCv);
        rack.Connect(filterEnv.Envelope, vcf.CutoffCv);

        // Audio signal path
        rack.Connect(vco1.Saw, mixer.In1);
        rack.Connect(vco2.Pulse, mixer.In2);
        rack.Connect(mixer.Out, vcf.AudioIn);
        rack.Connect(vcf.LowPass, vca.AudioIn);
        rack.Connect(ampEnv.Envelope, vca.CvIn);
        rack.Connect(vca.AudioOut, scope.SignalIn);
        rack.Connect(vca.AudioOut, audioOut.Left);

        return new SynthPatch
        {
            Name = "Classic Subtractive Lead",
            Description = "Dual VCO (Saw + Sub Pulse w/ LFO PWM) -> Resonant ZDF Filter -> VCA",
            Rack = rack,
            Keyboard = key,
            Output = audioOut,
            MainVco = vco1,
            Filter = vcf,
            Lfo = lfo,
            AmpEnvelope = ampEnv,
            Scope = scope
        };
    }

    /// <summary>
    /// 2-Operator Linear FM Bell:
    /// ModVCO (Sine, +19 semitones) -> ModVCA (shaped by ModADSR) -> CarrierVCO FM -> VCA -> Out
    /// </summary>
    public static SynthPatch CreateFmBell(float sampleRate = 48_000f)
    {
        var rack = new Rack(sampleRate);
        var key = rack.AddModule(new KeyboardCvModule("Keyboard"));
        var modVco = rack.AddModule(new VcoModule("ModVCO") { CoarseOctave = 1.0f, FineTuneSemitones = 7.0f });
        var modEnv = rack.AddModule(new AdsrModule("ModADSR") { AttackSeconds = 0.002f, DecaySeconds = 0.6f, SustainLevel = 0.08f, ReleaseSeconds = 0.5f });
        var modVca = rack.AddModule(new VcaModule("ModVCA"));

        var carrier = rack.AddModule(new VcoModule("CarrierVCO") { FmMode = FmMode.Linear, FmDepth = 1.15f });
        var ampEnv = rack.AddModule(new AdsrModule("AmpADSR") { AttackSeconds = 0.004f, DecaySeconds = 1.4f, SustainLevel = 0.15f, ReleaseSeconds = 1.2f });
        var vcf = rack.AddModule(new VcfModule("VCF") { CutoffHz = 6000f, Resonance = 0.15f });
        var vca = rack.AddModule(new VcaModule("VCA"));
        var lfo = rack.AddModule(new LfoModule("LFO") { FrequencyHz = 4.5f, Depth = 0.15f });
        var scope = rack.AddModule(new OscilloscopeModule("Scope"));
        var audioOut = rack.AddModule(new AudioOutModule("Out") { MasterGain = 0.7f });

        rack.Connect(key.PitchCv, modVco.PitchCv);
        rack.Connect(key.PitchCv, carrier.PitchCv);
        rack.Connect(key.Gate, modEnv.Gate);
        rack.Connect(key.Gate, ampEnv.Gate);

        // Modulator routed through its own VCA so FM index decays naturally over time
        rack.Connect(modVco.Sine, modVca.AudioIn);
        rack.Connect(modEnv.Envelope, modVca.CvIn);
        rack.Connect(modVca.AudioOut, carrier.FmCv);

        // Carrier -> gentle tone filter -> Amp VCA -> Out
        rack.Connect(carrier.Sine, vcf.AudioIn);
        rack.Connect(vcf.LowPass, vca.AudioIn);
        rack.Connect(ampEnv.Envelope, vca.CvIn);
        rack.Connect(vca.AudioOut, scope.SignalIn);
        rack.Connect(vca.AudioOut, audioOut.Left);

        return new SynthPatch
        {
            Name = "Linear FM Glass Bell",
            Description = "2-Op Linear FM with decaying modulation index VCA",
            Rack = rack,
            Keyboard = key,
            Output = audioOut,
            MainVco = carrier,
            Filter = vcf,
            Lfo = lfo,
            AmpEnvelope = ampEnv,
            Scope = scope
        };
    }

    /// <summary>
    /// Resonant LFO Wobble Bass:
    /// VCO (Saw, -1 oct, portamento) -> High-Resonance VCF modulated by LFO + ADSR -> VCA -> Out
    /// </summary>
    public static SynthPatch CreateWobbleBass(float sampleRate = 48_000f)
    {
        var rack = new Rack(sampleRate);
        var key = rack.AddModule(new KeyboardCvModule("Keyboard") { GlideSeconds = 0.06f });
        var vco = rack.AddModule(new VcoModule("VCO") { CoarseOctave = -1.0f });
        var lfo = rack.AddModule(new LfoModule("LFO") { FrequencyHz = 3.5f, Depth = 0.55f });
        var vcf = rack.AddModule(new VcfModule("VCF") { CutoffHz = 420f, CutoffCvDepth = 0.55f, Resonance = 0.72f });
        var ampEnv = rack.AddModule(new AdsrModule("AmpADSR") { AttackSeconds = 0.008f, DecaySeconds = 0.2f, SustainLevel = 0.85f, ReleaseSeconds = 0.25f });
        var vca = rack.AddModule(new VcaModule("VCA"));
        var scope = rack.AddModule(new OscilloscopeModule("Scope"));
        var audioOut = rack.AddModule(new AudioOutModule("Out") { MasterGain = 0.7f });

        rack.Connect(key.PitchCv, vco.PitchCv);
        rack.Connect(key.Gate, ampEnv.Gate);
        rack.Connect(lfo.Triangle, vcf.CutoffCv);
        rack.Connect(vco.Saw, vcf.AudioIn);
        rack.Connect(vcf.LowPass, vca.AudioIn);
        rack.Connect(ampEnv.Envelope, vca.CvIn);
        rack.Connect(vca.AudioOut, scope.SignalIn);
        rack.Connect(vca.AudioOut, audioOut.Left);

        return new SynthPatch
        {
            Name = "Resonant LFO Wobble Bass",
            Description = "Sub-octave Saw w/ glide -> High-Q ZDF VCF swept by LFO",
            Rack = rack,
            Keyboard = key,
            Output = audioOut,
            MainVco = vco,
            Filter = vcf,
            Lfo = lfo,
            AmpEnvelope = ampEnv,
            Scope = scope
        };
    }
}
