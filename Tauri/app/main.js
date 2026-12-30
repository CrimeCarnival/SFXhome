const PAGE_SIZE = 100;
const state = {
  libraries: [],
  tags: [],
  files: [],
  selectedId: null,
  activeTagId: null,
  page: 0,
  total: 0,
  query: "",
  favoriteOnly: false,
  activeAudio: null,
  waveformCache: new Map(),
  waveformRunId: 0
};

const $ = (id) => document.getElementById(id);
const tauriInvoke = window.__TAURI__?.core?.invoke;

async function invoke(command, payload = {}) {
  if (tauriInvoke) return tauriInvoke(command, payload);
  return mockInvoke(command, payload);
}

function debounce(fn, wait = 180) {
  let timer = 0;
  return (...args) => {
    clearTimeout(timer);
    timer = setTimeout(() => fn(...args), wait);
  };
}

function formatBytes(bytes) {
  if (!bytes) return "-";
  const units = ["B", "KB", "MB", "GB"];
  let value = bytes;
  let index = 0;
  while (value >= 1024 && index < units.length - 1) {
    value /= 1024;
    index += 1;
  }
  return `${value.toFixed(index ? 1 : 0)} ${units[index]}`;
}

function formatDuration(seconds) {
  if (!seconds && seconds !== 0) return "-";
  const mins = Math.floor(seconds / 60);
  const secs = Math.floor(seconds % 60).toString().padStart(2, "0");
  return `${mins}:${secs}`;
}

async function refreshAll() {
  const [libraries, tags] = await Promise.all([invoke("list_libraries"), invoke("list_tags")]);
  state.libraries = libraries;
  state.tags = tags;
  renderLibraries();
  renderTags();
  renderTagSelect();
  await searchFiles();
}

async function searchFiles() {
  const result = await invoke("search_audio", {
    query: state.query,
    tagId: state.activeTagId,
    favoriteOnly: state.favoriteOnly,
    limit: PAGE_SIZE,
    offset: state.page * PAGE_SIZE
  });
  state.files = result.items;
  state.total = result.total;
  renderAudioList();
}

function renderLibraries() {
  const list = $("libraryList");
  list.innerHTML = "";
  if (!state.libraries.length) {
    list.innerHTML = '<span class="status-line">还没有索引目录</span>';
    return;
  }
  for (const library of state.libraries) {
    const item = document.createElement("span");
    item.className = "library-item";
    item.title = library.path;
    item.textContent = library.name || library.path;
    list.appendChild(item);
  }
}

function renderTags() {
  const list = $("tagList");
  list.innerHTML = "";
  for (const tag of state.tags) {
    const pill = document.createElement("button");
    pill.type = "button";
    pill.className = `tag-pill${state.activeTagId === tag.id ? " active" : ""}`;
    pill.style.borderColor = tag.color;
    pill.textContent = tag.name;
    pill.addEventListener("click", () => {
      state.activeTagId = state.activeTagId === tag.id ? null : tag.id;
      state.page = 0;
      renderTags();
      searchFiles();
    });
    list.appendChild(pill);
  }
}

function renderTagSelect() {
  const select = $("assignTagSelect");
  select.innerHTML = "";
  for (const tag of state.tags) {
    const option = document.createElement("option");
    option.value = tag.id;
    option.textContent = tag.name;
    select.appendChild(option);
  }
}

function renderAudioList() {
  state.waveformRunId += 1;
  const runId = state.waveformRunId;
  $("resultCount").textContent = `${state.total.toLocaleString()} 个音频`;
  $("pageLabel").textContent = `${state.page + 1} / ${Math.max(1, Math.ceil(state.total / PAGE_SIZE))}`;
  $("prevPage").disabled = state.page === 0;
  $("nextPage").disabled = (state.page + 1) * PAGE_SIZE >= state.total;

  const list = $("audioList");
  list.innerHTML = "";
  for (const file of state.files) {
    const row = document.createElement("div");
    row.className = `audio-row${state.selectedId === file.id ? " selected" : ""}`;
    row.innerHTML = `
      <span class="favorite-mark">${file.is_favorite ? "★" : "☆"}</span>
      <div class="audio-main">
        <div class="name">${escapeHtml(file.name)}</div>
        <div class="path">${escapeHtml(file.path)}</div>
      </div>
      <canvas class="row-waveform" width="260" height="48" data-audio-id="${file.id}"></canvas>
      <span class="badge">${escapeHtml(file.format)}</span>
      <span class="duration">${formatDuration(file.duration_seconds)}</span>
    `;
    row.addEventListener("click", () => selectFile(file.id));
    list.appendChild(row);
    drawMiniWaveform(row.querySelector(".row-waveform"), state.waveformCache.get(file.id) || []);
  }
  hydrateListWaveforms(runId);
}

