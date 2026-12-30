"""Deterministic, non-musical PCM test signals. No access to a user library."""
from array import array
from pathlib import Path
import math
import random
import struct
import sys
import wave

target = Path(sys.argv[1])
target.mkdir(parents=True, exist_ok=False)

def wav(path, raw, channels, width, rate):
    with wave.open(str(path), "wb") as f:
        f.setparams((channels, width, rate, 0, "NONE", "none"))
        f.writeframes(raw)

def aiff(path, raw, channels, width, rate):
    # Extended 80-bit sample rate for the AIFF common chunk.
    exp = rate.bit_length() - 1
    common = struct.pack(">hIhHQ", channels, len(raw) // (width * channels), width*8,
                         exp+16383, rate << (63-exp))
    pcm = b"".join(raw[i:i+width][::-1] for i in range(0, len(raw), width))
    sound = struct.pack(">II", 0, 0) + pcm
    body = b"AIFFCOMM" + struct.pack(">I", len(common)) + common + b"SSND" + struct.pack(">I",len(sound)) + sound
    path.write_bytes(b"FORM" + struct.pack(">I", len(body)) + body)

rng = random.Random(493)
rate = 48000
def knock(t):
    # A short pair of filtered impulses. The second is quieter.
    return sum(0 if t < onset else level * math.exp(-36*(t-onset)) *
               (math.sin(2*math.pi*723*(t-onset)) + rng.uniform(-.65,.65))
               for onset, level in [(0.015,.27),(.125,.18)])
lock = array('h', (int(30000*knock(i/rate)) for i in range(19200)))
wav(target/"01 Door Lock.wav", lock.tobytes(), 1, 2, rate)
# 120 s. The interval 36.200..40.200 has separate left/right reference bursts.
noise = [rng.uniform(-1,1) for _ in range(rate)]
rain = target/"02 Window Rain.wav"
with wave.open(str(rain), "wb") as f:
    f.setparams((2,2,rate,0,"NONE","none"))
    for sec in range(120):
        data = array("h")
        gain = 0.04 + 0.07 * (1 + math.sin(sec*0.7)) / 2
        for i in range(rate):
            t = sec + i / rate
            left = gain*noise[i]
            right = gain*noise[-i]
            if 36.22 <= t <= 36.42:
                left += .23 * math.sin(2*math.pi*640*t)
            if 39.96 <= t <= 40.16:
                right += .23 * math.sin(2*math.pi*1170*t)
            data.extend((int(30000*left), int(30000*right)))
        f.writeframesraw(data.tobytes())

matrix = target.parent / "Formats"
matrix.mkdir()
for rate in (44100,48000):
    for channels in (1,2):
        for width in (2,3):
            name = f"{rate}-{channels}-{width}"
            size = rate // 2 * channels * width
            # Pseudorandom low bits, distinct channels, full-scale impulse in the final frame.
            raw = bytearray(rng.getrandbits(8) for _ in range(size))
            raw[-width:] = (2**(width*8-2)-1).to_bytes(width,"little")
            wav(matrix/(name+".wav"),raw,channels,width,rate)
            aiff(matrix/(name+".aiff"),raw,channels,width,rate)
