use std::{
    path::Path,
    sync::atomic::{AtomicBool, Ordering},
    time::UNIX_EPOCH,
};

use anyhow::Result;
use walkdir::WalkDir;

use crate::{
    audio::{is_supported_audio, read_metadata},
    db::Database,
    models::{Library, ScanSummary},
};

pub fn scan_libraries(db: &Database, cancel: &AtomicBool) -> Result<ScanSummary> {
    cancel.store(false, Ordering::Relaxed);
    let libraries = db.list_libraries()?;
    let mut summary = ScanSummary::default();
    for library in libraries {
        if cancel.load(Ordering::Relaxed) {
            break;
        }
        scan_library(db, cancel, &library, &mut summary)?;
    }
    Ok(summary)
}

fn scan_library(
    db: &Database,
    cancel: &AtomicBool,
    library: &Library,
    summary: &mut ScanSummary,
) -> Result<()> {
    let root = Path::new(&library.path);
    let mut seen_paths = Vec::new();
    if !root.exists() {
        summary.missing += db.mark_missing_not_seen(library.id, &seen_paths)?;
        return Ok(());
    }

    for entry in WalkDir::new(root)
        .follow_links(false)
        .into_iter()
        .filter_map(Result::ok)
    {
        if cancel.load(Ordering::Relaxed) {
            break;
        }
        if !entry.file_type().is_file() || !is_supported_audio(entry.path()) {
            continue;
        }
        match index_file(db, library.id, entry.path()) {
            Ok(added) => {
                if added {
                    summary.added += 1;
                } else {
                    summary.updated += 1;
                }
                seen_paths.push(entry.path().to_string_lossy().to_string());
            }
            Err(_) => summary.errors += 1,
        }
    }

    if !cancel.load(Ordering::Relaxed) {
        summary.missing += db.mark_missing_not_seen(library.id, &seen_paths)?;
        db.mark_library_scanned(library.id)?;
    }
    Ok(())
}

fn index_file(db: &Database, library_id: i64, path: &Path) -> Result<bool> {
    let metadata = std::fs::metadata(path)?;
    let modified_at = metadata
        .modified()
        .ok()
        .and_then(|time| time.duration_since(UNIX_EPOCH).ok())
        .map(|duration| duration.as_secs() as i64)
        .unwrap_or_default();
    let file_name = path
        .file_name()
        .and_then(|value| value.to_str())
        .unwrap_or_default()
        .to_string();
    let format = path
        .extension()
        .and_then(|value| value.to_str())
        .unwrap_or_default()
        .to_ascii_lowercase();
    let audio_metadata = read_metadata(path);
    db.upsert_audio(
        library_id,
        &path.to_string_lossy(),
        &file_name,
        &format,
        metadata.len() as i64,
        modified_at,
        audio_metadata,
    )
}
