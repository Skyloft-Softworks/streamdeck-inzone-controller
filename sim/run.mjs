// Runs the plugin (simulator build, under mono) against a pretend Stream Deck app and headset, and
// checks what each key shows and what goes over the wire.
// Usage: NODE_PATH=<folder with ws> node sim/run.mjs [picture folder]
import { createRequire } from "node:module";
import { spawn } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";

const require = createRequire(path.join(process.env.NODE_PATH ?? ".", "x.js"));
const { WebSocketServer } = require("ws");
const root = path.dirname(path.dirname(fileURLToPath(import.meta.url)));
const fixtures = path.join(root, "tests/fixtures");
const pictures = process.argv[2];

const dir = fs.mkdtempSync(path.join(os.tmpdir(), "inzone-sim-"));
const app = path.join(dir, "AppData");
fs.mkdirSync(path.join(app, "APO"), { recursive: true });
fs.mkdirSync(path.join(app, "VirtualizeUser"));
fs.mkdirSync(path.join(dir, "ProgramData"));
const GAME = path.join(app, "APO/{45e94b2d-7517-4f00-b4a4-b94841297676}.yaml");
const MIC = path.join(app, "APO/{620a900f-2acb-4bfc-b74b-c6de81ff3b79}.yaml");
fs.copyFileSync(path.join(fixtures, "game-fps1-high.yaml"), GAME);
fs.copyFileSync(path.join(fixtures, "mic-autogain.yaml"), MIC);
const profiles = JSON.parse(fs.readFileSync(path.join(fixtures, "SoundProfile.json"), "utf8").replace(/^\uFEFF/, ""));
profiles.push({ ...profiles[0], ProfileID: "two", ProfileName: "Music <3", EQPreset: "MUSIC_VIDEO", DynamicRangeCompression: "OFF", Surround: true });
fs.writeFileSync(path.join(app, "SoundProfile.json"), "\uFEFF" + JSON.stringify(profiles, null, 2));
for (const f of ["personalized_hrtf.hki", "WF-G700N_A.ba"]) fs.writeFileSync(path.join(app, "VirtualizeUser", f), "");

const world = { usb: true, headset: true, bluetooth: false, hub: false, product: "0EC2", model: 4, silent: [] };
const setWorld = (change) => { Object.assign(world, change); fs.writeFileSync(path.join(dir, "world.json"), JSON.stringify(world)); };
setWorld({});

let plugin, socket, passed = 0;
const failures = [], images = {}, alerts = {}, settings = {}, counts = {};
let panel;
const server = new WebSocketServer({ port: 0, host: "127.0.0.1" });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const send = (m) => socket.send(JSON.stringify(m));
const wire = () => fs.existsSync(path.join(dir, "wire.log")) ? fs.readFileSync(path.join(dir, "wire.log"), "utf8").trim().split("\n") : [];
const sets = (id) => wire().filter((l) => l.startsWith("TX") && l.split(" ")[8] === id && l.split(" ")[9] === "02").map((l) => l.split(" ").slice(12, -1).join(" "));
const texts = (key) => [...(images[key] ?? "").matchAll(/<text[^>]*>(.*?)<\/text>/g)].map((m) => m[1].replace(/<[^>]*>/g, "")).join(" | ");

async function check(name, test, timeout = 6000) {
  const end = Date.now() + timeout;
  let value;
  do {
    value = test();
    if (value === true) { passed++; return; }
    await sleep(40);
  } while (Date.now() < end);
  failures.push(name);
  console.log(`FAIL ${name}: ${JSON.stringify(value)}`);
}
const shows = (key, text, timeout) => check(`${key} shows "${text}"`, () => texts(key) === text || texts(key), timeout);
const event = (event, key, extra = {}) => send({ event, action: `com.skyloftsoftworks.inzone-controller.${key.split(":")[0]}`, context: key, device: "d", payload: { settings: settings[key] ?? {}, controller: "Keypad", ...extra } });
const add = (key, s) => { settings[key] = { device: "buds", ...s }; event("willAppear", key); };
const press = async (key, hold = 30) => { event("keyDown", key); await sleep(hold); event("keyUp", key); };
const picture = (name) => { if (pictures) { fs.mkdirSync(pictures, { recursive: true }); fs.writeFileSync(path.join(pictures, `${name}.json`), JSON.stringify(images)); } };

