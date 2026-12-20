"""Transcribe one recorded WAV through Freefall's configured STT backend."""

from __future__ import annotations

import argparse
import asyncio
import sys

from freefall.audio import make_stt, read_wav
from freefall.config import load_config


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--wav", required=True)
    parser.add_argument("--stt", required=True)
    parser.add_argument("--language", default="")
    args = parser.parse_args()

    try:
        cfg = load_config()
        cfg.stt = args.stt
        if args.language:
            cfg.stt_language = args.language
        pcm, rate = read_wav(args.wav)
        backend = make_stt(cfg.stt, cfg)
        result = asyncio.run(backend.transcribe(pcm, rate))
        if not result.strip():
            raise RuntimeError("No speech was recognized. Please try again.")
        print(result.strip())
        return 0
    except Exception as exc:
        print(f"{type(exc).__name__}: {exc}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
