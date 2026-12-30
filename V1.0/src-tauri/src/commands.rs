use std::{
    path::Path,
    sync::{atomic::Ordering, Arc},
};

use tauri::State;

use crate::{
    audio,
    models::{ExportResult, Library, PlayAudioResult, SearchResult, Tag, Waveform},
    scanner, AppState,
};

#[tauri::command]
pub fn add_library(state: State<'_, Arc<AppState>>, name: String, path: String) -> Result<Library, String> {
    let db = state.db.lock().map_err(lock_error)?;
    db.add_library(&name, &path).map_err(to_string)
}

#[tauri::command]
pub fn list_libraries(state: State<'_, Arc<AppState>>) -> Result<Vec<Library>, String> {
    let db = state.db.lock().map_err(lock_error)?;
    db.list_libraries().map_err(to_string)
}

#[tauri::command]
pub fn scan_all_libraries(state: State<'_, Arc<AppState>>) -> Result<crate::models::ScanSummary, String> {
    let db = state.db.lock().map_err(lock_error)?;
    scanner::scan_libraries(&db, &state.cancel_scan).map_err(to_string)
}

#[tauri::command]
pub fn cancel_scan(state: State<'_, Arc<AppState>>) -> Result<bool, String> {
    state.cancel_scan.store(true, Ordering::Relaxed);
    Ok(true)
}

#[tauri::command]
pub fn search_audio(
    state: State<'_, Arc<AppState>>,
    query: String,
    tag_id: Option<i64>,
    favorite_only: bool,
    limit: i64,
    offset: i64,
) -> Result<SearchResult, String> {
    let db = state.db.lock().map_err(lock_error)?;
    db.search_audio(&query, tag_id, favorite_only, limit.clamp(1, 500), offset.max(0))
        .map_err(to_string)
}

#[tauri::command]
pub fn get_audio_detail(state: State<'_, Arc<AppState>>, id: i64) -> Result<crate::models::AudioFile, String> {
    let db = state.db.lock().map_err(lock_error)?;
    db.audio_detail(id).map_err(to_string)
}

#[tauri::command]
pub fn list_tags(state: State<'_, Arc<AppState>>) -> Result<Vec<Tag>, String> {
    let db = state.db.lock().map_err(lock_error)?;
    db.list_tags().map_err(to_string)
}

#[tauri::command]
pub fn create_tag(state: State<'_, Arc<AppState>>, name: String, color: String) -> Result<Tag, String> {
    let db = state.db.lock().map_err(lock_error)?;
    db.create_tag(&name, &color).map_err(to_string)
}

#[tauri::command]
pub fn delete_tag(state: State<'_, Arc<AppState>>, id: i64) -> Result<(), String> {
    let db = state.db.lock().map_err(lock_error)?;
    db.delete_tag(id).map_err(to_string)
}

#[tauri::command]
pub fn assign_tag_to_audio(
    state: State<'_, Arc<AppState>>,
    audio_ids: Vec<i64>,
    tag_id: i64,
) -> Result<(), String> {
    let db = state.db.lock().map_err(lock_error)?;
    db.assign_tag_to_audio(&audio_ids, tag_id).map_err(to_string)
}

#[tauri::command]
pub fn remove_tag_from_audio(state: State<'_, Arc<AppState>>, audio_id: i64, tag_id: i64) -> Result<(), String> {
    let db = state.db.lock().map_err(lock_error)?;
    db.remove_tag_from_audio(audio_id, tag_id).map_err(to_string)
}

#[tauri::command]
pub fn toggle_favorite(state: State<'_, Arc<AppState>>, audio_id: i64) -> Result<bool, String> {
    let db = state.db.lock().map_err(lock_error)?;
    db.toggle_favorite(audio_id).map_err(to_string)
}

#[tauri::command]
pub fn get_or_create_waveform(state: State<'_, Arc<AppState>>, audio_id: i64) -> Result<Waveform, String> {
    let db = state.db.lock().map_err(lock_error)?;
    if let Some(waveform) = db.cached_waveform(audio_id).map_err(to_string)? {
        return Ok(waveform);
    }
    let detail = db.audio_detail(audio_id).map_err(to_string)?;
    let waveform = audio::generate_waveform(audio_id, Path::new(&detail.path), 720).map_err(to_string)?;
    db.save_waveform(&waveform).map_err(to_string)?;
    Ok(waveform)
}

#[tauri::command]
pub fn play_audio(state: State<'_, Arc<AppState>>, audio_id: i64) -> Result<PlayAudioResult, String> {
    let db = state.db.lock().map_err(lock_error)?;
    let detail = db.audio_detail(audio_id).map_err(to_string)?;
    Ok(PlayAudioResult {
        path: detail.path,
        url: None,
    })
}

#[tauri::command]
pub fn export_tags(state: State<'_, Arc<AppState>>) -> Result<ExportResult, String> {
    let db = state.db.lock().map_err(lock_error)?;
    let path = db.export_tags().map_err(to_string)?;
    Ok(ExportResult {
        path: path.to_string_lossy().to_string(),
    })
}

fn to_string(error: impl std::fmt::Display) -> String {
    error.to_string()
}

fn lock_error<T>(error: std::sync::PoisonError<T>) -> String {
    format!("Application state lock failed: {error}")
}
