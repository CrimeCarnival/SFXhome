mod audio;
mod commands;
mod db;
mod models;
mod scanner;

use std::sync::{
    atomic::AtomicBool,
    Arc, Mutex,
};

use db::Database;
use tauri::Manager;

pub struct AppState {
    db: Mutex<Database>,
    cancel_scan: AtomicBool,
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    tauri::Builder::default()
        .setup(|app| {
            let data_dir = app
                .path()
                .app_data_dir()
                .map_err(|error| anyhow::anyhow!("Cannot resolve app data directory: {error}"))?;
            std::fs::create_dir_all(&data_dir)?;
            let db = Database::open(data_dir.join("sfxhome.sqlite3"))?;
            app.manage(Arc::new(AppState {
                db: Mutex::new(db),
                cancel_scan: AtomicBool::new(false),
            }));
            Ok(())
        })
        .invoke_handler(tauri::generate_handler![
            commands::add_library,
            commands::list_libraries,
            commands::scan_all_libraries,
            commands::cancel_scan,
            commands::search_audio,
            commands::get_audio_detail,
            commands::list_tags,
            commands::create_tag,
            commands::delete_tag,
            commands::assign_tag_to_audio,
            commands::remove_tag_from_audio,
            commands::toggle_favorite,
            commands::get_or_create_waveform,
            commands::play_audio,
            commands::export_tags
        ])
        .run(tauri::generate_context!())
        .expect("error while running SFXhome");
}

fn main() {
    run();
}
