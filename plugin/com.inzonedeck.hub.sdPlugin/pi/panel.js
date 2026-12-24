"use strict";

// Matches the Feature flags in Models.cs.
const FEATURE = { volume: 1, balance: 2, noise: 4, poweroff: 8, guide: 16, calls: 32, battery: 64, earbuds: 128 };

const TOGGLE = [["toggle", "Toggle ON / OFF"], ["on", "Always turn ON"], ["off", "Always turn OFF"]];
const steps = (name) => [["up", `${name} up`], ["down", `${name} down`], ["show", "Only show the level"]];
const TO_AMBIENT = { setting: "switchToAmbient", check: "Also switch to Ambient Sound", fallback: true };

// One entry for each action: the choices, the feature the headset needs, and any further fields.
const ACTIONS = {
  profile: {
    modes: [["cycle", "Next profile on each press"], ["select", "Select one profile"]],
    fields: [{ setting: "profile", label: "Profile", options: () => info.profiles.map((p) => [p.id, p.name]), when: (s) => s.mode === "select" }],
    hint: "Make and edit profiles in INZONE Hub. New ones appear here.",
  },
  equalizer: {
    modes: [["cycle", "Next preset on each press"], ["FLAT", "Flat"], ["FPS1", "FPS-1"], ["FPS2", "FPS-2"], ["FPS3", "FPS-3"],
      ["IMMERSION_FLAT", "RPG/Adventure"], ["BASS_BOOST", "Bass Boost"], ["MUSIC_VIDEO", "Music/Video"], ["CUSTOM", "Custom"]],
    hint: "Changes the equalizer of the selected Sound Profile, like in INZONE Hub.",
  },
  drc: { modes: [["cycle", "Switch High / Low / OFF"], ["HIGH", "High"], ["LOW", "Low"], ["OFF", "OFF"]] },
  volume: {
    needs: FEATURE.volume, modes: steps("Volume"),
    fields: [{ setting: "step", label: "Step", fallback: "2", options: () => [["1", "3% (smallest)"], ["2", "7%"], ["3", "10%"], ["6", "20%"]], when: (s) => s.mode !== "show" }],
  },
  balance: {
    needs: FEATURE.balance, modes: [["game", "Towards game"], ["chat", "Towards chat"], ["center", "Back to center"], ["show", "Only show the balance"]],
    fields: [{ setting: "step", label: "Step", fallback: "10", options: () => [["5", "0.5"], ["10", "1"], ["20", "2"]], when: (s) => s.mode === "game" || s.mode === "chat" }],
  },
  spatial: { modes: TOGGLE },
  micvolume: {
    modes: steps("Microphone"),
    fields: [{ setting: "step", label: "Step", fallback: "5", options: () => [["1", "1%"], ["2", "2%"], ["5", "5%"], ["10", "10%"], ["20", "20%"]], when: (s) => s.mode !== "show" }],
  },
  autogain: { modes: TOGGLE },
  noise: { needs: FEATURE.noise, modes: [["cycle", "Switch Noise Cancelling / Ambient Sound"], ["nc", "Noise Cancelling"], ["ambient", "Ambient Sound"], ["off", "OFF"]] },
  ambientlevel: {
    needs: FEATURE.noise, modes: steps("Ambient Sound"),
    fields: [
      { setting: "step", label: "Step", fallback: "2", options: () => [["1", "5% (smallest)"], ["2", "10%"], ["4", "20%"], ["5", "25%"]], when: (s) => s.mode !== "show" },
      { ...TO_AMBIENT, when: (s) => s.mode !== "show" },
    ],
  },
  focus: { needs: FEATURE.noise, modes: TOGGLE, fields: [{ ...TO_AMBIENT, when: (s) => s.mode !== "off" }] },
  poweroff: {
    needs: FEATURE.poweroff, modes: TOGGLE,
    fields: [{
      setting: "minutes", label: "After", fallback: "15",
      options: () => device().minutes.map((m) => [String(m), m < 60 ? `${m} minutes` : m === 60 ? "1 hour" : `${m / 60} hours`]),
      when: (s) => s.mode !== "off" && device().minutes.length > 1,
    }],
  },
  guide: { needs: FEATURE.guide, modes: TOGGLE },
  calls: { needs: FEATURE.calls, modes: TOGGLE },
  battery: {
    needs: FEATURE.battery,
    modes: () => (device().features & FEATURE.earbuds
      ? [["left", "Left earbud"], ["right", "Right earbud"], ["case", "Charging case"]]
      : [["headset", "Headset"]]),
    modeLabel: "Show",
    hint: "The headset reports the charging case when an earbud is put in or taken out. Press the key to read again.",
  },
  hub: {
    app: true,
    hint: "INZONE Hub only reads its settings when it starts. This key closes and reopens it, so that its window shows changes made from Stream Deck. Do not press it during a firmware update.",
  },
};

