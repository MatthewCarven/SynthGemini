using GeminiSynth.Core.Engine;
using GeminiSynth.Core.Modules;
using NAudio.Wave;

namespace GeminiSynth.Console;

/// <summary>
/// Bridges a GeminiSynth Rack to NAudio's modern low-latency WasapiPlayer.
/// Automatically matches the Windows audio device's native mix sample rate
/// so low-latency WASAPI runs without resampling.
/// </summary>
public sealed class WasapiSynthHost : IDisposable
{
    private readonly WasapiPlayer _player;
    private RackSampleProvider? _provider;

    public int SampleRate { get; }
    public bool LowLatencyActive => _player.LowLatencyActive;

    public WasapiSynthHost(int latencyMs = 20)
    {
        _player = new WasapiPlayerBuilder()
            .WithSharedMode()
            .WithEventSync()
            .WithLatency(latencyMs)
            .WithLowLatency(required: false)
            .Build();

        SampleRate = _player.DeviceMixFormat.SampleRate;
    }

    public void Initialize(Rack initialRack, AudioOutModule initialOutput)
    {
        _provider = new RackSampleProvider(initialRack, initialOutput, SampleRate);
        _player.Init(_provider);
    }

    public void Start() => _player.Play();

    public void Stop() => _player.Stop();

    public void SwapPatch(Rack rack, AudioOutModule output)
    {
        _provider?.SwapPatch(rack, output);
    }

    public void Dispose()
    {
        _player.Stop();
        _player.Dispose();
    }

    private sealed class RackSampleProvider : ISampleProvider
    {
        private volatile PatchState _state;

        public WaveFormat WaveFormat { get; }

        public RackSampleProvider(Rack rack, AudioOutModule output, int sampleRate)
        {
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels: 2);
            _state = new PatchState(rack, output);
        }

        public void SwapPatch(Rack rack, AudioOutModule output)
        {
            _state = new PatchState(rack, output);
        }

        public int Read(Span<float> buffer)
        {
            PatchState current = _state;
            current.Rack.RenderInterleavedStereo(buffer, current.Output);
            return buffer.Length;
        }

        public int Read(float[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        private sealed record PatchState(Rack Rack, AudioOutModule Output);
    }
}
