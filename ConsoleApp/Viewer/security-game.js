"use strict";

const securityGame = (() => {
  const query = new URLSearchParams(location.search);
  const id = query.get("id");
  const section = query.get("section");
  let sent = false;
  return Object.freeze({
    section: ["krateros", "sophos", "dolomedes", "mee-maw"].includes(section) ? section : "krateros",
    seed: Number(query.get("seed")) >>> 0,
    hard: query.get("hard") === "true",
    complete() {
      if (sent || !id || parent === window) return;
      sent = true;
      // The sandboxed page has an opaque origin. The parent checks the frame and current task ID.
      parent.postMessage({ type: "tower-security-pass", id }, "*");
    }
  });
})();
