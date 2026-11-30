namespace GeminiSynth.Core.Math;

/// <summary>
/// Eurorack virtual voltage constants and DSP math utilities.
/// Conventions:
///   - Pitch CV: 1V/Octave where 0.0V = C4 (261.6256 Hz, MIDI note 60)
///   - Audio: ±5.0V nominal (10Vpp)
///   - Envelopes / Unipolar CV: 0.0V to +10.0V
///   - LFO / Bipolar CV: ±5.0V
///   - Gates / Triggers: 0.0V (low) / +5.0V (high), threshold ~1.0V
/// </summary>
public static class VoltageMath
{
    public const float C4FrequencyHz = 261.6255653f;
    public const float AudioPeakVolts = 5.0f;
    public const float EnvelopeMaxVolts = 10.0f;
    public const float GateHighVolts = 5.0f;
    public const float GateThresholdHigh = 1.0f;
    public const float GateThresholdLow = 0.5f;

    /// <summary>
    /// Converts a 1V/Octave pitch CV into frequency in Hz (0V = C4).
    /// </summary>
    public static float VoltsToHz(float volts)
    {
        float clamped = System.Math.Clamp(volts, -10.0f, 10.0f);
        return C4FrequencyHz * MathF.Pow(2.0f, clamped);
    }

    /// <summary>
    /// Converts a frequency in Hz into a 1V/Octave pitch CV (C4 = 0V).
    /// </summary>
    public static float HzToVolts(float hz)
    {
        float safeHz = MathF.Max(hz, 0.01f);
        return MathF.Log2(safeHz / C4FrequencyHz);
    }

    /// <summary>
    /// Converts a MIDI note number (60 = C4) into 1V/Octave CV.
    /// </summary>
    public static float MidiNoteToVolts(int midiNote)
    {
        return (midiNote - 60) / 12.0f;
    }

    /// <summary>
    /// Converts a semitone offset into Volts (1/12 V per semitone).
    /// </summary>
    public static float SemitonesToVolts(float semitones)
    {
        return semitones / 12.0f;
    }

    /// <summary>
    /// Polynomial Band-Limited Step (PolyBLEP) residual to suppress aliasing
    /// on discontinuities in sawtooth and pulse oscillators.
    /// </summary>
    /// <param name="phase">Normalized phase in [0, 1).</param>
    /// <param name="phaseIncrement">Phase increment per sample (frequency / sampleRate).</param>
    public static float PolyBlep(float phase, float phaseIncrement)
    {
        if (phaseIncrement <= 0.0f)
        {
            return 0.0f;
        }

        if (phase < phaseIncrement)
        {
            float t = phase / phaseIncrement;
            return t + t - t * t - 1.0f;
        }

        if (phase > 1.0f - phaseIncrement)
        {
            float t = (phase - 1.0f) / phaseIncrement;
            return t * t + t + t + 1.0f;
        }

        return 0.0f;
    }

    /// <summary>
    /// Smooth analog-style saturation using tanh.
    /// </summary>
    public static float SoftClip(float sample)
    {
        return MathF.Tanh(sample);
    }
}
