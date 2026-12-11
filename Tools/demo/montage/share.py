"""The two copies to hand over:
  DrivingPermit_Demo_Detailed.mp4  the whole film, 1080p 30 fps, about 95 MB     (python share.py)
  DrivingPermit_Demo_Short.mp4     the trailer, with a WhatsApp copy under 16 MB (python trailer.py)
usage: python share.py"""
import os, subprocess
import engine as E

MASTER = os.path.join(E.D, "DrivingPermit_Demo.mp4")

def run(args):
    subprocess.run(args, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)


def two_pass(src, out, megabytes, seconds, vf, audio_k):
    """Encodes to just under the size asked for."""
    vk = int(megabytes * 8e3 / seconds) - audio_k - 12
    log = os.path.join(E.WORK, "2pass")
    common = ["-vf", vf, "-c:v", "libx264", "-preset", "slow", "-tune", "animation", "-b:v", f"{vk}k", "-maxrate", f"{vk * 2}k",
              "-bufsize", f"{vk * 4}k", "-pix_fmt", "yuv420p", "-passlogfile", log]
    run(["ffmpeg", "-y", "-i", src] + common + ["-pass", "1", "-an", "-f", "null", "-"])
    run(["ffmpeg", "-y", "-i", src] + common + ["-pass", "2", "-c:a", "aac", "-b:a", f"{audio_k}k",
                                                 "-movflags", "+faststart", out])
    print(f"done {out}  {seconds:.1f} s  {os.path.getsize(out) / 1e6:.1f} MB", flush=True)


def classroom():
    """Balanced for an upload: 30 frames per second and a fixed quality level, so every frame stays sharp."""
    out = os.path.join(E.D, "DrivingPermit_Demo_Detailed.mp4")
    run(["ffmpeg", "-y", "-i", MASTER, "-vf", "fps=30", "-c:v", "libx264", "-preset", "slow", "-tune", "animation",
         "-crf", "28", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "128k", "-movflags", "+faststart", out])
    print(f"done {out}  {os.path.getsize(out) / 1e6:.1f} MB", flush=True)


if __name__ == "__main__":
    classroom()
