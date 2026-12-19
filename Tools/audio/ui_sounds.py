"""Synthesizes the tap a press on a button makes, 44.1 kHz mono 16-bit.

    python Tools/audio/ui_sounds.py Assets/Art/Audio

Tap.wav: a soft tick, unlike the game's square-wave shots and hits so a press is never heard as a
shot: a sine at 1.6 kHz with its octave and twelfth, gone in about 20 ms, and a slight drop in pitch
so it lands rather than rings. Quiet and short, so it never covers the game.
"""
import sys
from pathlib import Path

import numpy as np

from shield_sounds import fade, time, write


def tap():
    t = time(0.045)
    frequency = np.geomspace(1650.0, 1500.0, t.size)
    phase = 2.0 * np.pi * np.cumsum(frequency) / 44100.0
    tone = np.sin(phase) + 0.35 * np.sin(2.0 * phase) * np.exp(-t / 0.004) + 0.12 * np.sin(3.0 * phase)
    sound = tone * np.exp(-t / 0.007)
    return 0.38 * sound / np.max(np.abs(sound)) * fade(t, 0.0008)


def main():
    folder = Path(sys.argv[1] if len(sys.argv) > 1 else "Assets/Art/Audio")
    write(folder / "Tap.wav", tap())


if __name__ == "__main__":
    main()
