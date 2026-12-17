"use strict";

const icons = {
  Entry: "M4 4h8v16H4z M9 12h11m-4-4 4 4-4 4",
  Exit: "M5 19h14v-6m-14 6v-6m7 2V4m-4 4 4-4 4 4",
  Combat: "M5 4l2 1 12 12m-5 0 3-3m0 5 3-3M19 4l-2 1L5 17m0-3 4 4m-5 1 3-3",
  Security: "M5 17h14v3H5z M8 17v-5a4 4 0 0 1 8 0v5 M12 3v3 M5 6l2 2m12-2-2 2",
  Decoding: "M4 4h16v12H4z M8 12l2-2-2-2m5 4h3 M8 20h8m-4-4v4",
  Shop: "M4 10l2-5h12l2 5z M5 10v9m14-9v9M4 15h16M9 5l-1 5m7-5 1 5",
  Pub: "M5 6h10v14H5z M15 9h3a2 2 0 0 1 0 4h-3 M8 9v8m4-8v8",
  Tinkerer: "M14 10l-8 9-2-2 8-9a5 5 0 0 1 6-5l-3 3 3 3 3-3a5 5 0 0 1-7 4z",
  Miniboss: "M12 4l7 4v7l-7 5-7-5V8z M9 9v4m6-4v4m-5 3h4",
  Brother: "M4 8l4 3 4-6 4 6 4-3-2 10H6z",
  Story: "M4 5h6l2 2 2-2h6v13h-6l-2 2-2-2H4z M12 7v13",
  SpecialVendor: "M5 5h14v14H5z M8 8h8m-8 4h8m-8 4h5",
  PremiumPub: "M5 6h10v14H5z M15 9h3a2 2 0 0 1 0 4h-3 M8 9v8m4-8v8 M16 3l2 2 2-2",
  Override: "M12 3l8 9-8 9-8-9z M8 12h8m-4-4v8",
  Junction: "M5 19v-5l7-5 7 5v5 M12 9V4",
  FinalGate: "M4 20V5h16v15M8 20V8h8v12M11 12v4m2-4v4"
};

const graph = document.querySelector("#graph");
const form = document.querySelector("#generate");
const error = document.querySelector("#error");
const terminal = document.querySelector("#security-terminal");
const securityFrame = document.querySelector("#security-game");
const securityError = document.querySelector("#security-error");
const securityPages = {
  CodeParsing: "code", Antivirus: "antivirus", Timing: "timing",
  TerminalRelay: "relay", FileSkimmer: "skimmer", CommandEntry: "command"
};
const securityObjectives = {
  CodeParsing: () => "Trace the variables and arithmetic, then enter the printed value.",
  Antivirus: () => "Catch both viruses, navigate blocked tiles, and avoid patrols.",
  Timing: () => "Confirm each target in order as the line crosses it.",
  TerminalRelay: hard => hard ? "Cross the platforms, collect the signal, and return. Firewalls reset the route." :
    "Cross the platforms to reach the relay. Firewalls reset the route.",
  FileSkimmer: () => "Accept signed files with (A). Reject blocked files with (R).",
  CommandEntry: () => "Type the displayed command and submit it before time runs out."
};
let view, selectedId, busy;
let player = 1;
let loadedTask;
let securityStage = "briefing";
const securityInterlude = document.querySelector("#security-interlude");
const securityInterludeHeading = document.querySelector("#security-interlude-heading");
const securityInterludeText = document.querySelector("#security-interlude-text");
const securityContinueButton = document.querySelector("#security-continue");

