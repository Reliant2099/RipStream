"use strict";
(() => {
  const el = id => document.getElementById(id);
  const clean = title => String(title || "").replace(/[\u0000-\u001f\u007f\u202a-\u202e\u2066-\u2069]/g, " ").replace(/\s+/g, " ").trim().slice(0, 320);
  let link;
  let copiedTimer;

  function status(message, style = "") {
    el("status").className = style;
    el("status").textContent = message;
  }

  function choose(mode) {
    const isVideo = mode === "video";
    const address = link[mode];
    const uri = CutroomLinks.handoff(mode, address);
    if (!uri) return unavailable();
    clearTimeout(copiedTimer);
    el("copyText").textContent = "Copy link";
    el("video").setAttribute("aria-pressed", String(isVideo));
    el("batch").setAttribute("aria-pressed", String(!isVideo));
    el("kind").textContent = isVideo ? "Video" : link.kind;
    el("kind").hidden = false;
    el("address").value = address;
    el("address").title = address;
    el("address").hidden = false;
    el("hint").textContent = isVideo
      ? "Choose the format and save folder in RipStream. Sign in there if needed."
      : "Choose Preview or Sign in & preview in RipStream, then select recordings to save.";
    el("open").href = uri;
    el("choices").hidden = !(link.video && link.batch);
    el("actions").hidden = false;
    status("Only the link goes to the Windows app.");
  }

  function unavailable() {
    el("title").textContent = "Open a video, channel or playlist";
    el("hint").textContent = "Try a video on YouTube, Facebook, Instagram, TikTok, X or Vimeo. RipStream also recognizes YouTube channels and playlists.";
    for (const name of ["kind", "address", "choices", "actions"]) el(name).hidden = true;
    el("open").removeAttribute("href");
    status("Open this popup again on a supported page.");
  }

  async function readCurrentTab() {
    const api = globalThis.browser || globalThis.chrome;
    const [tab] = await api.tabs.query({active:true, currentWindow:true});
    link = CutroomLinks.recognize(tab?.url);
    if (!link) return unavailable();
    el("host").textContent = link.host;
    const title = clean(tab.title) || link.site + " " + (link.video ? "video" : link.kind.toLowerCase());
    el("title").textContent = title;
    el("title").title = title;
    choose(link.video ? "video" : "batch");
  }

  for (const mode of ["video", "batch"]) el(mode).addEventListener("click", () => choose(mode));
  el("address").addEventListener("click", event => event.currentTarget.select());
  el("open").addEventListener("click", () => {
    status("If the app stays closed, copy the link and paste it into RipStream.");
  });
  el("copy").addEventListener("click", async () => {
    const address = el("address").value;
    try {
      await navigator.clipboard.writeText(address);
      if (address !== el("address").value) return;
      el("copyText").textContent = "Copied";
      status("Link copied. Paste it into RipStream.", "success");
      clearTimeout(copiedTimer);
      copiedTimer = setTimeout(() => { el("copyText").textContent = "Copy link"; }, 2000);
    } catch (_) {
      el("address").focus();
      el("address").select();
      status("Press Ctrl+C to copy the selected link.", "error");
    }
  });
  readCurrentTab().catch(unavailable);
})();

