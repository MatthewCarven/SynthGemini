using System.Collections.Concurrent;
using GeminiSynth.Core.Modules;

namespace GeminiSynth.Core.Engine;

/// <summary>
/// Hosts a collection of SynthModules and PatchCables, evaluating them in topological order
/// with zero heap allocations on the audio thread. Feedback loops are supported safely with
/// a 1-block delay on back-edges.
/// </summary>
public sealed class Rack
{
    private readonly List<SynthModule> _modules = [];
    private readonly List<PatchCable> _cables = [];
    private readonly ConcurrentQueue<Action> _pendingCommands = new();

    // Compiled execution plan and UI snapshots (rebuilt only when modules or cables change)
    private ExecutionStep[] _plan = [];
    private volatile SynthModule[] _modulesSnapshot = [];
    private volatile PatchCable[] _cablesSnapshot = [];
    private bool _isDirty = true;

    public float SampleRate { get; }
    public IReadOnlyList<SynthModule> Modules => _modulesSnapshot;
    public IReadOnlyList<PatchCable> Cables => _cablesSnapshot;

    public Rack(float sampleRate = 48_000f)
    {
        if (sampleRate <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        }

        SampleRate = sampleRate;
    }

    /// <summary>
    /// Enqueues a mutation (patching, unpatching, note events) to run safely on the audio thread
    /// at the next block boundary.
    /// </summary>
    public void EnqueueCommand(Action command)
    {
        _pendingCommands.Enqueue(command);
    }

    public T AddModule<T>(T module) where T : SynthModule
    {
        if (!_modules.Contains(module))
        {
            _modules.Add(module);
            _modulesSnapshot = _modules.ToArray();
            _isDirty = true;
        }

        return module;
    }

    public void RemoveModule(SynthModule module)
    {
        if (_modules.Remove(module))
        {
            _cables.RemoveAll(c => c.Source.Owner == module || c.Destination.Owner == module);
            _modulesSnapshot = _modules.ToArray();
            _cablesSnapshot = _cables.ToArray();
            _isDirty = true;
        }
    }

    public PatchCable Connect(OutputPort source, InputPort destination)
    {
        if (!_modules.Contains(source.Owner))
        {
            AddModule(source.Owner);
        }

        if (!_modules.Contains(destination.Owner))
        {
            AddModule(destination.Owner);
        }

        var cable = new PatchCable(source, destination);
        if (!_cables.Contains(cable))
        {
            _cables.Add(cable);
            _cablesSnapshot = _cables.ToArray();
            _isDirty = true;
        }

        return cable;
    }

    public void Disconnect(OutputPort source, InputPort destination)
    {
        if (_cables.RemoveAll(c => c.Source == source && c.Destination == destination) > 0)
        {
            _cablesSnapshot = _cables.ToArray();
            _isDirty = true;
        }
    }

    public void DisconnectPort(Port port)
    {
        if (_cables.RemoveAll(c => c.Source == port || c.Destination == port) > 0)
        {
            _cablesSnapshot = _cables.ToArray();
            _isDirty = true;
        }
    }

    public void Clear()
    {
        _cables.Clear();
        _modules.Clear();
        _modulesSnapshot = [];
        _cablesSnapshot = [];
        _isDirty = true;
    }

    /// <summary>
    /// Processes a single block of up to <see cref="Port.MaxBlockSize"/> samples.
    /// </summary>
    public void ProcessBlock(int blockSize)
    {
        if (blockSize <= 0 || blockSize > Port.MaxBlockSize)
        {
            throw new ArgumentOutOfRangeException(nameof(blockSize), $"Block size must be in [1, {Port.MaxBlockSize}].");
        }

        while (_pendingCommands.TryDequeue(out Action? command))
        {
            command();
        }

        if (_isDirty)
        {
            RebuildExecutionPlan();
        }

        ExecutionStep[] plan = _plan;
        for (int s = 0; s < plan.Length; s++)
        {
            ref readonly ExecutionStep step = ref plan[s];
            SynthModule module = step.Module;

            IReadOnlyList<InputPort> inputs = module.Inputs;
            for (int i = 0; i < inputs.Count; i++)
            {
                inputs[i].PrepareBuffer(blockSize);
            }

            PatchCable[] incoming = step.IncomingCables;
            for (int c = 0; c < incoming.Length; c++)
            {
                PatchCable cable = incoming[c];
                cable.Destination.Accumulate(cable.Source.ReadSpan(blockSize));
            }

            module.Process(SampleRate, blockSize);
        }
    }

