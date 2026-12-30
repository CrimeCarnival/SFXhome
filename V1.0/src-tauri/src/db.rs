use std::path::{Path, PathBuf};

use anyhow::{Context, Result};
use chrono::Utc;
use rusqlite::{params, Connection, OptionalExtension};

use crate::models::{AudioFile, AudioMetadata, Library, SearchResult, Tag, Waveform};

pub struct Database {
    conn: Connection,
    export_dir: PathBuf,
}

impl Database {
    pub fn open(path: PathBuf) -> Result<Self> {
        let export_dir = path
            .parent()
            .map(Path::to_path_buf)
            .unwrap_or_else(|| PathBuf::from("."));
        let conn = Connection::open(path)?;
        conn.pragma_update(None, "journal_mode", "WAL")?;
        conn.pragma_update(None, "synchronous", "NORMAL")?;
        conn.pragma_update(None, "foreign_keys", "ON")?;
        let db = Self { conn, export_dir };
        db.migrate()?;
        Ok(db)
    }

    fn migrate(&self) -> Result<()> {
        self.conn.execute_batch(
            r#"
            CREATE TABLE IF NOT EXISTS libraries (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              name TEXT NOT NULL,
              path TEXT NOT NULL UNIQUE,
              created_at TEXT NOT NULL,
              last_scanned_at TEXT
            );

            CREATE TABLE IF NOT EXISTS audio_files (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              library_id INTEGER NOT NULL REFERENCES libraries(id) ON DELETE CASCADE,
              path TEXT NOT NULL UNIQUE,
              name TEXT NOT NULL,
              format TEXT NOT NULL,
              size_bytes INTEGER NOT NULL,
              modified_at INTEGER NOT NULL,
              duration_seconds REAL,
              sample_rate INTEGER,
              channels INTEGER,
              status TEXT NOT NULL DEFAULT 'available',
              indexed_at TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_audio_name ON audio_files(name);
            CREATE INDEX IF NOT EXISTS idx_audio_format ON audio_files(format);
            CREATE INDEX IF NOT EXISTS idx_audio_status ON audio_files(status);
            CREATE INDEX IF NOT EXISTS idx_audio_library ON audio_files(library_id);

            CREATE TABLE IF NOT EXISTS tags (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              name TEXT NOT NULL UNIQUE,
              color TEXT NOT NULL,
              created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS audio_tags (
              audio_id INTEGER NOT NULL REFERENCES audio_files(id) ON DELETE CASCADE,
              tag_id INTEGER NOT NULL REFERENCES tags(id) ON DELETE CASCADE,
              PRIMARY KEY(audio_id, tag_id)
            );

            CREATE INDEX IF NOT EXISTS idx_audio_tags_tag ON audio_tags(tag_id);

            CREATE TABLE IF NOT EXISTS favorites (
              audio_id INTEGER PRIMARY KEY REFERENCES audio_files(id) ON DELETE CASCADE,
              created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS waveform_cache (
              audio_id INTEGER PRIMARY KEY REFERENCES audio_files(id) ON DELETE CASCADE,
              peaks_json TEXT NOT NULL,
              version INTEGER NOT NULL,
              generated_at TEXT NOT NULL
            );
            "#,
        )?;
        Ok(())
    }

    pub fn add_library(&self, name: &str, path: &str) -> Result<Library> {
        let now = Utc::now().to_rfc3339();
        let display_name = if name.trim().is_empty() {
            Path::new(path)
                .file_name()
                .and_then(|value| value.to_str())
                .unwrap_or(path)
                .to_string()
        } else {
            name.trim().to_string()
        };
        self.conn.execute(
            r#"
            INSERT INTO libraries (name, path, created_at)
            VALUES (?1, ?2, ?3)
            ON CONFLICT(path) DO UPDATE SET name = excluded.name
            "#,
            params![display_name, path, now],
        )?;
        self.library_by_path(path)
    }

    pub fn list_libraries(&self) -> Result<Vec<Library>> {
        let mut stmt = self.conn.prepare(
            "SELECT id, name, path, created_at, last_scanned_at FROM libraries ORDER BY name",
        )?;
        let rows = stmt.query_map([], map_library)?;
        rows.collect::<rusqlite::Result<Vec<_>>>().map_err(Into::into)
    }

    fn library_by_path(&self, path: &str) -> Result<Library> {
        self.conn
            .query_row(
                "SELECT id, name, path, created_at, last_scanned_at FROM libraries WHERE path = ?1",
                params![path],
                map_library,
            )
            .map_err(Into::into)
    }

    pub fn mark_library_scanned(&self, library_id: i64) -> Result<()> {
        self.conn.execute(
            "UPDATE libraries SET last_scanned_at = ?1 WHERE id = ?2",
            params![Utc::now().to_rfc3339(), library_id],
        )?;
        Ok(())
    }

    pub fn upsert_audio(
        &self,
        library_id: i64,
        path: &str,
        name: &str,
        format: &str,
        size_bytes: i64,
        modified_at: i64,
        metadata: AudioMetadata,
    ) -> Result<bool> {
        let existing = self
            .conn
            .query_row(
                "SELECT size_bytes, modified_at FROM audio_files WHERE path = ?1",
                params![path],
                |row| Ok((row.get::<_, i64>(0)?, row.get::<_, i64>(1)?)),
            )
            .optional()?;
        let is_new = existing.is_none();
        let changed = existing
            .map(|(old_size, old_modified)| old_size != size_bytes || old_modified != modified_at)
            .unwrap_or(true);
        self.conn.execute(
            r#"
            INSERT INTO audio_files
              (library_id, path, name, format, size_bytes, modified_at, duration_seconds, sample_rate, channels, status, indexed_at)
            VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9, 'available', ?10)
            ON CONFLICT(path) DO UPDATE SET
              library_id = excluded.library_id,
              name = excluded.name,
              format = excluded.format,
              size_bytes = excluded.size_bytes,
              modified_at = excluded.modified_at,
              duration_seconds = excluded.duration_seconds,
              sample_rate = excluded.sample_rate,
              channels = excluded.channels,
              status = 'available',
              indexed_at = excluded.indexed_at
            "#,
            params![
                library_id,
                path,
                name,
                format,
                size_bytes,
                modified_at,
                metadata.duration_seconds,
                metadata.sample_rate,
                metadata.channels,
                Utc::now().to_rfc3339()
            ],
        )?;
        if changed {
            self.conn.execute("DELETE FROM waveform_cache WHERE audio_id = (SELECT id FROM audio_files WHERE path = ?1)", params![path])?;
        }
        Ok(is_new)
    }

    pub fn mark_missing_not_seen(&self, library_id: i64, seen_paths: &[String]) -> Result<usize> {
        let tx = self.conn.unchecked_transaction()?;
        tx.execute(
            "CREATE TEMP TABLE IF NOT EXISTS current_scan_paths (path TEXT PRIMARY KEY)",
            [],
        )?;
        tx.execute("DELETE FROM current_scan_paths", [])?;
        {
            let mut stmt = tx.prepare("INSERT OR IGNORE INTO current_scan_paths(path) VALUES (?1)")?;
            for path in seen_paths {
                stmt.execute(params![path])?;
            }
        }
        let changed = tx.execute(
            r#"
            UPDATE audio_files
            SET status = 'missing'
            WHERE library_id = ?1
              AND status != 'missing'
              AND path NOT IN (SELECT path FROM current_scan_paths)
            "#,
            params![library_id],
        )?;
        tx.commit()?;
        Ok(changed)
    }

    pub fn search_audio(
        &self,
        query: &str,
        tag_id: Option<i64>,
        favorite_only: bool,
        limit: i64,
        offset: i64,
    ) -> Result<SearchResult> {
        let like = format!("%{}%", query.trim());
        let sql =
            r#"
            SELECT af.id, af.library_id, af.path, af.name, af.format, af.size_bytes, af.modified_at,
                   af.duration_seconds, af.sample_rate, af.channels, af.status,
                   EXISTS(SELECT 1 FROM favorites f WHERE f.audio_id = af.id) AS is_favorite
            FROM audio_files af
            WHERE (?1 = '%%' OR af.name LIKE ?1 OR af.path LIKE ?1 OR EXISTS (
              SELECT 1 FROM audio_tags at
              JOIN tags t ON t.id = at.tag_id
              WHERE at.audio_id = af.id AND t.name LIKE ?1
            ))
            AND (?2 IS NULL OR EXISTS (SELECT 1 FROM audio_tags at WHERE at.audio_id = af.id AND at.tag_id = ?2))
            AND (?3 = 0 OR EXISTS (SELECT 1 FROM favorites f WHERE f.audio_id = af.id))
            ORDER BY af.name COLLATE NOCASE
            LIMIT ?4 OFFSET ?5
            "#;
        let total_sql =
            r#"
            SELECT COUNT(*)
            FROM audio_files af
            WHERE (?1 = '%%' OR af.name LIKE ?1 OR af.path LIKE ?1 OR EXISTS (
              SELECT 1 FROM audio_tags at
              JOIN tags t ON t.id = at.tag_id
              WHERE at.audio_id = af.id AND t.name LIKE ?1
            ))
            AND (?2 IS NULL OR EXISTS (SELECT 1 FROM audio_tags at WHERE at.audio_id = af.id AND at.tag_id = ?2))
            AND (?3 = 0 OR EXISTS (SELECT 1 FROM favorites f WHERE f.audio_id = af.id))
            "#;
        let favorite_flag = if favorite_only { 1 } else { 0 };
        let total = self.conn.query_row(
            total_sql,
            params![like, tag_id, favorite_flag],
            |row| row.get::<_, i64>(0),
        )?;
        let mut stmt = self.conn.prepare(sql)?;
        let rows = stmt.query_map(params![like, tag_id, favorite_flag, limit, offset], |row| {
            Ok(AudioFile {
                id: row.get(0)?,
                library_id: row.get(1)?,
                path: row.get(2)?,
                name: row.get(3)?,
                format: row.get(4)?,
                size_bytes: row.get(5)?,
                modified_at: row.get(6)?,
                duration_seconds: row.get(7)?,
                sample_rate: row.get(8)?,
                channels: row.get(9)?,
                status: row.get(10)?,
                is_favorite: row.get::<_, i64>(11)? == 1,
                tags: Vec::new(),
            })
        })?;
        let mut items = rows.collect::<rusqlite::Result<Vec<_>>>()?;
        for item in &mut items {
            item.tags = self.tags_for_audio(item.id)?;
        }
        Ok(SearchResult { items, total })
    }

    pub fn audio_detail(&self, id: i64) -> Result<AudioFile> {
        let mut file = self.conn.query_row(
            r#"
            SELECT af.id, af.library_id, af.path, af.name, af.format, af.size_bytes, af.modified_at,
                   af.duration_seconds, af.sample_rate, af.channels, af.status,
                   EXISTS(SELECT 1 FROM favorites f WHERE f.audio_id = af.id) AS is_favorite
            FROM audio_files af
            WHERE af.id = ?1
            "#,
            params![id],
            |row| {
                Ok(AudioFile {
                    id: row.get(0)?,
                    library_id: row.get(1)?,
                    path: row.get(2)?,
                    name: row.get(3)?,
                    format: row.get(4)?,
                    size_bytes: row.get(5)?,
                    modified_at: row.get(6)?,
                    duration_seconds: row.get(7)?,
                    sample_rate: row.get(8)?,
                    channels: row.get(9)?,
                    status: row.get(10)?,
                    is_favorite: row.get::<_, i64>(11)? == 1,
                    tags: Vec::new(),
                })
            },
        )?;
        file.tags = self.tags_for_audio(id)?;
        Ok(file)
    }

    pub fn list_tags(&self) -> Result<Vec<Tag>> {
        let mut stmt = self
            .conn
            .prepare("SELECT id, name, color, created_at FROM tags ORDER BY name COLLATE NOCASE")?;
        let rows = stmt.query_map([], map_tag)?;
        rows.collect::<rusqlite::Result<Vec<_>>>().map_err(Into::into)
    }

    pub fn create_tag(&self, name: &str, color: &str) -> Result<Tag> {
        self.conn.execute(
            "INSERT INTO tags(name, color, created_at) VALUES (?1, ?2, ?3) ON CONFLICT(name) DO UPDATE SET color = excluded.color",
            params![name.trim(), color, Utc::now().to_rfc3339()],
        )?;
        self.conn
            .query_row(
                "SELECT id, name, color, created_at FROM tags WHERE name = ?1",
                params![name.trim()],
                map_tag,
            )
            .map_err(Into::into)
    }

    pub fn delete_tag(&self, id: i64) -> Result<()> {
        self.conn.execute("DELETE FROM tags WHERE id = ?1", params![id])?;
        Ok(())
    }

    pub fn assign_tag_to_audio(&self, audio_ids: &[i64], tag_id: i64) -> Result<()> {
        let tx = self.conn.unchecked_transaction()?;
        {
            let mut stmt =
                tx.prepare("INSERT OR IGNORE INTO audio_tags(audio_id, tag_id) VALUES (?1, ?2)")?;
            for audio_id in audio_ids {
                stmt.execute(params![audio_id, tag_id])?;
            }
        }
        tx.commit()?;
        Ok(())
    }

    pub fn remove_tag_from_audio(&self, audio_id: i64, tag_id: i64) -> Result<()> {
        self.conn.execute(
            "DELETE FROM audio_tags WHERE audio_id = ?1 AND tag_id = ?2",
            params![audio_id, tag_id],
        )?;
        Ok(())
    }

    pub fn toggle_favorite(&self, audio_id: i64) -> Result<bool> {
        let exists = self
            .conn
            .query_row(
                "SELECT 1 FROM favorites WHERE audio_id = ?1",
                params![audio_id],
                |_| Ok(()),
            )
            .optional()?
            .is_some();
        if exists {
            self.conn
                .execute("DELETE FROM favorites WHERE audio_id = ?1", params![audio_id])?;
            Ok(false)
        } else {
            self.conn.execute(
                "INSERT INTO favorites(audio_id, created_at) VALUES (?1, ?2)",
                params![audio_id, Utc::now().to_rfc3339()],
            )?;
            Ok(true)
        }
    }

    pub fn cached_waveform(&self, audio_id: i64) -> Result<Option<Waveform>> {
        let peaks = self
            .conn
            .query_row(
                "SELECT peaks_json FROM waveform_cache WHERE audio_id = ?1 AND version = 1",
                params![audio_id],
                |row| row.get::<_, String>(0),
            )
            .optional()?;
        Ok(peaks
            .map(|json| serde_json::from_str::<Vec<f32>>(&json))
            .transpose()?
            .map(|peaks| Waveform { audio_id, peaks }))
    }

    pub fn save_waveform(&self, waveform: &Waveform) -> Result<()> {
        self.conn.execute(
            r#"
            INSERT INTO waveform_cache(audio_id, peaks_json, version, generated_at)
            VALUES (?1, ?2, 1, ?3)
            ON CONFLICT(audio_id) DO UPDATE SET
              peaks_json = excluded.peaks_json,
              version = excluded.version,
              generated_at = excluded.generated_at
            "#,
            params![
                waveform.audio_id,
                serde_json::to_string(&waveform.peaks)?,
                Utc::now().to_rfc3339()
            ],
        )?;
        Ok(())
    }

    pub fn export_tags(&self) -> Result<PathBuf> {
        let mut rows = self.conn.prepare(
            r#"
            SELECT af.path, t.name, t.color
            FROM audio_tags at
            JOIN audio_files af ON af.id = at.audio_id
            JOIN tags t ON t.id = at.tag_id
            ORDER BY af.path, t.name
            "#,
        )?;
        let values = rows
            .query_map([], |row| {
                Ok(serde_json::json!({
                    "path": row.get::<_, String>(0)?,
                    "tag": row.get::<_, String>(1)?,
                    "color": row.get::<_, String>(2)?,
                }))
            })?
            .collect::<rusqlite::Result<Vec<_>>>()?;
        let path = self.export_dir.join("sfxhome-tags-export.json");
        std::fs::write(&path, serde_json::to_string_pretty(&values)?)
            .with_context(|| format!("Cannot write export file {}", path.display()))?;
        Ok(path)
    }

    fn tags_for_audio(&self, audio_id: i64) -> Result<Vec<Tag>> {
        let mut stmt = self.conn.prepare(
            r#"
            SELECT t.id, t.name, t.color, t.created_at
            FROM tags t
            JOIN audio_tags at ON at.tag_id = t.id
            WHERE at.audio_id = ?1
            ORDER BY t.name COLLATE NOCASE
            "#,
        )?;
        let rows = stmt.query_map(params![audio_id], map_tag)?;
        rows.collect::<rusqlite::Result<Vec<_>>>().map_err(Into::into)
    }
}

fn map_library(row: &rusqlite::Row<'_>) -> rusqlite::Result<Library> {
    Ok(Library {
        id: row.get(0)?,
        name: row.get(1)?,
        path: row.get(2)?,
        created_at: row.get(3)?,
        last_scanned_at: row.get(4)?,
    })
}

fn map_tag(row: &rusqlite::Row<'_>) -> rusqlite::Result<Tag> {
    Ok(Tag {
        id: row.get(0)?,
        name: row.get(1)?,
        color: row.get(2)?,
        created_at: row.get(3)?,
    })
}
