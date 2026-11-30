namespace GeminiSynth.Core.Engine;

/// <summary>
/// Base class for all modular synthesizer units (VCO, VCF, VCA, ADSR, LFO, etc.).
/// </summary>
public abstract class SynthModule
{
    private readonly List<InputPort> _inputs = [];
    private readonly List<OutputPort> _outputs = [];

    public string Name { get; }
    public IReadOnlyList<InputPort> Inputs => _inputs;
    public IReadOnlyList<OutputPort> Outputs => _outputs;

    protected SynthModule(string name)
    {
        Name = name;
    }

    protected InputPort AddInput(string name, float normalledVoltage = 0.0f)
    {
        var port = new InputPort(this, name, normalledVoltage);
        _inputs.Add(port);
        return port;
    }

    protected OutputPort AddOutput(string name)
    {
        var port = new OutputPort(this, name);
        _outputs.Add(port);
        return port;
    }

    /// <summary>
    /// Processes one DSP block. Must not allocate heap memory on the audio thread.
    /// </summary>
    public abstract void Process(float sampleRate, int blockSize);
}