let socket, uuid, actionId, action;
let settings = {};
let info = { devices: [], profiles: [], preferred: "" };

const device = () => info.devices.find((d) => d.key === settings.device) || info.devices[0];

// Called by Stream Deck when the panel opens.
window.connectElgatoStreamDeckSocket = (port, id, registerEvent, _info, actionInfo) => {
  const opened = JSON.parse(actionInfo);
  uuid = id;
  actionId = opened.action;
  action = ACTIONS[actionId.split(".").pop()];
  settings = opened.payload.settings || {};
  socket = new WebSocket(`ws://127.0.0.1:${port}`);
  socket.onopen = () => {
    send({ event: registerEvent, uuid });
    ask("panel");
  };
  socket.onmessage = (message) => {
    const e = JSON.parse(message.data);
    if (e.event === "didReceiveSettings") settings = e.payload.settings;
    else if (e.event === "sendToPropertyInspector") info = e.payload;
    else return;
    if (info.devices.length) render();
  };
};

const send = (message) => socket.send(JSON.stringify(message));
const ask = (request) => send({ event: "sendToPlugin", action: actionId, context: uuid, payload: { request } });

function save(name, value) {
  settings = { ...settings, [name]: value };
  send({ event: "setSettings", context: uuid, payload: settings });
}

function element(tag, properties, ...children) {
  const e = Object.assign(document.createElement(tag), properties);
  e.append(...children);
  return e;
}

function select(name, label, options, chosen) {
  const list = element("select", { id: name }, ...options.map(([value, text]) => element("option", { value, textContent: text, selected: value === chosen })));
  list.onchange = () => { save(name, list.value); render(); };
  return element("label", { className: "row" }, element("span", { textContent: label }), list);
}

function checkbox(name, text, checked) {
  const box = element("input", { type: "checkbox", id: name, checked });
  box.onchange = () => save(name, box.checked);
  return element("label", { className: "check" }, box, text);
}

/** Fills in a setting that has no usable value yet, so that what the panel shows is what the key does. */
function settle(name, options, fallback) {
  const values = options.map((o) => o[0]);
  if (!values.includes(settings[name]) && values.length) save(name, values.includes(fallback) ? fallback : values[0]);
}

function render() {
  const focused = document.activeElement && document.activeElement.id;
  if (!info.devices.some((d) => d.key === settings.device)) save("device", info.preferred);
  const modes = typeof action.modes === "function" ? action.modes() : action.modes;
  if (modes) settle("mode", modes);

  const rows = action.app ? [] : [
    select("device", "Headset", info.devices.map((d) => [d.key, d.ready ? `${d.name} (connected)` : d.name]), settings.device),
    select("mode", action.modeLabel || "This key", modes, settings.mode),
  ];
  for (const field of action.fields || []) {
    if (field.when && !field.when(settings)) continue;
    if (field.check) {
      rows.push(checkbox(field.setting, field.check, settings[field.setting] ?? field.fallback));
      continue;
    }
    const options = field.options();
    settle(field.setting, options, field.fallback);
    rows.push(select(field.setting, field.label, options, settings[field.setting]));
  }
  if (action.hint) rows.push(element("p", { className: "hint", textContent: action.hint }));
  document.getElementById("fields").replaceChildren(...rows);
  if (focused) document.getElementById(focused)?.focus();

  const missing = action.needs && !(device().features & action.needs);
  const status = document.getElementById("status");
  status.hidden = Boolean(action.app);
  status.textContent = missing ? `${device().name} does not have this setting.` : device().status;
  status.className = device().ready && !missing ? "ready" : "";
  for (const box of document.querySelectorAll("[data-setting]")) box.checked = settings[box.dataset.setting] ?? true;
}

for (const box of document.querySelectorAll("[data-setting]")) box.onchange = () => save(box.dataset.setting, box.checked);
document.getElementById("report").onclick = () => ask("report");
