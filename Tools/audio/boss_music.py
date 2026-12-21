"""Render the two seamless boss loops (numpy, scipy, ffmpeg). No samples."""
import subprocess
from pathlib import Path

import numpy as np
from scipy.signal import butter, sosfilt


RATE = 44100
TAU = np.pi * 2
MUSIC = Path(__file__).resolve().parents[2] / "Assets/Art/Audio/Music"


def seconds(duration):
    return np.arange(round(duration * RATE)) / RATE


def hz(midi):
    return 440 * 2 ** ((midi - 69) / 12)


def band(audio, low, high):
    return sosfilt(butter(2, (low, high), fs=RATE, btype="bandpass", output="sos"), audio, axis=0)


def gate(t, attack, release):
    return np.minimum(1, t / attack) * np.minimum(1, (t[-1] - t) / release)


def kick(rng, major):
    t = seconds(.42)
    phase = TAU * ((47 if major else 51) * t + 3.6 * (1 - np.exp(-t * 44)) + .58 * (1 - np.exp(-t * 470)))
    shell = np.sin(phase) + .27 * np.sin(phase * 2 - .7) * np.exp(-t * 12)
    click = band(rng.normal(size=len(t)), 1500, 8500) * np.exp(-t * 490)
    return np.tanh((3.7 if major else 2.4) * shell * np.exp(-t * 10) + click) * gate(t, .0005, .15)


def clap(rng):
    t = seconds(.31)
    bursts = sum(np.where(t >= d, np.exp((d - t) * 245), 0) for d in (0, .009, .019, .032))
    noise = band(rng.normal(size=len(t)), 870, 8200)
    drum = np.sin(TAU * (186 * t + 1.1 * (1 - np.exp(-t * 120))))
    return np.tanh(noise * (bursts + .65 * np.exp(-t * 17)) + drum * np.exp(-t * 24)) * gate(t, .0004, .04)


def bass(note, length, major):
    t = seconds(length)
    p = TAU * hz(note) * t
    bite = np.exp(-t * (13 if major else 22))
    tone = np.sin(p + bite * .63 * np.sin(3 * p)) + .41 * np.sin(2.004 * p - .4)
    return np.tanh(tone * (2.1 + 1.4 * bite)) * gate(t, .004, .031)


def synth(note, length, drive, metal=False):
    t = seconds(length)
    p = TAU * hz(note) * t
    fall = np.exp(-t * 9)
    if metal:
        # A stiff inharmonic attack giving way to two beating saws.
        p += drive * 1.35 * np.sin(p * 1.497) * fall
    tone = sum(np.sin(p * h) * np.exp(-t * h * (2.7 - 2 * drive)) / h for h in range(1, 11))
    tone += .59 * np.sin(p * 1.009 + .4) + .38 * np.sin(p * .993 - .6)
    return np.tanh(tone * 1.25) * (.44 + .56 * fall) * gate(t, .006, min(.105, length * .53))


