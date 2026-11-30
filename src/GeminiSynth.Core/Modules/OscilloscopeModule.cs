using GeminiSynth.Core.Engine;

namespace GeminiSynth.Core.Modules;

/// <summary>
/// Real-time Eurorack Oscilloscope module.
/// Captures incoming audio or CV voltage into a lock-free ring buffer and provides
/// rising-edge zero-crossing triggered snapshots for steady UI plotting.
/// </summary>
public sealed class OscilloscopeModule : SynthModule
{
    private const int BufferLength = 4096;
    private readonly float[] _ringBuffer = new float[BufferLength];
    private volatile int _writeIndex;

    public InputPort SignalIn { get; }

    public OscilloscopeModule(string name = "Scope") : base(name)
    {
        SignalIn = AddInput("In", normalledVoltage: 0.0f);
    }

    public override void Process(float sampleRate, int blockSize)
    {
        ReadOnlySpan<float> input = SignalIn.ReadSpan(blockSize);
        int write = _writeIndex;

        for (int i = 0; i < blockSize; i++)
        {
            _ringBuffer[write] = input[i];
            write = (write + 1) & (BufferLength - 1);
        }

        _writeIndex = write;
    }

    /// <summary>
    /// Copies a trigger-stabilized waveform snapshot into <paramref name="destination"/>.
    /// Safe to call from the UI thread.
    /// </summary>
    public void CopyTriggeredWaveform(Span<float> destination)
    {
        int count = System.Math.Min(destination.Length, BufferLength / 2);
        int head = _writeIndex;

        // Search backwards in the recent half of the ring buffer for a rising zero-crossing
        int searchSpan = BufferLength - count - 2;
        int startIndex = (head - count + BufferLength) & (BufferLength - 1);

        for (int offset = count; offset < count + searchSpan; offset++)
        {
            int idxCurr = (head - offset + BufferLength) & (BufferLength - 1);
            int idxPrev = (idxCurr - 1 + BufferLength) & (BufferLength - 1);

            if (_ringBuffer[idxPrev] <= 0.0f && _ringBuffer[idxCurr] > 0.0f)
            {
                startIndex = idxCurr;
                break;
            }
        }

        for (int i = 0; i < count; i++)
        {
            destination[i] = _ringBuffer[(startIndex + i) & (BufferLength - 1)];
        }
    }
}
