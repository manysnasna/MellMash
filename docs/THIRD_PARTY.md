# Third-party components

MellMash is licensed under **GPL-3.0-or-later** (see [`LICENSE`](../LICENSE)).

## FFmpeg

Release builds bundle `ffmpeg.exe` — a static GPL build from
[BtbN/FFmpeg-Builds](https://github.com/BtbN/FFmpeg-Builds) (`ffmpeg-master-latest-win64-gpl`).

- License: **GPL-3.0-or-later** (the bundled build is GPL, not LGPL).
- Source code: <https://ffmpeg.org/download.html>, build scripts:
  <https://github.com/BtbN/FFmpeg-Builds>.
- The license text shipped with the downloaded archive is copied next to the exe
  as `tools/FFMPEG-LICENSE.txt`.

FFmpeg is used for decoding music, resampling, time-stretching fallback and WAV
rendering. The program also works with a system `ffmpeg` from `PATH`; bundling it
is a convenience for end users.

## NAudio

<https://github.com/naudio/NAudio> — MIT License. Used for WAV I/O and WASAPI
playback.

## Avalonia UI

<https://avaloniaui.net> — MIT License. Desktop UI framework.

## SkiaSharp

<https://github.com/mono/SkiaSharp> — MIT License. Timeline and waveform
rendering.

## Rubber Band (optional)

<https://breakfastquay.com/rubberband/> — GPL-2.0-or-later. Not bundled.
If `tools/rubberband.exe` is present, MellMash uses it for higher-quality
stretching, pitch shifting and formant control.

## aubio (optional)

<https://aubio.org> — GPL-3.0-or-later. Not bundled. Beat/onset detection is
implemented in C# (`MellMash.Audio.Analysis`); aubio is not required.