def loop(name, bpm, major):
    rng = np.random.default_rng(bpm)
    beat = 60 / bpm
    step = beat / 4
    drums = np.zeros((round(128 * beat * RATE), 2))
    low, leads, space = (np.zeros_like(drums) for _ in range(3))

    def play(bus, slot, voice, level, pan=0):
        i = round(slot * step * RATE) % len(bus)
        sound = voice[:, None] * (level * np.sqrt([1 - pan, 1 + pan]))
        count = min(len(sound), len(bus) - i)
        bus[i:i + count] += sound[:count]
        bus[:len(sound) - count] += sound[count:]

    thud, snare = kick(rng, major), clap(rng)
    # Sixteen steps per bar. Pedal notes stay low under a moving minor second.
    tonic = 29 if major else 30
    roots = [0, 0, 1, 0, 0, -2, 1, -2] if major else [0, 0, -2, -2, -4, -4, -2, -1]
    answer = [12, 7, 8, 3, 5, 1, 0, -1] if major else [12, 10, 7, 8, 5, 3, 2, -1]
    for bar in range(32):
        start = bar * 16
        root = tonic + roots[bar % 8]
        bridge = 16 <= bar < 20
        build = 20 <= bar < 24
        fill = bar % 8 == 7
        motion = .5 + .44 * np.sin(bar * .59 - .65)
        if not bridge:
            kicks = [0, 4, 8, 12]
            if major and bar % 4 in (1, 3):
                kicks = [0, 3, 6, 8, 12, 14] if not fill else [0, 4, 7, 10, 12]
            for s in kicks:
                if not (fill and s >= 12):
                    play(drums, start + s, thud, .71)
            for s in ([8] if major and bar % 4 < 2 else [4, 12]):
                play(drums, start + s + .041, snare, .38, -.08)
            for s in range(16):
                if fill and s >= 12:
                    play(drums, start + s, snare, .11 + .045 * (s - 12), (s - 14) * .23)
                if s % 2 and bar % 8 < 2:
                    continue
                opened = s % 4 == 2
                t = seconds(.25 if opened else .068)
                noise = band(rng.normal(size=len(t)), 6400, 15500)
                hat = noise * np.exp(-t * (20 if opened else 86)) * gate(t, .001, .015)
                play(drums, start + s + .07 * (s % 2), hat, .195 if opened else .091, rng.uniform(-.45, .45))

        if not bridge:
            pattern = [0, 3, 6, 8, 10, 13, 15] if major else [1, 2, 5, 6, 9, 10, 13, 14, 15]
            for i, s in enumerate(pattern):
                if fill and s >= 12:
                    break
                n = root + (12 if s in (5, 10, 15) else 0)
                duration = (pattern[i + 1] if i + 1 < len(pattern) else 16) - s
                play(low, start + s, bass(n, step * duration, major), .52 if major else .45)

        if major:
            # Low brass syncopation, with a second voice a fifth above it.
            for s in ([0, 6, 10] if bar % 2 == 0 else [3, 8, 14]):
                for interval, pan in ((12, -.3), (19, .32)):
                    play(leads, start + s, synth(root + interval, step * 3.2, motion, True), .185, pan)
        else:
            motif = [0, 12, 7, 15, 12, 7, 0, 7]
            for i, interval in enumerate(motif):
                if i % 2 == 0 and bar % 4 < 2:
                    continue
                play(leads, start + i * 2, synth(root + 24 + interval, .19, motion), .145, .36 * (-1) ** i)

        if bar % 8 >= 4 or bridge or bar >= 24:
            for i, interval in enumerate(answer):
                s = (0, 3, 5, 6, 8, 11, 13, 15)[i]
                if bar % 2 and i in (0, 2, 5):
                    continue
                voice = synth(tonic + (36 if bar % 2 == 0 else 31) + interval, .32, motion, major)
                play(leads, start + s, voice, .175, .23 if bar % 2 else -.23)

        # A slowly beating drone under the break and a rising noise wash into the drop.
        if bar % 2 == 0:
            t = seconds(9 * beat)
            p = TAU * hz(tonic + 12) * t
            for ratio, pan in ((1.003, .7), (1.498, -.7), (2, 0)):
                pad = np.sin(p * ratio + .68 * np.sin(p * 2 + t)) * gate(t, beat, beat * 2)
                play(space, start, pad, .095 if bridge else .048, pan)
        if build:
            for i in range(0, 16, 1 if bar == 23 else 2):
                play(drums, start + i, snare, .055 * (bar - 19), .35 * np.sin(i))
        if bar % 8 == 0:
            t = seconds(4 * beat)
            wash = band(rng.normal(size=len(t)), 3000, 13000) * np.exp(-t * 2.7) * gate(t, .003, .25)
            play(space, start, wash, .18, .24)
            play(space, start - 16, wash[::-1], .23 if bar == 24 else .13, -.24)

    # Circular delays and filtering carry the last bar's tails over the loop seam.
    for i in range(1, 6):
        delay = round(step * RATE * 3 * i)
        space += np.roll(leads[:, ::-1 if i % 2 else 1], delay, axis=0) * .43 ** i
    phase = np.arange(len(low)) * 128 / len(low) % 1
    pump = (1 - .92 * np.exp(-phase * 5)) * (1 - .92 * np.maximum(0, phase - .94) / .06)
    space = .76 * space + .42 * np.roll(space[:, ::-1], round(.013 * RATE), axis=0)
    space[:, 0] = np.roll(space[:, 0], round(.009 * RATE))
    mix = drums + (.91 * low + leads + space) * pump[:, None]
    mix = band(np.vstack((mix[-RATE:], mix)), 28, 17400)[RATE:]
    mix = (.58 if major else .66) * np.tanh(mix * 1.28)
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-f", "f32le", "-ar", str(RATE), "-ac", "2",
                    "-i", "-", "-c:a", "libvorbis", "-q:a", "5", str(MUSIC / (name + ".ogg"))],
                   input=mix.astype("<f4").tobytes(), check=True)


if __name__ == "__main__":
    loop("Undertow", 136, False)
    loop("IronChoir", 150, True)