function svgIcon(role, x = 0, y = 0) {
  return '<path class="symbol" transform="translate(' + x + ' ' + y + ')" d="' + (icons[role] || icons.Story) + '"/>';
}
function label(role) {
  return role.replace(/([a-z])([A-Z])/g, "$1 $2");
}
function drawnNode(node, x, y, current, legal, cleared, bypassed, radius) {
  const item = document.createElementNS("http://www.w3.org/2000/svg", "g");
  item.setAttribute("class", ["node", current ? "current" : "", legal ? "reachable" : "",
    cleared ? "cleared" : "", bypassed ? "bypassed" : "", node.id === selectedId ? "selected" : ""].join(" "));
  item.setAttribute("transform", "translate(" + x + " " + y + ")");
  item.setAttribute("tabindex", "0");
  item.setAttribute("role", "button");
  item.setAttribute("aria-label", label(node.role) + ", depth " + node.depth + ", " + node.id +
    (current ? ", current position" : legal ? ", reachable now" : bypassed ? ", bypassed" : ""));
  item.dataset.id = node.id;
  item.dataset.role = node.role;
  item.innerHTML = '<circle r="' + radius + '"/><g transform="scale(' + (radius === 19 ? 1 : 1.5) + ')">' +
    svgIcon(node.role, -12, -12) + '</g>';
  if (node.role === "Override") {
    const badge = document.createElementNS("http://www.w3.org/2000/svg", "text");
    badge.setAttribute("x", "31");
    badge.setAttribute("y", "-23");
    badge.setAttribute("class", "override-label");
    badge.textContent = node.id;
    item.append(badge);
  }
  item.addEventListener("click", () => selectNode(node.id));
  item.addEventListener("keydown", event => {
    if (event.key === "Enter" || event.key === " ") {
      event.preventDefault();
      selectNode(node.id);
    }
  });
  item.addEventListener("pointerenter", () => preview(node.id));
  item.addEventListener("pointerleave", () => preview(null));
  item.addEventListener("focus", () => preview(node.id));
  item.addEventListener("blur", () => preview(null));
  return item;
}
function preview(id) {
  graph.querySelectorAll(".edge.active").forEach(edge =>
    edge.classList.toggle("preview", edge.dataset.target === id));
}
function selectNode(id) {
  selectedId = id;
  graph.querySelectorAll(".node").forEach(node => node.classList.toggle("selected", node.dataset.id === id));
  renderPanels();
}
function renderGraph() {
  const namespace = "http://www.w3.org/2000/svg";
  const svg = document.createElementNS(namespace, "svg");
  const depth = Math.max(...view.nodes.map(node => node.depth));
  const openFloor = Boolean(view.layout);
  graph.classList.toggle("open-floor", openFloor);
  graph.dataset.sector = view.sectionId;
  const width = openFloor ? 1040 : 420;
  const radius = openFloor ? 29 : 19;
  const height = openFloor ? 810 : 68 + (depth - 1) * 55;
  const position = node => openFloor
    ? [30 + view.layout[node.id].x, 30 + view.layout[node.id].y]
    : [width / 2 - node.lane * 112, 34 + (depth - node.depth) * 55];
  svg.setAttribute("viewBox", "0 0 " + width + " " + height);
  const points = new Map(view.nodes.map(node => [node.id, position(node)]));
  const directions = new Set(view.links.map(link => JSON.stringify([link.from, link.to])));
  for (const link of view.links) {
    const twoWay = openFloor && directions.has(JSON.stringify([link.to, link.from]));
    if (twoWay && link.from > link.to) continue;
    const [x1, y1] = points.get(link.from);
    const [x2, y2] = points.get(link.to);
    const length = Math.hypot(x2 - x1, y2 - y1);
    if (!length) continue;
    const ux = (x2 - x1) / length, uy = (y2 - y1) / length;
    const offset = radius + 1;
    const endX = x2 - offset * ux, endY = y2 - offset * uy;
    const tailX = endX - 6 * ux, tailY = endY - 6 * uy;
    const edge = document.createElementNS(namespace, "path");
    const arrow = " M " + (tailX + 4 * uy) + " " + (tailY - 4 * ux) +
      " L " + endX + " " + endY + " L " + (tailX - 4 * uy) + " " + (tailY + 4 * ux);
    edge.setAttribute("d", "M " + (x1 + offset * ux) + " " + (y1 + offset * uy) +
      " L " + endX + " " + endY + (twoWay ? "" : arrow));
    const destination = link.from === view.current ? link.to : twoWay && link.to === view.current ? link.from : null;
    const active = destination !== null && view.legal.includes(destination);
    edge.setAttribute("class", "edge" + (active ? " active" : "") +
      (view.bypassed.includes(link.from) || view.bypassed.includes(link.to) ? " bypassed" : ""));
    edge.dataset.target = destination || link.to;
    svg.append(edge);
  }
  if (!openFloor) {
    for (let i = 1; i <= depth; i++) {
      const text = document.createElementNS(namespace, "text");
      text.setAttribute("x", String(width - 25));
      text.setAttribute("y", String(38 + (depth - i) * 55));
      text.setAttribute("class", "depth");
      text.textContent = i;
      svg.append(text);
    }
  }
  for (const node of view.nodes) {
    const [x, y] = points.get(node.id);
    svg.append(drawnNode(node, x, y, node.id === view.current, view.legal.includes(node.id),
      view.cleared.includes(node.id), view.bypassed.includes(node.id), radius));
  }
  graph.replaceChildren(svg);
  document.querySelector("#section-title").textContent = sectionTitle(view.sectionId);
  document.querySelector("#section-theme").textContent = {
    "brother-1": "Security", "brother-2": "Logistics"
  }[view.sectionId] || "";
  document.querySelector("#map-count").textContent = openFloor
    ? view.nodes.filter(node => !["Entry", "Override", "FinalGate"].includes(node.role)).length + " main-network nodes"
    : view.nodes.length + " nodes · " + depth + " depths";
  renderLegend(openFloor);
}
function sectionTitle(id) {
  if (id === "mee-maw") return "Mee Maw’s floor";
  const [type, number] = id.split("-");
  return (type === "buffer" ? "Buffer " : "Brother Section ") + number;
}
function showCurrent() {
  const node = graph.querySelector(".node.current");
  const panel = graph.getBoundingClientRect();
  const current = node.getBoundingClientRect();
  if (current.top < panel.top || current.bottom > panel.bottom)
    graph.scrollTop += current.top - panel.top - panel.height / 2 + current.height / 2;
}
function line(panel, text) {
  const p = document.createElement("p");
  p.textContent = text;
  panel.append(p);
}
function buttons(panel, entries) {
  const row = document.createElement("div");
  row.className = "actions";
  for (const [title, action, target, primary] of entries) {
    const button = document.createElement("button");
    button.type = "button";
    if (primary) button.className = "primary";
    button.textContent = title;
    button.addEventListener("click", () => transact("/action", { action, destination: target, player }));
    row.append(button);
  }
  panel.append(row);
}
function renderPanels() {
  const currentPanel = document.querySelector("#current");
  const selectedPanel = document.querySelector("#selected");
  currentPanel.replaceChildren();
  selectedPanel.replaceChildren();
  const at = view.nodes.find(node => node.id === view.current);
  line(currentPanel, view.floor ? label(at.role) + (at.role === "Override" ? " " + at.id : "") :
    label(at.role) + " · depth " + at.depth);
  if (view.floor) {
    const floor = view.floor;
    line(currentPanel, "Overrides " + floor.overridesCleared + "/3 · Activities " +
      floor.ordinaryCleared + "/" + floor.ordinaryRequired);
    if (floor.fullClearEarned) line(currentPanel, "Full clear earned");
    if (at.role === "PremiumPub") line(currentPanel, "Shared admissions remaining: " + floor.pubAdmissions);
  }
  if (view.complete) {
    line(currentPanel, view.floor ? "Mee Maw encounter entered." : "Section complete.");
    if (view.nextSection)
      buttons(currentPanel, [["Enter " + sectionTitle(view.nextSection), "ContinueSection", null, true]]);
  } else if (view.encounterPending) {
    if (view.security && !view.security.unlocked) {
      renderSecurity(currentPanel);
    } else {
      const lockdown = view.floor?.vendorLockdown;
      line(currentPanel, lockdown ? "The Vendor has locked down this room." : "Resolve the encounter to continue.");
      buttons(currentPanel, [[lockdown ? "Resolve lockdown" : "Resolve encounter", "Clear", null, true]]);
    }
  } else if (view.challengeActive) {
    line(currentPanel, "Challenge in progress.");
    buttons(currentPanel, [["Complete Challenge", "FinishChallenge", null, true],
      ["Abandon", "AbandonChallenge"]]);
  } else if (view.serviceOpen) {
    if (view.openStock) {
      for (const [name, items] of [["Weapons", view.openStock.weapons], ["Data Files", view.openStock.dataFiles],
        ["Agent Files", view.openStock.agentFiles]]) {
        if (items.length) line(currentPanel, name + " · " + items.join(", "));
      }
    } else {
      line(currentPanel, "Tinkerer service open.");
    }
    buttons(currentPanel, [["Leave service", "LeaveService"]]);
    if (view.floor?.canSteal) buttons(currentPanel, [["Steal · mock", "Steal"]]);
  } else if (view.floor?.inFinalPrep) {
    finalPrep(currentPanel);
  } else {
    if (view.security?.unlocked) line(currentPanel, "Security gate open.");
    line(currentPanel, view.legal.length + (view.legal.length === 1 ? " legal move" : " legal moves"));
    if (view.canEnterService) buttons(currentPanel, [["Enter " + label(at.role), "EnterService"]]);
    if (view.challengeAvailable) {
      line(currentPanel, "Challenge available. Moving on forfeits it.");
      buttons(currentPanel, [["Start Challenge", "StartChallenge"]]);
    }
  }
  const inspected = view.nodes.find(node => node.id === selectedId);
  if (!inspected) {
    line(selectedPanel, "Select a node to inspect it.");
    return;
  }
  line(selectedPanel, view.floor ? label(inspected.role) + (inspected.role === "Override" ? " " + inspected.id : "") :
    label(inspected.role) + " · depth " + inspected.depth);
  if (inspected.securityQuota) line(selectedPanel, inspected.securityQuota + " minigame levels · Enter key to clear");
  if (inspected.role === "FinalGate" && !view.floor.gateUnlocked) {
    line(selectedPanel, "Locked. Clear all three Overrides.");
  } else if (inspected.role === "FinalGate" && view.legal.includes(inspected.id)) {
    line(selectedPanel, "Final prep is one-way. " + (view.floor.fullClearEarned ? "Tower Rewards will be available." :
      (view.floor.ordinaryRequired - view.floor.ordinaryCleared) + " activities remain for full clear."));
    buttons(selectedPanel, [["Enter final prep", "EnterFinalPrep", null, true]]);
    const stay = document.createElement("button");
    stay.type = "button";
    stay.textContent = "Keep exploring";
    stay.addEventListener("click", () => selectNode(null));
    selectedPanel.lastElementChild.append(stay);
  } else if (view.legal.includes(inspected.id)) {
    buttons(selectedPanel, [[view.challengeAvailable ? "Move and forfeit Challenge" : "Move", "Move", inspected.id, true]]);
  } else if (inspected.id === view.current) {
    line(selectedPanel, "Current position.");
  } else if (view.bypassed.includes(inspected.id)) {
    line(selectedPanel, "This branch is out of reach.");
  } else if (view.cleared.includes(inspected.id)) {
    line(selectedPanel, "Cleared.");
  } else {
    line(selectedPanel, "Travel is unavailable from the current node.");
  }
}
function renderSecurity(panel) {
  const security = view.security;
  line(panel, security.completed + " / " + security.quota + " clearance checks");
  const progress = document.createElement("progress");
  progress.className = "security-progress";
  progress.max = security.quota;
  progress.value = security.completed;
  progress.setAttribute("aria-label", "Security clearance checks");
  panel.append(progress);

  if (security.activeTask) {
    const task = security.activeTask;
    const batch = Math.floor(security.completed / 3) + 1;
    const bout = security.completed % 3 + 1;
    line(panel, securityGameName(task) + " · Bout " + bout + "/3 · " +
      (task.hard ? "Hard" : "Standard"));
    line(panel, "Three bouts of the same minigame per set. Earn the key to clear the gate.");
    const open = document.createElement("button");
    open.className = "primary";
    open.textContent = "Open terminal";
    open.addEventListener("click", () => {
      securityError.textContent = "";
      securityStage = "briefing";
      loadedTask = undefined;
      terminal.showModal();
      updateSecurityFrame();
    });
    const row = document.createElement("div");
    row.className = "actions";
    row.append(open);
    panel.append(row);
    return;
  }

  line(panel, "Checkpoint key issued · " + security.key);
  const keypad = document.createElement("form");
  keypad.className = "actions";
  const field = document.createElement("label");
  field.textContent = "Enter checkpoint key";
  const input = document.createElement("input");
  input.inputMode = "numeric";
  input.autocomplete = "off";
  input.required = true;
  input.maxLength = 4;
  input.pattern = "[0-9]{4}";
  field.append(input);
  const unlock = document.createElement("button");
  unlock.type = "submit";
  unlock.textContent = "Unlock gate";
  keypad.append(field, unlock);
  keypad.addEventListener("submit", event => {
    event.preventDefault();
    transact("/action", { action: "EnterSecurityKey", destination: input.value, player });
  });
  panel.append(keypad);
}

