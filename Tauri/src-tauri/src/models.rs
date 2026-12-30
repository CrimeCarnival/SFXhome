use serde::{Deserialize, Serialize};

#[derive(Debug, Clone, Serialize)]
pub struct Library {
    pub id: i64,
    pub name: String,
    pub path: String,
    pub created_at: String,
    pub last_scanned_at: Option<String>,
}

#[derive(Debug, Clone, Serialize)]
pub struct Tag {
    pub id: i64,
    pub name: String,
    pub color: String,
    pub created_at: String,
}

#[derive(Debug, Clone, Serialize)]
pub struct AudioFile {
    pub id: i64,
    pub library_id: i64,
    pub path: String,
    pub name: String,
    pub format: String,
    pub size_bytes: i64,
    pub modified_at: i64,
    pub duration_seconds: Option<f64>,
    pub sample_rate: Option<u32>,
    pub channels: Option<u16>,
    pub status: String,
    pub is_favorite: bool,
    pub tags: Vec<Tag>,
}

#[derive(Debug, Clone, Serialize)]
pub struct SearchResult {
    pub items: Vec<AudioFile>,
    pub total: i64,
}

#[derive(Debug, Clone, Serialize, Default)]
pub struct ScanSummary {
    pub added: usize,
    pub updated: usize,
    pub missing: usize,
    pub errors: usize,
}

#[derive(Debug, Clone, Serialize)]
pub struct Waveform {
    pub audio_id: i64,
    pub peaks: Vec<f32>,
}

#[derive(Debug, Clone, Serialize)]
pub struct PlayAudioResult {
    pub path: String,
    pub url: Option<String>,
}

#[derive(Debug, Clone, Serialize)]
pub struct ExportResult {
    pub path: String,
}

#[derive(Debug, Clone, Deserialize)]
pub struct AudioMetadata {
    pub duration_seconds: Option<f64>,
    pub sample_rate: Option<u32>,
    pub channels: Option<u16>,
}
