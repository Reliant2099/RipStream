"use strict";

// Keep URL rebuilding in step with the Windows SocialLink and CollectionLink parsers.
// No cookies, page markup, referrer, timestamps, or unrelated search parameters.
const CutroomLinks = (() => {
  const yt = "https://www.youtube.com/";
  const fb = "https://www.facebook.com/";
  const ig = "https://www.instagram.com/";
  const tt = "https://www.tiktok.com/";
  const videoId = /^[A-Za-z0-9_-]{11}$/;
  const playlistId = /^(?:WL|LL|(?:PL|UU|FL|UL|TL|PU|OLAK5uy_|EC|VL|HL|MPREb_)[A-Za-z0-9_-]{6,164})$/;
  const channelId = /^UC[A-Za-z0-9_-]{22}$/;
  const handle = "[A-Za-z0-9_][A-Za-z0-9_.-]*";
  const token = "[A-Za-z0-9_-]{3,180}";
  const post = "(?:[0-9]+|pfbid[A-Za-z0-9]+)";
  function encoded(value) {
    return encodeURIComponent(value).replace(/[!'()*]/g, c => "%" + c.charCodeAt(0).toString(16).toUpperCase());
  }

  function recognize(input) {
    if (typeof input !== "string" || input.length > 8192 || /[\s\\\p{Cc}]/u.test(input)) return null;
    const shape = input.match(/^https?:\/\/([a-z0-9.-]+)\/([^?#]*)(?:\?[^#]*)?(?:#.*)?$/i);
    if (!shape) return null;
    let address, parts;
    try {
      address = new URL(input);
      parts = shape[2].replace(/\/$/, "").split("/").map(decodeURIComponent);
    } catch (_) { return null; }
    const host = shape[1].toLowerCase();
    if (host !== address.hostname || parts.some(s => !s || s === "." || s === ".." ||
        /[\/\\?#%\uFFFD\p{Cc}\p{Cf}\p{Cs}]/u.test(s))) return null;
    const path = parts.join("/");
    const test = pattern => new RegExp("^(?:" + pattern + ")$").test(path);
    const field = key => {
      const values = address.searchParams.getAll(key);
      return values.length === 1 ? values[0] : "";
    };
    let site, video, batch, kind;
    if (/^(?:(?:www|m|music)\.)?youtube\.com$|^(?:www\.)?(?:youtu\.be|youtube-nocookie\.com)$/.test(host)) {
      site = "YouTube";
      const short = host.endsWith("youtu.be");
      const regular = !short && !host.endsWith("youtube-nocookie.com");
      const embed = !short && parts.length === 2 && parts[0] === "embed";
      let id = "";
      if (short) id = path;
      else if (regular && path === "watch") id = field("v");
      else if (embed || (regular && parts.length === 2 && /^(?:shorts|v|live)$/.test(parts[0]))) id = parts[1];
      if (videoId.test(id)) video = yt + "watch?v=" + id;
      const list = field("list");
      if (video || (regular && (path === "playlist" || path === "watch")) || (embed && parts[1] === "videoseries")) {
        if (playlistId.test(list)) {
          batch = yt + "playlist?list=" + list;
          kind = "Playlist";
        }
      } else if (regular) {
        const root = parts.slice();
        if (root.length > (root[0].startsWith("@") ? 1 : 2) &&
            /^(?:videos|shorts|streams|featured)$/.test(root[root.length - 1])) root.pop();
        const at = root[0].startsWith("@") && root.length === 1;
        const name = at ? root[0].slice(1) : root[1];
        if (root.length === 2 && root[0] === "channel" && channelId.test(name)) {
          batch = yt + "channel/" + name;
        } else if ((at || (root.length === 2 && /^(?:user|c)$/.test(root[0]))) &&
                   /^[\p{L}\p{N}\p{M}\p{Pc}\p{Pd}.\u00B7\u30FB]{1,160}$/u.test(name) && /[\p{L}\p{N}]/u.test(name)) {
          batch = yt + (at ? "@" : root[0] + "/") + encoded(name);
        }
        kind = "Channel";
      }
    } else if (host === "studio.youtube.com") {
      site = "YouTube";
      if (/^channel\/UC[A-Za-z0-9_-]{22}(?:\/videos(?:\/[a-z_-]{1,24})?)?$/.test(path)) {
        batch = yt + "channel/" + parts[1];
        kind = "Channel";
      } else if (/^video\/[A-Za-z0-9_-]{11}\/edit$/.test(path)) {
        video = yt + "watch?v=" + parts[1];
      } else if (/^playlist\/[A-Za-z0-9_-]+\/(?:edit|videos)$/.test(path) && playlistId.test(parts[1])) {
        batch = yt + "playlist?list=" + parts[1];
        kind = "Playlist";
      }
    } else if (/^(?:(?:www|m|mbasic|web|mobile)\.)?facebook\.com$/.test(host)) {
      site = "Facebook";
      if (test("share/(?:(?:r|v|p)/)?" + token)) video = fb + path + "/";
      else if (/^reels?\/[0-9]+$/.test(path)) video = fb + "reel/" + parts[1];
      else if (/^(?:watch(?:\/live)?|video\.php|video\/video\.php|video\/embed|photo\.php)$/.test(path)) {
        const id = field("v") || field("video_id");
        if (/^\d+$/.test(id)) video = fb + "watch/?v=" + id;
      } else if (path === "story.php" || path === "permalink.php") {
        const id = field("story_fbid"), owner = field("id");
        if (new RegExp("^" + post + "$").test(id) && (!owner || /^\d+$/.test(owner)))
          video = fb + path + "?story_fbid=" + id + (owner ? "&id=" + owner : "");
      } else if (test(handle + "/videos/(?:[^/]+/)?[0-9]+")) {
        video = fb + parts[0] + "/videos/" + parts[parts.length - 1] + "/";
      } else if (test(handle + "/posts/" + post) || test("groups/" + handle + "/(?:posts|permalink)/" + post)) {
        video = fb + path + "/";
      }
    } else if (/^(?:www\.)?fb\.watch$/.test(host) && test(token)) {
      site = "Facebook"; video = "https://fb.watch/" + path + "/";
    } else if (/^(?:(?:www|m)\.)?instagram\.com$|^(?:www\.)?instagr\.am$/.test(host)) {
      site = "Instagram";
      const item = path.match(new RegExp("^(?:" + handle + "/)?(p|tv|reels?)/(" + token + ")(?:/embed)?$"));
      if (/^share\/(?:reels?|p|tv)$/.test(path)) return null;
      if (test("share/(?:(?:reels?|p|tv)/)?" + token)) video = ig + path + "/";
      else if (item && item[2] !== "audio") video = ig + (item[1] === "reels" ? "reel" : item[1]) + "/" + item[2] + "/";
    } else if (/^(vm|vt)\.tiktok\.com$/.test(host) && test(token)) {
      site = "TikTok"; video = "https://" + host + "/" + path + "/";
    } else if (/^(?:(?:www|m)\.)?tiktok\.com$/.test(host)) {
      site = "TikTok";
      if (test("t/" + token)) video = tt + path + "/";
      else if (/^@\/video\/\d+$/.test(path)) video = tt + "share/video/" + parts[2];
      else if (test("(?:(?:@" + handle + "|share)/video|embed)/[0-9]+")) video = tt + path;
      else if (/^@[\p{L}\p{M}\p{N}\p{Pc}.-]{1,160}$/u.test(parts[0]) && /[\p{L}\p{N}_]/u.test(parts[0])) {
        const root = tt + "@" + encoded(parts[0].slice(1));
        if (parts.length === 1) { batch = root; kind = "Profile"; }
        else if (parts.length === 3 && parts[1] === "collection" && /^.{1,320}-\d{1,25}$/.test(parts[2])) {
          batch = root + "/collection/" + encoded(parts[2]); kind = "Collection";
        }
      }
    } else if (/^(?:(?:www|mobile)\.)?(?:x|twitter)\.com$|^m\.twitter\.com$/.test(host) &&
               /^(?:(?:[A-Za-z0-9_]+|i\/web)\/status|statuses)\/[0-9]+(?:\/video\/[1-9][0-9]*)?$/.test(path)) {
      site = "X"; video = "https://x.com/" + path;
    } else if (/^(?:(?:www|player)\.)?vimeo\.com$/.test(host)) {
      site = "Vimeo";
      const player = host === "player.vimeo.com";
      const location = player ? path.replace(/^video\//, "") : path;
      const clip = location.match(/^(\d+)(?:\/([0-9a-fA-F]{10}))?$/);
      if (clip) {
        const h = clip[2] || field("h");
        video = "https://player.vimeo.com/video/" + clip[1] + (/^[0-9a-fA-F]{10}$/.test(h) ? "?h=" + h : "");
      } else if (!player && /^(?:channels\/[A-Za-z0-9_-][A-Za-z0-9_.-]{0,159}|(?:album|showcase)\/[A-Za-z0-9_-][A-Za-z0-9_.-]{0,159}(?:\/embed2?)?)$/.test(path)) {
        batch = "https://vimeo.com/" + path;
        kind = parts[0] === "channels" ? "Channel" : "Showcase";
      }
    }
    if (!video && !batch) return null;
    return Object.freeze({site, host, video, batch, kind});
  }

  // A handoff carries exactly the canonical URL for one mode, never page text.
  function handoff(mode, address) {
    const result = recognize(address);
    if ((mode !== "video" && mode !== "batch") || !result || !result[mode]) return null;
    return "cutroom://open/?mode=" + mode + "&url=" + encodeURIComponent(result[mode]);
  }
  return Object.freeze({recognize, handoff});
})();
if (typeof module !== "undefined") module.exports = CutroomLinks;