server.on("connection", (s) => {
  s.on("message", (raw) => {
    const m = JSON.parse(raw);
    if (m.event === "registerPlugin") { socket = s; return; }
    if (m.event === "setImage") {
      images[m.context] = Buffer.from(m.payload.image.split("base64,")[1], "base64").toString();
      counts[m.context] = (counts[m.context] ?? 0) + 1;
    } else if (m.event === "showAlert") alerts[m.context] = (alerts[m.context] ?? 0) + 1;
    else if (m.event === "setSettings") { settings[m.context] = m.payload; }
    else if (m.event === "sendToPropertyInspector") panel = m.payload;
  });
});
await new Promise((r) => server.once("listening", r));
plugin = spawn("mono", [path.join(root, "src/bin/Simulator/inzone-deck.exe"), "-port", server.address().port, "-pluginUUID", "P", "-registerEvent", "registerPlugin", "-info", "{}"],
  { env: { ...process.env, INZONE_SIM: dir }, stdio: "inherit" });
await check("the plugin registers", () => !!socket);

try {
  for (const [key, s] of Object.entries({
    "profile:cycle": { mode: "cycle" }, "profile:two": { mode: "select", profile: "two" },
    "equalizer:cycle": { mode: "cycle" }, "equalizer:FPS2": { mode: "FPS2" }, "equalizer:BASS": { mode: "BASS_BOOST" }, "equalizer:RPG": { mode: "IMMERSION_FLAT" },
    "drc:cycle": { mode: "cycle" }, "drc:LOW": { mode: "LOW" },
    "volume:up": { mode: "up", step: "3" }, "volume:down": { mode: "down", step: "1" }, "volume:show": { mode: "show" },
    "balance:game": { mode: "game" }, "balance:chat": { mode: "chat" }, "balance:center": { mode: "center" },
    "spatial:toggle": { mode: "toggle" }, "micvolume:up": { mode: "up" }, "micvolume:down": { mode: "down" }, "autogain:toggle": { mode: "toggle" },
    "noise:cycle": { mode: "cycle" }, "noise:nc": { mode: "nc" }, "noise:ambient": { mode: "ambient" }, "noise:off": { mode: "off" },
    "ambientlevel:up": { mode: "up" }, "ambientlevel:down": { mode: "down" }, "focus:toggle": { mode: "toggle" },
    "poweroff:toggle": {}, "guide:toggle": {}, "calls:toggle": {},
    "battery:left": { mode: "left" }, "battery:right": { mode: "right" }, "battery:case": { mode: "case" }, "battery:lowest": { mode: "lowest" },
  })) add(key, s);

  // What a fresh key shows.
  await shows("volume:up", "VOLUME | 63%", 10000);
  await shows("profile:cycle", "PROFILE | Default");
  await shows("profile:two", "PROFILE | Music &lt;3");
  await shows("equalizer:cycle", "EQUALIZER | FPS-1");
  await shows("drc:cycle", "DRC | HIGH");
  await shows("balance:game", "GAME + | CENTER");
  await shows("spatial:toggle", "SPATIAL | OFF");
  await shows("micvolume:up", "MIC | 80%");
  await shows("autogain:toggle", "AUTO GAIN | ON");
  await shows("noise:cycle", "NOISE | CANCELLING");
  await shows("ambientlevel:up", "AMBIENT | 50%");
  await shows("focus:toggle", "VOICE FOCUS | OFF");
  await shows("poweroff:toggle", "AUTO OFF | ON");
  await shows("guide:toggle", "VOICE GUIDE | ON");
  await shows("calls:toggle", "CALL SWITCH | OFF");
  await shows("battery:left", "LEFT BUD | 62%");
  await shows("battery:right", "RIGHT BUD | 80%");
  await shows("battery:case", "CASE | 0%");
  await shows("battery:lowest", "LEFT BUD | 62%");
  picture("connected");

  // Settings in the headset.
  await press("volume:up"); await shows("volume:show", "VOLUME | 73%");
  await check("volume goes out with the echo byte kept", () => sets("21").at(-1) === "00 16 FF" || sets("21"));
  await press("volume:down", 1500); await sleep(400);
  await check("holding repeats", () => sets("21").length >= 5 || sets("21"));
  const held = sets("21").length; await sleep(700);
  await check("letting go stops it", () => sets("21").length === held);
  await press("balance:chat"); await shows("balance:game", "GAME + | CHAT 1");
  await press("balance:center"); await press("balance:game"); await shows("balance:chat", "CHAT + | GAME 1");
  await check("less than 50 is game", () => sets("22").at(-1) === "28" || sets("22"));
  await press("noise:cycle"); await shows("noise:cycle", "NOISE | AMBIENT");
  await press("noise:cycle"); await shows("noise:cycle", "NOISE | CANCELLING");
  await press("noise:off"); await shows("noise:cycle", "NOISE | OFF");
  await press("noise:cycle"); await shows("noise:cycle", "NOISE | CANCELLING");
  await press("ambientlevel:up"); await shows("ambientlevel:up", "AMBIENT | 60%"); await shows("noise:cycle", "NOISE | AMBIENT");
  await press("focus:toggle"); await shows("focus:toggle", "VOICE FOCUS | ON");
  await check("level and focus travel together", () => sets("41").at(-1) === "02 0C FF 01" || sets("41"));
  await press("noise:off"); await shows("noise:cycle", "NOISE | OFF");
  await press("poweroff:toggle"); await shows("poweroff:toggle", "AUTO OFF | OFF");
  await press("poweroff:toggle"); await check("earbuds power off after 15 minutes", () => sets("81").join() === "00,0F" || sets("81"));
  await press("guide:toggle"); await shows("guide:toggle", "VOICE GUIDE | OFF");
  await press("calls:toggle"); await shows("calls:toggle", "CALL SWITCH | ON");

  // Pressing a Battery key fetches the level at once, long before the regular reading each minute.
  setWorld({ battery: [0, 41, 0, 79, 0, 55] });
  await press("battery:left"); await shows("battery:left", "LEFT BUD | READING", 500);
  await shows("battery:left", "LEFT BUD | 41%", 2000); await shows("battery:right", "RIGHT BUD | 79%", 500); await shows("battery:case", "CASE | 55%", 500);
  setWorld({ silent: ["04"] }); await press("battery:right"); await check("no battery answer raises an alert", () => alerts["battery:right"] === 1 || alerts);
  await shows("battery:right", "RIGHT BUD | 79%"); setWorld({ silent: [] });

  // Settings on the PC.
  await press("micvolume:up"); await shows("micvolume:up", "MIC | 85%");
  await press("equalizer:FPS2"); await shows("equalizer:cycle", "EQUALIZER | FPS-2");
  await press("equalizer:cycle"); await shows("equalizer:cycle", "EQUALIZER | FPS-3");
  await press("equalizer:RPG"); await shows("equalizer:cycle", "EQUALIZER | RPG/ADV");
  await press("drc:cycle"); await shows("drc:cycle", "DRC | LOW");
  await press("drc:cycle"); await shows("drc:cycle", "DRC | OFF");
  await press("drc:cycle"); await shows("drc:cycle", "DRC | HIGH");
  await press("spatial:toggle"); await shows("spatial:toggle", "SPATIAL | ON");
  await press("autogain:toggle"); await shows("autogain:toggle", "AUTO GAIN | OFF");
  await check("auto gain file is what INZONE Hub writes", () => fs.readFileSync(MIC, "utf8") === fs.readFileSync(path.join(fixtures, "mic-plain.yaml"), "utf8"));
  await press("profile:two"); await shows("profile:cycle", "PROFILE | Music &lt;3"); await shows("equalizer:cycle", "EQUALIZER | MUSIC"); await shows("drc:cycle", "DRC | OFF");
  await press("profile:cycle"); await shows("profile:cycle", "PROFILE | Default"); await shows("equalizer:cycle", "EQUALIZER | RPG/ADV");
  // A change made elsewhere, as by INZONE Hub itself.
  fs.writeFileSync(GAME, fs.readFileSync(path.join(fixtures, "game-fps1-high.yaml")));
  await shows("equalizer:cycle", "EQUALIZER | FPS-1");
  picture("changed");

  // The user's own title takes the place of the text there.
  event("titleParametersDidChange", "battery:left", { title: "My left", titleParameters: { showTitle: true, titleAlignment: "top" } });
  await shows("battery:left", "41%");
  await check("and is remembered", () => settings["battery:left"].titleAt === "top");

  // The settings panel.
  send({ event: "propertyInspectorDidAppear", action: "com.skyloftsoftworks.inzone-controller.profile", context: "profile:cycle", device: "d" });
  await check("the panel hears about headsets and profiles", () => panel?.preferred === "buds" && panel.profiles.length === 2 && panel.devices.length === 8 || panel);
  if (pictures) fs.writeFileSync(path.join(pictures, "panel.json"), JSON.stringify(panel));

  // Trouble.
  setWorld({ silent: ["21"] });
  await press("volume:up"); await check("a change the headset ignores raises an alert", () => alerts["volume:up"] === 1 || alerts, 8000);
  setWorld({ silent: [] });
  setWorld({ headset: false }); await shows("volume:up", "VOLUME | Headset off", 9000); await shows("equalizer:cycle", "EQUALIZER | FPS-1");
  await press("battery:left"); await check("a Battery key raises an alert too", () => alerts["battery:left"] === 1 || alerts);
  await press("volume:up"); await check("pressing it then raises an alert", () => alerts["volume:up"] === 2 || alerts);
  await shows("battery:right", "RIGHT BUD | 79% (1m ago)"); await shows("battery:case", "CASE | 55% (1m ago)");
  picture("off");
  setWorld({ headset: true, battery: [0, 41, 0, 255, 255, 55] }); await shows("noise:cycle", "NOISE | OFF", 9000);
  await shows("battery:right", "RIGHT BUD | 79% (1m ago)"); await shows("battery:case", "CASE | 55%");
  setWorld({ battery: [0, 41, 0, 79, 0, 55] }); await press("battery:right"); await shows("battery:right", "RIGHT BUD | 79%");
  setWorld({ usb: false, bluetooth: true }); await shows("noise:cycle", "NOISE | USB only", 9000);
  await shows("volume:up", "VOLUME | 40%"); await shows("battery:lowest", "LEFT BUD | 70%"); await shows("battery:case", "CASE | 55% (1m ago)"); await shows("micvolume:up", "MIC | 60%");
  await press("volume:up"); await shows("volume:up", "VOLUME | 50%");
  await check("Bluetooth uses Windows' volume", () => wire().at(-1) === "WINDOWS VOLUME bluetooth 50" || wire().at(-1));
  setWorld({ bluetoothBattery: 66 }); await press("battery:lowest"); await shows("battery:lowest", "LEFT BUD | 66%", 2500);
  picture("bluetooth");
  setWorld({ bluetooth: false }); await shows("volume:up", "VOLUME | Unplugged", 9000); await shows("equalizer:cycle", "EQUALIZER | Unplugged");
  setWorld({ usb: true }); await shows("noise:cycle", "NOISE | OFF", 9000);
  picture("unplugged");

  // The serial dongle that H9 and H7 share.
  setWorld({ usb: false }); await shows("noise:cycle", "NOISE | Unplugged", 9000);
  for (const [k, d] of [["volume:h9", "h9"], ["volume:h7", "h7"], ["noise:h7", "h7"], ["battery:h7", "h7"], ["poweroff:h7", "h7"]]) add(k, { device: d });
  setWorld({ usb: true, product: "0E53", model: 1 });
  await check("H7 volume is read", () => /^VOLUME \| \d+%$/.test(texts("volume:h7")) || texts("volume:h7"), 20000); await shows("volume:h9", "VOLUME | Unplugged"); await shows("noise:h7", "NOISE | Not on H7");
  await shows("poweroff:h7", "AUTO OFF | 15 MIN"); await shows("battery:h7", "BATTERY | 41%");
  setWorld({ hub: true }); await shows("volume:h7", "VOLUME | Close Hub", 9000);
  setWorld({ hub: false }); await check("H7 volume is read", () => /^VOLUME \| \d+%$/.test(texts("volume:h7")) || texts("volume:h7"), 20000);

  await check("no packet was malformed", () => !wire().some((l) => l.startsWith("BAD")));
  await check("the spent images are few", () => Math.max(...Object.values(counts)) < 60 || counts);
} finally {
  const ended = new Promise((r) => plugin.once("exit", r));
  socket?.terminate();
  await check("the plugin ends with Stream Deck", () => plugin.exitCode !== null, 4000);
  if (plugin.exitCode === null) { plugin.kill(); await ended; }
  server.close();
  console.log(`${passed} passed, ${failures.length} failed. Log and wire trace: ${dir}`);
  process.exitCode = failures.length ? 1 : 0;
}
