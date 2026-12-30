#!/bin/bash
# FFmpeg is used only to generate independent, synthetic test media.
set -euo pipefail
dir="$1"
mkdir "$dir"
cd "$dir"
encode() { ffmpeg -nostdin -n -hide_banner -loglevel error "$@"; }
# Short isolated reference pulses on different channels, separated by silence.
encode -f lavfi -i 'aevalsrc=0.22*sin(2*PI*640*t)*between(t\,0.42\,0.62)|0.22*sin(2*PI*1170*t)*between(t\,4.14\,4.34):s=48000:d=5' \
    -c:a pcm_s24le '01 Reference.wav'
ref='01 Reference.wav'
encode -i "$ref" -c:a libmp3lame -q:a 2 '02 Variable.MP3'
encode -i "$ref" -c:a flac '03 Lossless.flac'
encode -i "$ref" -c:a aac -b:a 192k '04 AAC.m4a'
encode -i "$ref" -c:a alac '05 Apple Lossless.m4a'
encode -i "$ref" -c:a aac -b:a 192k -f adts '06 Stream.aac'
encode -i "$ref" -c:a pcm_f32le '07 Float.wav'
encode -i "$ref" -c:a pcm_s16le '08 Audio.caf'
encode -f lavfi -i 'color=c=0x14527d:s=160x90:r=24:d=5' -an -c:v libx264 -pix_fmt yuv420p '09 No Audio.mp4'
encode -i '09 No Audio.mp4' -i '04 AAC.m4a' -map 0:v -map 1:a -c copy '10 Video.mp4'
encode -i '10 Video.mp4' -c copy -f ipod '11 Video.m4v'
encode -i '09 No Audio.mp4' -i "$ref" -map 0:v -map 1:a -c:v copy -c:a pcm_s24le '12 Camera.mov'
encode -i '10 Video.mp4' -i "$ref" -map 0:v -map 0:a -map 1:a -c copy -c:a:1 aac \
    -filter:a:1 'pan=mono|c0=c1' -metadata:s:a:0 language=eng -metadata:s:a:1 language=zho '13 Two Tracks.mp4'
encode -i "$ref" -ar 44100 -ac 1 -c:a libmp3lame -b:a 128k '14 Mono.mp3'
encode -i "$ref" -ar 44100 -ac 1 -sample_fmt s16 -c:a flac '15 Mono.flac'
encode -i "$ref" -filter:a 'pan=5.1|FL=FL|FR=FR' -c:a aac -b:a 384k '16 Surround.m4a'
encode -i '04 AAC.m4a' -c copy '17 Audio Only.mp4'
printf 'invalid media' > '18 Broken.mp3'
