"""Makes a film and a GIF of the pictures that film-windows.ps1 took: film-to-gif.py <folder with f0000.jpg ...> <out without ending>
Where nothing moves for longer than somebody needs to read, pictures are left out. Needs ffmpeg and python3-pil."""
import glob, os, shutil, subprocess, sys, tempfile
from PIL import Image, ImageChops
PER_SECOND, STILL = 6, 11   # a still screen is shown for a little under two seconds
source, out = sys.argv[1:3]; kept, before, still = [], None, 0
for path in sorted(glob.glob(f"{source}/f*.jpg")):
    small = Image.open(path).convert("L").resize((480, 270))
    same = before is not None and sum(ImageChops.difference(small, before).point(lambda v: 255 if v > 14 else 0).histogram()[1:]) < 6
    still = still + 1 if same else 0
    if still <= STILL: kept.append(path)
    before = small
with tempfile.TemporaryDirectory() as t:
    for n, path in enumerate(kept): shutil.copy(path, f"{t}/{n:04d}.jpg")
    def go(*args): subprocess.run(["ffmpeg", "-v", "error", "-y", "-framerate", str(PER_SECOND), "-i", f"{t}/%04d.jpg", *args], check=True)
    go("-vf", "scale=1280:-2:flags=lanczos", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "21", "-movflags", "+faststart", out + ".mp4")
    go("-vf", "scale=900:-2:flags=lanczos,split[a][b];[a]palettegen=max_colors=160:stats_mode=diff[p];[b][p]paletteuse=dither=none:diff_mode=rectangle", out + ".gif")
print(f"{len(kept)} pictures, {len(kept) / PER_SECOND:.0f} s", *(f"{os.path.getsize(out + e) >> 10} KB {e}" for e in (".mp4", ".gif")))