async function hydrateListWaveforms(runId) {
  for (const file of state.files) {
    if (runId !== state.waveformRunId) return;
    if (!state.waveformCache.has(file.id)) {
      try {
        const waveform = await invoke("get_or_create_waveform", { audioId: file.id });
        state.waveformCache.set(file.id, waveform.peaks || []);
      } catch {
        state.waveformCache.set(file.id, []);
      }
    }
    const canvas = document.querySelector(`.row-waveform[data-audio-id="${file.id}"]`);
    if (canvas) drawMiniWaveform(canvas, state.waveformCache.get(file.id) || []);
    await waitForIdle();
  }
}

function waitForIdle() {
  return new Promise((resolve) => {
    if ("requestIdleCallback" in window) {
      window.requestIdleCallback(resolve, { timeout: 80 });
    } else {
      setTimeout(resolve, 16);
    }
  });
}

async function selectFile(id) {
  state.selectedId = id;
  renderAudioList();
  const file = await invoke("get_audio_detail", { id });
  $("emptyDetail").classList.add("hidden");
  $("detailPanel").classList.remove("hidden");
  $("detailName").textContent = file.name;
  $("detailPath").textContent = file.path;
  $("favoriteButton").textContent = file.is_favorite ? "★" : "☆";
  $("metaFormat").textContent = file.format;
  $("metaDuration").textContent = formatDuration(file.duration_seconds);
  $("metaSampleRate").textContent = file.sample_rate ? `${file.sample_rate} Hz` : "-";
  $("metaChannels").textContent = file.channels ?? "-";
  $("metaSize").textContent = formatBytes(file.size_bytes);
  $("metaStatus").textContent = file.status === "missing" ? "丢失" : "可用";
  $("playerTitle").textContent = file.name;
  $("playerPath").textContent = file.path;
  $("playerTime").textContent = formatDuration(file.duration_seconds);
  renderDetailTags(file.tags);
  drawWaveform([]);
  const waveform = await invoke("get_or_create_waveform", { audioId: id });
  state.waveformCache.set(id, waveform.peaks || []);
  drawWaveform(waveform.peaks || []);
  const rowCanvas = document.querySelector(`.row-waveform[data-audio-id="${id}"]`);
  if (rowCanvas) drawMiniWaveform(rowCanvas, waveform.peaks || []);
}

function renderDetailTags(tags) {
  const list = $("detailTags");
  list.innerHTML = "";
  for (const tag of tags) {
    const pill = document.createElement("button");
    pill.type = "button";
    pill.className = "tag-pill";
    pill.style.borderColor = tag.color;
    pill.textContent = `${tag.name} ×`;
    pill.addEventListener("click", async () => {
      await invoke("remove_tag_from_audio", { audioId: state.selectedId, tagId: tag.id });
      await selectFile(state.selectedId);
      await searchFiles();
    });
    list.appendChild(pill);
  }
}

function drawWaveform(peaks) {
  const canvas = $("waveform");
  drawWaveformOnCanvas(canvas, peaks, {
    background: "#111827",
    stroke: "#58a6ff",
    lineWidth: 1
  });
}

function drawMiniWaveform(canvas, peaks) {
  drawWaveformOnCanvas(canvas, peaks, {
    background: "#eef4ff",
    stroke: "#2368c4",
    lineWidth: 1
  });
}

function drawWaveformOnCanvas(canvas, peaks, options) {
  if (!canvas) return;
  const ctx = canvas.getContext("2d");
  const width = canvas.width;
  const height = canvas.height;
  ctx.clearRect(0, 0, width, height);
  ctx.fillStyle = options.background;
  ctx.fillRect(0, 0, width, height);
  ctx.strokeStyle = options.stroke;
  ctx.lineWidth = options.lineWidth;
  const mid = height / 2;
  ctx.beginPath();
  if (!peaks.length) {
    ctx.moveTo(0, mid);
    ctx.lineTo(width, mid);
  } else {
    const step = width / peaks.length;
    peaks.forEach((peak, index) => {
      const x = index * step;
      const amp = Math.max(1, Math.abs(peak) * (height / 2 - 4));
      ctx.moveTo(x, mid - amp);
      ctx.lineTo(x, mid + amp);
    });
  }
  ctx.stroke();
}

function escapeHtml(value) {
  return String(value ?? "").replace(/[&<>"']/g, (char) => ({
    "&": "&amp;",
    "<": "&lt;",
    ">": "&gt;",
    '"': "&quot;",
    "'": "&#039;"
  })[char]);
}

