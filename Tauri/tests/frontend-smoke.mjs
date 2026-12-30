import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { resolve } from "node:path";

const root = resolve(fileURLToPath(new URL("..", import.meta.url)));
const html = readFileSync(resolve(root, "app/index.html"), "utf8");
const js = readFileSync(resolve(root, "app/main.js"), "utf8");
const css = readFileSync(resolve(root, "app/styles.css"), "utf8");

for (const id of ["libraryForm", "audioList", "waveform", "tagForm", "scanButton"]) {
  if (!html.includes(`id="${id}"`)) {
    throw new Error(`Missing required UI element: ${id}`);
  }
}

for (const command of [
  "add_library",
  "scan_all_libraries",
  "search_audio",
  "get_or_create_waveform",
  "assign_tag_to_audio",
  "export_tags"
]) {
  if (!js.includes(command)) {
    throw new Error(`Missing frontend command usage: ${command}`);
  }
}

if (!css.includes("grid-template-columns")) {
  throw new Error("Expected fixed responsive layout constraints");
}

console.log("frontend smoke check passed");
