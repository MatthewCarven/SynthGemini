# SynthGemini

A modular, control-voltage (CV) software synthesizer written in **C# (.NET 11)** using authentic **Eurorack voltage conventions**, a zero-allocation block-based DSP engine, low-latency **NAudio WASAPI** audio output, and an interactive **Dear ImGui** modular rack UI.
<img width="1850" height="892" alt="image" src="https://github.com/user-attachments/assets/c0638de8-0884-4d67-a08e-32fc519351e4" />
<img width="1115" height="628" alt="image" src="https://github.com/user-attachments/assets/97a5f1af-5f74-4f26-b0f9-8a279f8e23c5" />
Gui Binary https://drive.google.com/file/d/1dgN5z3ivjCW0YSWKS7eSfkcunl54z69C/view?usp=sharing
---

## Features

- **Authentic Virtual Voltage Standard (Eurorack)**
  - **Pitch CV:** `1 V / Octave` ($0\text{V} = \text{C4} \approx 261.63\text{ Hz}$)
  - **Audio:** `±5 V` nominal (`tanh` soft-clipped to `±1.0` PCM at `AudioOut`)
  - **Envelopes / Unipolar CV:** `0 V` to `+10 V`
  - **LFO / Bipolar CV:** `±5 V`
  - **Gates / Triggers:** `0 V` (Low) / `+5 V` (High)
  - Audio and CV share the exact same `float` signal buffers—any output can be patched into any input (including audio-rate FM and feedback loops).
- **Zero-Allocation DSP Graph (`GeminiSynth.Core`)**
  - Fixed `64`-sample block processing with `Span<float>` buffers.
  - Topological module evaluation with automatic multi-cable input summing, fan-out, and safe 1-block-delayed feedback loops.
- **Included Modules**
  - **VCO** — Sine, Triangle, PolyBLEP anti-aliased Saw & Pulse; `V/Oct`, Exponential & Linear `FM`, and `PWM` CV inputs.
  - **VCF** — Cytomic Zero-Delay Feedback (ZDF) State Variable Filter (`LP`, `BP`, `HP`) with `1V/Oct` Cutoff CV and Resonance CV.
  - **ADSR** — Gate-triggered `0–10 V` envelope generator.
  - **VCA** — Linear voltage-controlled amplifier with bias and CV depth.
  - **LFO** — Low-frequency Sine, Triangle, Saw, and Square modulation oscillator.
  - **Mixer** — 4-channel summing mixer for audio or CV signals.
  - **KeyboardCV** — Monophonic `1V/Oct` + `+5V` Gate controller with analog portamento glide.
  - **Oscilloscope** — Lock-free ring buffer with rising-edge zero-crossing trigger stabilization.
  - **AudioOut** — Stereo output stage with mono-to-stereo normalling and `tanh` soft saturation.
- **Interactive Desktop Modular Rack (`GeminiSynth.Desktop`)**
  - Built with `Silk.NET` (OpenGL + Input) and `ImGui.NET`.
  - Drag-and-drop curved Bézier patch cables, live voltage-reactive jack LEDs, rotary knobs (drag or mouse-wheel), CRT oscilloscope, live module spawning, and a clickable 2-octave piano + true `KeyDown`/`KeyUp` PC keyboard playing.
- **Low-Latency Audio**
  - Powered by `NAudio` (`WasapiPlayer`), automatically matching your Windows audio device's native mix sample rate.

---

## Project Structure

```text
├── GeminiSynth.slnx
├── src/
│   ├── GeminiSynth.Core/       # Cross-platform DSP engine, voltage math, modules & factory patches
│   ├── GeminiSynth.Desktop/    # Silk.NET + Dear ImGui visual modular rack & WASAPI host
│   └── GeminiSynth.Console/    # Lightweight terminal keyboard player & WASAPI host
└── tests/
    └── GeminiSynth.Tests/      # xUnit tests for 1V/oct math, DSP stability, and patch routing
```

---

## Getting Started

### Prerequisites
- [.NET 11 SDK](https://dotnet.microsoft.com/) (Windows for WASAPI audio output)

### Run the Visual Modular Rack (ImGui)
```powershell
dotnet run --project src/GeminiSynth.Desktop
```

### Run the Console Player
```powershell
dotnet run --project src/GeminiSynth.Console
```

### Run Unit Tests
```powershell
dotnet test
```

---

## Desktop Controls

| Action | Control |
| :--- | :--- |
| **Play Notes** | Click the on-screen piano or press `A W S E D F T G Y H U J K` |
| **Octave Down / Up** | `Z` / `X` (or `Oct -` / `Oct +` buttons) |
| **Switch Factory Patch** | `1`, `2`, `3` (or toolbar buttons) |
| **Patch a Cable** | Left-drag from any **OUT** jack to any **IN** jack (or vice versa) |
| **Unplug a Jack** | Right-click any jack |
| **Turn Knobs** | Drag vertically **or** hover and scroll the mouse wheel (`Shift` for fine tune, double-click to reset) |
| **Spawn Modules** | Click **+ Add Module** in the top toolbar |

---

## Patching in Code

```csharp
using GeminiSynth.Core.Engine;
using GeminiSynth.Core.Modules;

var rack = new Rack(sampleRate: 44_100f);
var key  = rack.AddModule(new KeyboardCvModule());
var vco  = rack.AddModule(new VcoModule());
var vcf  = rack.AddModule(new VcfModule { CutoffHz = 900f, Resonance = 0.5f });
var adsr = rack.AddModule(new AdsrModule());
var vca  = rack.AddModule(new VcaModule());
var outp = rack.AddModule(new AudioOutModule());

rack.Connect(key.PitchCv,  vco.PitchCv);
rack.Connect(key.Gate,     adsr.Gate);
rack.Connect(vco.Saw,      vcf.AudioIn);
rack.Connect(vcf.LowPass,  vca.AudioIn);
rack.Connect(adsr.Envelope, vca.CvIn);
rack.Connect(vca.AudioOut, outp.Left);
```