function securityGameName(task) {
  return task.game === "FileSkimmer" ? "File Skimming" : label(task.game);
}
function securityRuleLines(task) {
  switch (task.game) {
    case "CodeParsing":
      return ["Read the code.", "Enter the printed result (Enter)."];
    case "Antivirus":
      return ["Move (WASD / Arrow keys).", "Capture both viruses.", "Avoid blocked tiles, patrols and their tails."];
    case "Timing":
      return ["Watch for the next target.", "Press Space or Confirm when the line reaches it.",
        "Hit the targets in order."];
    case "TerminalRelay":
      return ["Move (A/D or Arrow keys).", "Jump (Space).", "Reach the relay.",
        "Avoid firewalls. Contact sends you back to the start.",
        ...(task.hard ? ["Bring the signal back to the start."] : [])];
    case "FileSkimmer":
      return ["Accept signed files with (A).", "Reject blocked files with (R).",
        ...(task.hard ? ["Follow the active destination when it changes."] : [])];
    case "CommandEntry":
      return ["Type the displayed command exactly.", "Press Enter before time runs out."];
    default:
      return ["Complete the displayed objective."];
  }
}
function showSecurityRules(task) {
  securityInterludeHeading.textContent = securityGameName(task);
  securityInterludeText.replaceChildren(...securityRuleLines(task).map(rule => {
    const line = document.createElement("p");
    line.textContent = rule;
    return line;
  }));
}
function updateSecurityFrame() {
  if (!terminal.open) return;
  const task = view?.security?.activeTask;
  if (!task || !securityPages[task.game]) {
    terminal.close();
    return;
  }
  const completed = view.security.completed;
  const batch = Math.floor(completed / 3) + 1;
  const total = Math.ceil(view.security.quota / 3);
  const bout = completed % 3 + 1;
  const batchSize = Math.min(3, view.security.quota - (batch - 1) * 3);
  document.querySelector("#security-title").textContent =
    securityStage === "playing"
      ? securityGameName(task) + " · " + (task.hard ? "Hard" : "Standard") +
        " · Bout " + bout + "/" + batchSize
      : "Security checkpoint";
  const objective = document.querySelector("#security-objective");
  objective.textContent = securityObjectives[task.game](task.hard);
  objective.hidden = securityStage !== "playing";
  if (securityStage !== "playing") {
    loadedTask = undefined;
    securityFrame.removeAttribute("src");
    securityFrame.hidden = true;
    securityInterlude.hidden = false;
    if (securityStage === "between") {
      securityInterludeHeading.textContent = "Bout " + (bout - 1) + " complete";
      securityInterludeText.replaceChildren();
      const summary = document.createElement("p");
      summary.textContent = "Progress: " + completed + "/" + view.security.quota + " clears.";
      const next = document.createElement("p");
      next.textContent = "Continue with " + securityGameName(task) +
        " · Bout " + bout + "/" + batchSize + ".";
      securityInterludeText.append(summary, next);
      securityContinueButton.textContent = "Next bout (Space)";
    } else {
      showSecurityRules(task);
      securityContinueButton.textContent = "Start (Space)";
    }
    securityContinueButton.focus();
    return;
  }
  securityInterlude.hidden = true;
  securityFrame.hidden = false;
  if (loadedTask === task.id) return;
  loadedTask = task.id;
  securityError.textContent = "";
  const query = new URLSearchParams({ id: task.id, seed: task.seed, section: task.section, hard: task.hard });
  securityFrame.src = "/security-" + securityPages[task.game] + ".html?" + query;
}
function advanceSecurity() {
  if (!terminal.open || securityStage === "playing" || busy) return;
  securityStage = "playing";
  updateSecurityFrame();
}
securityContinueButton.addEventListener("click", advanceSecurity);
terminal.addEventListener("keydown", event => {
  if (securityStage === "playing" || event.code !== "Space" || event.repeat ||
      event.ctrlKey || event.altKey || event.metaKey || event.isComposing ||
      event.target.closest?.("input, textarea, select")) return;
  event.preventDefault();
  advanceSecurity();
});
document.querySelector("#leave-terminal").addEventListener("click", () => terminal.close());
terminal.addEventListener("close", () => {
  loadedTask = undefined;
  securityStage = "briefing";
  securityFrame.removeAttribute("src");
});
window.addEventListener("message", event => {
  if (terminal.open && securityStage === "playing" && !busy &&
      event.source === securityFrame.contentWindow &&
      event.data?.type === "tower-security-pass" && event.data.id === view?.security?.activeTask?.id) {
    transact("/action", { action: "CompleteSecurityTask", destination: event.data.id, player });
  }
});

