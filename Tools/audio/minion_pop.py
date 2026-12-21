"""Rebuild MinionPop.wav with `python Tools/audio/minion_pop.py`."""
from pathlib import Path

import numpy as np

from shield_sounds import RATE, fade, stepped_noise, time, write


def pop():
    t = time(0.096)
    frequency = 255 + 1270 * np.exp(-t / 0.012)
    phase = 2 * np.pi * np.cumsum(frequency) / RATE
    body = np.sin(phase) + 0.26 * np.sin(2 * phase) * np.exp(-t / 0.015)
    click = stepped_noise(t, 9200, 19) * np.exp(-t / 0.004)
    signal = (body * np.exp(-t / 0.023) + 0.38 * click) * fade(t, 0.001)
    return 0.8 * signal / np.max(np.abs(signal))


if __name__ == "__main__":
    write(Path("Assets/Art/Audio/MinionPop.wav"), pop())
