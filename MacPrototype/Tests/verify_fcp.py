"""Read-only audit of SFXhome's two controlled FCP test libraries and project WAVs."""
import argparse
from pathlib import Path
import wave


def require(condition, detail):
    if not condition:
        raise ValueError(detail)


def read_pcm(path, frames, channels, start=0, total=None):
    with wave.open(str(path), "rb") as stream:
        require(stream.getnchannels() == channels and stream.getframerate() == 48000
                and stream.getsampwidth() == 2 and stream.getnframes() == (total or frames),
                f"Unexpected WAV format or duration: {path}")
        stream.setpos(start)
        raw = stream.readframes(frames)
        require(len(raw) == frames * channels * 2, f"Truncated PCM: {path}")
        return raw


def verify(root, originals):
    examples = [
        ("01 Door Lock", "full", 19200, 1, 0, 19200),
        ("02 Window Rain", "036200-040200", 192000, 2, 1737600, 5760000),
    ]
    for library, folder in (("Check", "Link"), ("Copy", "Copy")):
        bundles = list(root.glob(f"SFXhome-{library}-*.fcpbundle"))
        require(len(bundles) == 1, f"Expected one {library} test library")
        for title, tag, frames, channels, start, total in examples:
            name = f"{title}_{tag}_v01.wav"
            project = root / folder / "SFXhome Audio" / name
            require(project.is_file() and not project.is_symlink(), f"Missing project WAV: {project}")
            pcm = read_pcm(project, frames, channels)
            if originals:
                source = originals / f"{title}.wav"
                require(pcm == read_pcm(source, frames, channels, start, total), f"PCM mismatch: {name}")
            matches = list(bundles[0].glob(f"*/Original Media/{name}"))
            require(len(matches) == 1 and matches[0].is_file(), f"Offline or missing: {name}")
            item = matches[0]
            if folder == "Link":
                require(item.is_symlink() and item.resolve() == project.resolve(), f"Wrong link: {name}")
            else:
                require(not item.is_symlink() and not item.samefile(project), f"Not a separate copy: {name}")
                require(item.read_bytes() == project.read_bytes(), f"Copy mismatch: {name}")
            print(f"PASS {folder} {frames} frames, {channels}ch -> {item.resolve()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path, help="Parent folder of the two isolated test libraries")
    parser.add_argument("--originals", type=Path, help="Optional fixture folder for checking the exact PCM range")
    args = parser.parse_args()
    verify(args.root, args.originals)
