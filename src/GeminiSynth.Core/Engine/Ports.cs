namespace GeminiSynth.Core.Engine;

/// <summary>
/// A virtual jack on a synth module that carries a block of voltage samples.
/// </summary>
public abstract class Port
{
    public const int MaxBlockSize = 64;

    public string Name { get; }
    public SynthModule Owner { get; }
    internal float[] Buffer { get; } = new float[MaxBlockSize];

    protected Port(SynthModule owner, string name)
    {
        Owner = owner;
        Name = name;
    }

    public ReadOnlySpan<float> ReadSpan(int blockSize) => Buffer.AsSpan(0, blockSize);
    internal Span<float> WriteSpan(int blockSize) => Buffer.AsSpan(0, blockSize);

    /// <summary>
    /// Returns the most recent voltage sample on this port for UI LED metering.
    /// </summary>
    public float PeekVoltage() => Buffer[0];
}

/// <summary>
/// An input jack on a synth module. Supports a normalled (default) voltage when unpatched,
/// and automatically sums voltages when multiple patch cables are connected.
/// </summary>
public sealed class InputPort : Port
{
    /// <summary>
    /// Voltage present on this input when no cables are patched into it.
    /// </summary>
    public float NormalledVoltage { get; set; }

    /// <summary>
    /// True if at least one patch cable is currently connected to this input.
    /// </summary>
    public bool IsConnected { get; internal set; }

    public InputPort(SynthModule owner, string name, float normalledVoltage = 0.0f)
        : base(owner, name)
    {
        NormalledVoltage = normalledVoltage;
    }

    internal void PrepareBuffer(int blockSize)
    {
        Span<float> span = Buffer.AsSpan(0, blockSize);
        if (IsConnected)
        {
            span.Clear();
        }
        else
        {
            span.Fill(NormalledVoltage);
        }
    }

    internal void Accumulate(ReadOnlySpan<float> source)
    {
        Span<float> dest = Buffer.AsSpan(0, source.Length);
        for (int i = 0; i < source.Length; i++)
        {
            dest[i] += source[i];
        }
    }
}

/// <summary>
/// An output jack on a synth module. Can be patched to any number of input jacks (fan-out).
/// </summary>
public sealed class OutputPort : Port
{
    public OutputPort(SynthModule owner, string name)
        : base(owner, name)
    {
    }

    public Span<float> GetBuffer(int blockSize) => Buffer.AsSpan(0, blockSize);
}

/// <summary>
/// A virtual patch cable connecting an OutputPort to an InputPort.
/// </summary>
public sealed record PatchCable(OutputPort Source, InputPort Destination);
