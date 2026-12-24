#!/usr/bin/env python3
"""Makes the pictures and sounds of the web page in docs/ from the app's own files.
Needs Pillow, ffmpeg and the .NET SDK. Run it again after rendering a character or changing a sound."""
import array, base64, io, json, math, pathlib, subprocess, tempfile, wave
from concurrent.futures import ProcessPoolExecutor
from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parent.parent
FRAMES, SITE = ROOT / "src/Mruk.App/Frames", ROOT / "docs"
# Every character owns a ground colour. The same values are in docs/style.css and docs/mruk.js.
GROUNDS = dict(kasztan="#cdd6a0", ognik="#17343a", zjawa="#a8443b", piksel="#f2b991")
CLIPS = dict(idle=40, peek=56, unfold=26, work_in=11, work=48, wait_in=10, wait=48, done_in=11, done=40, fail_in=16, fail=48)


def frame(skin, name):
    return Image.open(FRAMES / skin / f"{name}.webp").convert("RGBA")


def pack(job):
    """One clip in one file: a JSON list of WebP pictures, so that the page can load clips when it needs them."""
    skin, clip = job
    pictures = []
    for i in range(CLIPS[clip]):
        out = io.BytesIO()
        # Full alpha quality, or the soft shadows get rings.
        frame(skin, f"{clip}-{i:02}").save(out, "WEBP", quality=74, alpha_quality=100, method=4)
        pictures.append(base64.b64encode(out.getvalue()).decode())
    (SITE / "clips" / f"{skin}-{clip}.json").write_text(json.dumps(pictures))


def banner(width, height, size, i):
    """All four, waving."""
    image, column = Image.new("RGB", (width, height)), width // 4
    for k, (skin, ground) in enumerate(GROUNDS.items()):
        who = frame(skin, f"wait-{i:02}").resize((size, size * 10 // 11), Image.LANCZOS)
        cut = max(0, (size - column) // 2)
        who = who.crop((cut, 0, size - cut, who.height))
        part = Image.new("RGBA", (column, height), ground)
        part.alpha_composite(who, ((column - who.width) // 2, (height - who.height) // 2))
        image.paste(part.convert("RGB"), (k * column, 0))
    return image


def export(kind, folder):
    subprocess.run(["dotnet", "run", "--project", "tests/Mruk.Checks", "--", kind, folder], cwd=ROOT, check=True, stdout=subprocess.DEVNULL)
    return sorted(pathlib.Path(folder).glob("*.wav"))


def mp3(wav, name):
    # The app is gentle on purpose. On a web page that is too quiet, and the loudest sound still has room.
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", wav, "-af", "volume=8dB", "-b:a", "96k", SITE / "sounds" / f"{name}.mp3"], check=True)


def movement(wav):
    """How far he stretches while he talks, 20 times a second. The same as Babble.Movement."""
    with wave.open(str(wav)) as file:
        size, data = file.getframerate() // 20, array.array("h", file.readframes(file.getnframes()))
    loud = [math.sqrt(sum(v * v for v in part) / len(part)) for part in (data[i:i + size] for i in range(0, len(data), size))]
    return [round(v / max(loud), 2) for v in loud]


def sounds():
    with tempfile.TemporaryDirectory() as raw:
        for wav in export("--sounds", raw):
            mp3(wav, wav.stem)
    # The page has Voice 1 only. Files are called voice1-kasztan-1.wav.
    moves = {skin: [] for skin in GROUNDS}
    with tempfile.TemporaryDirectory() as raw:
        for wav in export("--babble", raw):
            voice, skin, number = wav.stem.split("-")
            if voice != "voice1":
                continue
            mp3(wav, f"{skin}-talk-{number}")
            moves[skin].append(movement(wav))
    (SITE / "sounds/talk.json").write_text(json.dumps(moves, separators=(",", ":")))


def main():
    for folder in ("clips", "sounds", "img"):
        (SITE / folder).mkdir(parents=True, exist_ok=True)

    with ProcessPoolExecutor() as pool:
        list(pool.map(pack, [(s, c) for s in GROUNDS for c in CLIPS]))

    for skin in GROUNDS:
        frame(skin, "unfold-25" if skin == "kasztan" else "idle-00").resize((220, 200), Image.LANCZOS).save(SITE / f"img/{skin}.webp", quality=85)
    Image.open(ROOT / "art/icon/icon.png").convert("RGBA").resize((128, 128), Image.LANCZOS).save(SITE / "img/icon.png")
    banner(1200, 630, 380, 12).save(SITE / "img/social.jpg", quality=88)
    moving = [banner(1200, 290, 300, i) for i in range(0, CLIPS["wait"], 2)]
    moving[0].save(SITE / "img/readme.webp", save_all=True, append_images=moving[1:], duration=100, loop=0, quality=70, method=4)

    sounds()


if __name__ == "__main__":
    main()
