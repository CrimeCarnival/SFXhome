use std::{
    fs::File,
    path::Path,
};

use anyhow::{Context, Result};
use symphonia::{
    core::{
        audio::{AudioBufferRef, Signal},
        codecs::DecoderOptions,
        conv::IntoSample,
        formats::FormatOptions,
        io::MediaSourceStream,
        meta::MetadataOptions,
        probe::Hint,
        sample::Sample,
    },
    default::{get_codecs, get_probe},
};

use crate::models::{AudioMetadata, Waveform};

pub const SUPPORTED_FORMATS: &[&str] = &["wav", "mp3", "flac", "aiff", "aif"];

pub fn is_supported_audio(path: &Path) -> bool {
    path.extension()
        .and_then(|value| value.to_str())
        .map(|ext| SUPPORTED_FORMATS.contains(&ext.to_ascii_lowercase().as_str()))
        .unwrap_or(false)
}

pub fn read_metadata(path: &Path) -> AudioMetadata {
    match probe(path) {
        Ok((format, track_id)) => {
            let track = format
                .tracks()
                .iter()
                .find(|track| track.id == track_id)
                .or_else(|| format.default_track());
            if let Some(track) = track {
                let params = &track.codec_params;
                let sample_rate = params.sample_rate;
                let channels = params.channels.map(|channels| channels.count() as u16);
                let duration_seconds = params
                    .n_frames
                    .zip(sample_rate)
                    .map(|(frames, rate)| frames as f64 / rate as f64);
                AudioMetadata {
                    duration_seconds,
                    sample_rate,
                    channels,
                }
            } else {
                AudioMetadata {
                    duration_seconds: None,
                    sample_rate: None,
                    channels: None,
                }
            }
        }
        Err(_) => AudioMetadata {
            duration_seconds: None,
            sample_rate: None,
            channels: None,
        },
    }
}

pub fn generate_waveform(audio_id: i64, path: &Path, target_points: usize) -> Result<Waveform> {
    let (mut format, track_id) = probe(path)?;
    let codec_params = format
        .tracks()
        .iter()
        .find(|track| track.id == track_id)
        .or_else(|| format.default_track())
        .context("No default audio track")?
        .codec_params
        .clone();
    let mut decoder = get_codecs().make(&codec_params, &DecoderOptions::default())?;
    let mut raw = Vec::with_capacity(target_points * 32);

    while let Ok(packet) = format.next_packet() {
        if packet.track_id() != track_id {
            continue;
        }
        let decoded = match decoder.decode(&packet) {
            Ok(decoded) => decoded,
            Err(_) => continue,
        };
        collect_mono_samples(decoded, &mut raw);
        if raw.len() > 480_000 {
            break;
        }
    }

    let peaks = downsample_peaks(&raw, target_points);
    Ok(Waveform { audio_id, peaks })
}

fn probe(path: &Path) -> Result<(Box<dyn symphonia::core::formats::FormatReader>, u32)> {
    let file = File::open(path).with_context(|| format!("Cannot open {}", path.display()))?;
    let mss = MediaSourceStream::new(Box::new(file), Default::default());
    let mut hint = Hint::new();
    if let Some(ext) = path.extension().and_then(|value| value.to_str()) {
        hint.with_extension(ext);
    }
    let probed = get_probe().format(
        &hint,
        mss,
        &FormatOptions::default(),
        &MetadataOptions::default(),
    )?;
    let track_id = probed
        .format
        .default_track()
        .map(|track| track.id)
        .context("No default audio track")?;
    Ok((probed.format, track_id))
}

fn collect_mono_samples(decoded: AudioBufferRef<'_>, raw: &mut Vec<f32>) {
    match decoded {
        AudioBufferRef::F32(buffer) => collect_from_buffer(&buffer, raw),
        AudioBufferRef::U8(buffer) => collect_from_buffer(&buffer, raw),
        AudioBufferRef::U16(buffer) => collect_from_buffer(&buffer, raw),
        AudioBufferRef::U24(buffer) => collect_from_buffer(&buffer, raw),
        AudioBufferRef::U32(buffer) => collect_from_buffer(&buffer, raw),
        AudioBufferRef::S8(buffer) => collect_from_buffer(&buffer, raw),
        AudioBufferRef::S16(buffer) => collect_from_buffer(&buffer, raw),
        AudioBufferRef::S24(buffer) => collect_from_buffer(&buffer, raw),
        AudioBufferRef::S32(buffer) => collect_from_buffer(&buffer, raw),
        AudioBufferRef::F64(buffer) => collect_from_buffer(&buffer, raw),
    }
}

fn collect_from_buffer<S>(buffer: &symphonia::core::audio::AudioBuffer<S>, raw: &mut Vec<f32>)
where
    S: Sample + IntoSample<f32>,
{
    let channels = buffer.spec().channels.count().max(1);
    let frames = buffer.frames();
    for frame in 0..frames {
        let mut value = 0.0_f32;
        for channel in 0..channels {
            value += buffer.chan(channel)[frame].into_sample();
        }
        raw.push(value / channels as f32);
    }
}

fn downsample_peaks(samples: &[f32], target_points: usize) -> Vec<f32> {
    if samples.is_empty() {
        return Vec::new();
    }
    let bucket_size = (samples.len() / target_points.max(1)).max(1);
    samples
        .chunks(bucket_size)
        .take(target_points)
        .map(|chunk| {
            chunk.iter().fold(0.0_f32, |peak, sample| {
                let abs = sample.abs();
                if abs > peak {
                    abs
                } else {
                    peak
                }
            })
        })
        .collect()
}