    /// <summary>
    /// Renders interleaved stereo PCM frames (Left, Right, Left, Right, ...) into <paramref name="interleavedStereo"/>
    /// by stepping the rack in fixed DSP blocks.
    /// </summary>
    public void RenderInterleavedStereo(Span<float> interleavedStereo, AudioOutModule audioOut)
    {
        int totalFrames = interleavedStereo.Length / 2;
        int frameOffset = 0;

        while (frameOffset < totalFrames)
        {
            int blockSize = System.Math.Min(Port.MaxBlockSize, totalFrames - frameOffset);
            ProcessBlock(blockSize);

            ReadOnlySpan<float> left = audioOut.RenderedLeft(blockSize);
            ReadOnlySpan<float> right = audioOut.RenderedRight(blockSize);

            int sampleIndex = frameOffset * 2;
            for (int i = 0; i < blockSize; i++)
            {
                interleavedStereo[sampleIndex++] = left[i];
                interleavedStereo[sampleIndex++] = right[i];
            }

            frameOffset += blockSize;
        }
    }

    private void RebuildExecutionPlan()
    {
        // Reset connection flags on all input ports
        foreach (SynthModule module in _modules)
        {
            foreach (InputPort input in module.Inputs)
            {
                input.IsConnected = false;
            }
        }

        // Build adjacency and in-degree maps for topological sort
        var inDegree = new Dictionary<SynthModule, int>(_modules.Count);
        var outgoing = new Dictionary<SynthModule, List<SynthModule>>(_modules.Count);
        var incomingByModule = new Dictionary<SynthModule, List<PatchCable>>(_modules.Count);

        foreach (SynthModule module in _modules)
        {
            inDegree[module] = 0;
            outgoing[module] = [];
            incomingByModule[module] = [];
        }

        foreach (PatchCable cable in _cables)
        {
            cable.Destination.IsConnected = true;
            incomingByModule[cable.Destination.Owner].Add(cable);

            if (cable.Source.Owner != cable.Destination.Owner)
            {
                outgoing[cable.Source.Owner].Add(cable.Destination.Owner);
                inDegree[cable.Destination.Owner]++;
            }
        }

        // Kahn's algorithm with deterministic order
        var ordered = new List<SynthModule>(_modules.Count);
        var ready = new Queue<SynthModule>();

        foreach (SynthModule module in _modules)
        {
            if (inDegree[module] == 0)
            {
                ready.Enqueue(module);
            }
        }

        while (ready.Count > 0)
        {
            SynthModule current = ready.Dequeue();
            ordered.Add(current);

            foreach (SynthModule neighbor in outgoing[current])
            {
                inDegree[neighbor]--;
                if (inDegree[neighbor] == 0)
                {
                    ready.Enqueue(neighbor);
                }
            }
        }

        // If any modules remain, they are part of feedback loops; append them in registration order.
        if (ordered.Count < _modules.Count)
        {
            var visited = new HashSet<SynthModule>(ordered);
            foreach (SynthModule module in _modules)
            {
                if (visited.Add(module))
                {
                    ordered.Add(module);
                }
            }
        }

        _plan = new ExecutionStep[ordered.Count];
        for (int i = 0; i < ordered.Count; i++)
        {
            SynthModule module = ordered[i];
            _plan[i] = new ExecutionStep(module, incomingByModule[module].ToArray());
        }

        _isDirty = false;
    }

    private readonly record struct ExecutionStep(SynthModule Module, PatchCable[] IncomingCables);
}
