import wave, struct, os, math, glob

root = "Assets/_Project/Resources/Audio/Machines/WindTurbine"
for path in sorted(glob.glob(os.path.join(root, "*.wav"))):
    with wave.open(path, "rb") as w:
        n = w.getnframes()
        sr = w.getframerate()
        ch = w.getnchannels()
        data = w.readframes(n)
    samples = struct.unpack("<%dh" % (len(data) // 2), data)
    peak = max(abs(s) for s in samples) / 32767.0
    rms = math.sqrt(sum((s / 32767.0) ** 2 for s in samples) / len(samples))
    seam = abs(samples[0] - samples[-1]) / 32767.0
    mean = sum(samples) / len(samples) / 32767.0
    max_step = max(abs(samples[i + 1] - samples[i]) for i in range(len(samples) - 1)) / 32767.0
    print(f"{os.path.basename(path):38s} {n / sr:6.2f}s ch={ch} peak={peak:.3f} rms={rms:.3f} "
          f"mean={mean:+.4f} seam={seam:.4f} step={max_step:.4f} "
          f"head={[round(s/32767,3) for s in samples[:3]]} tail={[round(s/32767,3) for s in samples[-3:]]}")