function finalPrep(panel) {
  line(panel, "Final prep");
  buttons(panel, [["Open Shop", "OpenPrepShop"], ["Open Tinkerer", "OpenPrepTinkerer"]]);
  const {partySize, reward, fullClearEarned} = view.floor;
  if (fullClearEarned) {
    line(panel, "Tower Rewards");
    if (partySize > 1) {
      const label = document.createElement("label");
      label.textContent = "View as player";
      const select = document.createElement("select");
      for (let index = 1; index <= partySize; index++) {
        const option = document.createElement("option");
        option.value = index;
        option.textContent = "Player " + index;
        option.selected = index === player;
        select.append(option);
      }
      select.addEventListener("change", () => {
        player = Number(select.value);
        transact("/view?player=" + player);
      });
      label.append(select);
      panel.append(label);
    }
    if (reward?.claimed) line(panel, "Claimed: " + reward.claimed);
    else if (reward?.offers.length) buttons(panel, reward.offers.map(offer => [offer, "ClaimReward", offer]));
  }
  buttons(panel, [["Enter Mee Maw encounter", "EnterBoss", null, true]]);
}
async function transact(path, body) {
  if (busy) return;
  busy = true;
  const submit = form.querySelector("button");
  submit.disabled = true;
  error.textContent = "";
  try {
    const response = await fetch(path, body === undefined ? undefined :
      { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body) });
    const state = await response.json();
    if (!response.ok) {
      if (path === "/generate" && response.status === 422) {
        view = undefined;
        graph.replaceChildren();
        document.querySelector("#current").replaceChildren();
        document.querySelector("#selected").replaceChildren();
        document.querySelector("#map-count").textContent = "";
        document.querySelector("#replay").hidden = false;
      }
      throw new Error(state.error);
    }
    const positionChanged = path === "/generate" || state.sectionId !== view?.sectionId ||
      state.current !== view?.current;
    if (positionChanged) selectedId = null;
    if (path === "/action" && body?.action === "CompleteSecurityTask") {
      // After the third bout the next game's rules appear, not another bout.
      securityStage = state.security?.completed % 3 === 0 ? "briefing" : "between";
      loadedTask = undefined;
    }
    view = state;
    renderGraph();
    renderPanels();
    updateSecurityFrame();
    if (positionChanged) showCurrent();
    document.querySelector("#replay").hidden = false;
  } catch (problem) {
    if (terminal.open) securityError.textContent = problem.message;
    else error.textContent = problem.message;
  } finally {
    busy = false;
    submit.disabled = false;
  }
}
function generate() {
  const inputs = new FormData(form);
  player = 1;
  transact("/generate", {
    seed: Number(inputs.get("seed")), partySize: Number(inputs.get("partySize")), profile: inputs.get("profile")
  });
}
function renderLegend(openFloor) {
  const roles = openFloor
    ? ["Combat", "Security", "Decoding", "Override", "PremiumPub", "SpecialVendor", "Tinkerer", "FinalGate"]
    : ["Combat", "Security", "Decoding", "Shop", "Pub", "Tinkerer", "Miniboss", "Brother", "Exit"];
  const legend = document.querySelector("#legend");
  legend.replaceChildren();
  for (const role of roles.filter(role => view.nodes.some(node => node.role === role))) {
    const item = document.createElement("li");
    item.innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true">' + svgIcon(role) + "</svg>" + label(role);
    legend.append(item);
  }
}
form.addEventListener("submit", event => { event.preventDefault(); generate(); });
generate();
