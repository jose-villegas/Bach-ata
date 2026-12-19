"""Synthesizes the shield's two sound effects in the style of the game's others: square waves and
stepped noise, falling in pitch, 44.1 kHz mono 16-bit.

    python Tools/audio/shield_sounds.py Assets/Art/Audio

ShieldHit.wav: a hit the shield takes. Muffled, as it does no damage: a soft low thump under a
low-passed tick, no bright edge.
ShieldBreak.wav: the shield running dry. The power-up's notes falling instead of rising, stuttering
like the shield's glitch, over a crackle of stepped noise and a low sweep that sinks away.
"""
import sys
import wave
from pathlib import Path

import numpy as np

RATE = 44100


def time(seconds):
    return np.arange(int(RATE * seconds)) / RATE


def square(frequency, t):
    """A square wave whose frequency may change over time (an array), phase kept continuous."""
    phase = np.cumsum(np.broadcast_to(frequency, t.shape)) / RATE
    return np.where(np.mod(phase, 1.0) < 0.5, 1.0, -1.0)


def stepped_noise(t, rate, seed):
    """Noise held for 1/rate of a second at a time: the 8-bit crackle."""
    random = np.random.default_rng(seed)
    steps = np.floor(t * rate).astype(int)
    return random.uniform(-1.0, 1.0, steps.max() + 1)[steps]


def low_pass(signal, cutoff):
    alpha = 1.0 - np.exp(-2.0 * np.pi * cutoff / RATE)
    out = np.empty_like(signal)
    level = 0.0
    for i, sample in enumerate(signal):
        level += alpha * (sample - level)
        out[i] = level
    return out


def fade(t, seconds):
    """A short fade at both ends, so no clip clicks."""
    edge = np.minimum(1.0, np.minimum(t, t[-1] - t) / seconds)
    return np.clip(edge, 0.0, 1.0)


def shield_hit():
    t = time(0.13)
    thump = square(np.linspace(170.0, 95.0, t.size), t) * np.exp(-t / 0.035)
    tick = stepped_noise(t, 6000.0, 1) * np.exp(-t / 0.012)
    sound = low_pass(low_pass(0.8 * thump + 0.5 * tick, 700.0), 900.0)
    return 0.5 * sound / np.max(np.abs(sound)) * fade(t, 0.002)


def shield_break():
    t = time(0.62)
    notes = [1050.0, 793.0, 664.0, 514.0, 396.0, 297.0]
    tone = np.zeros_like(t)
    for i, frequency in enumerate(notes):
        start = 0.03 + i * 0.062
        local = t - start
        # Each note stutters off for a moment partway through, like a slice of the outline jumping.
        on = (local >= 0.0) & (local < 0.052) & ~((local > 0.026) & (local < 0.034))
        tone += np.where(on, square(frequency, t) * np.exp(-np.maximum(local, 0.0) / 0.05), 0.0)
    crackle = stepped_noise(t, 3500.0, 7) * np.exp(-t / 0.09)
    sweep = square(np.geomspace(220.0, 45.0, t.size), t) * np.exp(-t / 0.22)
    sound = 0.42 * tone + 0.55 * crackle + 0.45 * low_pass(sweep, 1200.0)
    return 0.72 * sound / np.max(np.abs(sound)) * fade(t, 0.004)


def write(path, samples):
    with wave.open(str(path), "wb") as out:
        out.setnchannels(1)
        out.setsampwidth(2)
        out.setframerate(RATE)
        out.writeframes((np.clip(samples, -1.0, 1.0) * 32767).astype("<i2").tobytes())


def main():
    folder = Path(sys.argv[1] if len(sys.argv) > 1 else "Assets/Art/Audio")
    write(folder / "ShieldHit.wav", shield_hit())
    write(folder / "ShieldBreak.wav", shield_break())


if __name__ == "__main__":
    main()