function bindEvents() {
  $("libraryForm").addEventListener("submit", async (event) => {
    event.preventDefault();
    const path = $("libraryPath").value.trim();
    if (!path) return;
    await invoke("add_library", { name: $("libraryName").value.trim(), path });
    $("libraryName").value = "";
    $("libraryPath").value = "";
    await refreshAll();
  });

  $("tagForm").addEventListener("submit", async (event) => {
    event.preventDefault();
    const name = $("tagName").value.trim();
    if (!name) return;
    await invoke("create_tag", { name, color: $("tagColor").value });
    $("tagName").value = "";
    await refreshAll();
  });

  $("searchInput").addEventListener("input", debounce((event) => {
    state.query = event.target.value.trim();
    state.page = 0;
    searchFiles();
  }));

  $("favoriteOnly").addEventListener("change", (event) => {
    state.favoriteOnly = event.target.checked;
    state.page = 0;
    searchFiles();
  });

  $("prevPage").addEventListener("click", () => {
    state.page = Math.max(0, state.page - 1);
    searchFiles();
  });
  $("nextPage").addEventListener("click", () => {
    state.page += 1;
    searchFiles();
  });

  $("scanButton").addEventListener("click", async () => {
    $("scanStatus").textContent = "扫描中...";
    const result = await invoke("scan_all_libraries");
    $("scanStatus").textContent = `完成：新增 ${result.added}，更新 ${result.updated}，丢失 ${result.missing}，错误 ${result.errors}`;
    await searchFiles();
  });

  $("cancelScanButton").addEventListener("click", async () => {
    await invoke("cancel_scan");
    $("scanStatus").textContent = "已请求取消扫描";
  });

  $("favoriteButton").addEventListener("click", async () => {
    if (!state.selectedId) return;
    await invoke("toggle_favorite", { audioId: state.selectedId });
    await selectFile(state.selectedId);
    await searchFiles();
  });

  $("assignTagButton").addEventListener("click", async () => {
    const tagId = Number($("assignTagSelect").value);
    if (!state.selectedId || !tagId) return;
    await invoke("assign_tag_to_audio", { audioIds: [state.selectedId], tagId });
    await selectFile(state.selectedId);
    await searchFiles();
  });

  $("playButton").addEventListener("click", async () => {
    if (!state.selectedId) return;
    const result = await invoke("play_audio", { audioId: state.selectedId });
    const convertFileSrc = window.__TAURI__?.core?.convertFileSrc || window.__TAURI__?.convertFileSrc;
    const url = result.url || (convertFileSrc && result.path ? convertFileSrc(result.path) : "");
    if (url) {
      state.activeAudio?.pause();
      state.activeAudio = new Audio(url);
      await state.activeAudio.play();
    }
  });
  $("pauseButton").addEventListener("click", () => state.activeAudio?.pause());
  $("stopButton").addEventListener("click", () => {
    if (!state.activeAudio) return;
    state.activeAudio.pause();
    state.activeAudio.currentTime = 0;
  });

  $("exportButton").addEventListener("click", async () => {
    const result = await invoke("export_tags");
    alert(`已导出：${result.path}`);
  });
}

const mockDb = {
  libraries: [],
  tags: [],
  files: []
};

async function mockInvoke(command, payload) {
  switch (command) {
    case "list_libraries":
      return mockDb.libraries;
    case "add_library": {
      mockDb.libraries.push({ id: Date.now(), name: payload.name || payload.path, path: payload.path });
      return mockDb.libraries.at(-1);
    }
    case "list_tags":
      return mockDb.tags;
    case "create_tag": {
      mockDb.tags.push({ id: Date.now(), name: payload.name, color: payload.color });
      return mockDb.tags.at(-1);
    }
    case "search_audio":
      return { items: mockDb.files, total: mockDb.files.length };
    case "scan_all_libraries":
      mockDb.files = Array.from({ length: 12 }, (_, index) => ({
        id: index + 1,
        name: `demo-hit-${index + 1}.wav`,
        path: `D:\\SFX\\demo-hit-${index + 1}.wav`,
        format: "wav",
        duration_seconds: 1.2 + index,
        size_bytes: 240000 + index,
        is_favorite: false,
        status: "available",
        tags: []
      }));
      return { added: 12, updated: 0, missing: 0, errors: 0 };
    case "get_audio_detail":
      return { ...mockDb.files.find((file) => file.id === payload.id), sample_rate: 48000, channels: 2, tags: [] };
    case "get_or_create_waveform":
      return {
        peaks: Array.from({ length: 180 }, (_, i) => Math.abs(Math.sin((i + payload.audioId) / 8)) * (0.25 + Math.random() * 0.75))
      };
    case "toggle_favorite": {
      const file = mockDb.files.find((item) => item.id === payload.audioId);
      file.is_favorite = !file.is_favorite;
      return file.is_favorite;
    }
    case "assign_tag_to_audio":
    case "remove_tag_from_audio":
    case "cancel_scan":
      return true;
    case "play_audio":
      return { url: "" };
    case "export_tags":
      return { path: "mock-export.json" };
    default:
      throw new Error(`Unknown command: ${command}`);
  }
}

bindEvents();
refreshAll().catch((error) => {
  console.error(error);
  $("scanStatus").textContent = error.message || String(error);
});
