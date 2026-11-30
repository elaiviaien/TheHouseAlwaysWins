"""Synthesize a short riffle of cards without recorded samples."""
from math import exp, sin, tau
from pathlib import Path
from random import Random
from struct import pack
import wave

RATE = 44100


def riffle():
    rng = Random(42)
    samples = [0.0] * int(0.48 * RATE)
    onset = 0.01
    for card in range(22):
        # The first few cards release slowly, then fall in quick succession.
        onset += (0.026 - 0.00085 * card) * rng.uniform(0.8, 1.2)
        pitch = rng.uniform(670, 1180)
        strength = rng.uniform(0.35, 0.85)
        previous = 0
        for i in range(int(0.065 * RATE)):
            t = i / RATE
            noise = rng.uniform(-1, 1)
            snap = (noise - previous) * exp(-540 * t)
            previous = noise
            body = 0.44 * sin(tau * pitch * t) * exp(-210 * t)
            samples[int(onset * RATE) + i] += strength * (snap + body)
    peak = max(map(abs, samples))
    return b"".join(pack("<h", round(value * 21500 / peak)) for value in samples)


if __name__ == "__main__":
    target = Path(__file__).resolve().parents[2] / "assets/audio/reference/deck.wav"
    with wave.open(str(target), "wb") as out:
        out.setparams((1, 2, RATE, 0, "NONE", ""))
        out.writeframes(riffle())
