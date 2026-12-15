# RipStream for Jellyfin

> **Separate server project.** These instructions apply only to the Docker worker in this source tree. For on-demand backups on Windows and Android, see the [current manual](https://reliant2099.github.io/RipStream-Site/manual.html#batch) and [download page](https://reliant2099.github.io/RipStream-Site/#downloads).

RipStream checks the YouTube channels you choose and saves completed videos in a folder Jellyfin can read. It runs as a single Docker Compose service. There is no plugin to install, public port to expose or Jellyfin account to connect for ordinary subscriptions.

The default check runs every 30 minutes. The first check records existing videos and downloads **only future uploads** unless you select recent uploads in the editor. Watch Once cleanup starts off. Use this for recordings you own or have permission to save.

## Set up a first channel

1. Extract the ZIP on your Docker host. Open **Subscriptions.html** in a browser. It works offline and can also run on a different computer.
2. Paste a YouTube channel link. Select Videos, Streams or Shorts, give it a folder name and choose how many recent videos to include. Choose 1 for an immediate test. Add the channel. To include recordings of past live events as well as regular uploads, add the channel twice with different tabs. Use the same folder if you want the files together.
3. Save the result as **config/subscriptions.json** in the extracted directory. Replace the empty example. To change your list later, import this file in the editor, edit, and replace it. The next cycle reads the new configuration.
4. Use Docker Compose v2 on a Linux container host. The example below assumes the library will be under /srv/media/YouTube. Substitute your actual dedicated media directory and the numeric UID and GID that can write there. Run from the directory containing compose.yaml.

```sh
mkdir -p state /srv/media/YouTube
cp .env.example .env
```

Edit .env before starting. Use a local disk for state and give the configured user write access to both folders. In a new setup the following shows a common example.

```ini
RIPSTREAM_UID=1000
RIPSTREAM_GID=1000
RIPSTREAM_LIBRARY=/srv/media/YouTube
```

```sh
docker compose config
docker compose build
docker compose run --rm ripstream --check
docker compose run --rm ripstream --once
docker compose up -d
docker compose logs -f --tail=80 ripstream
```

Press Ctrl+C to leave the log view. The worker continues. Use `docker compose stop` to pause subscriptions. Keep the state folder during upgrades.

## Connect Jellyfin

Use **Dashboard → Libraries → Add Media Library**. Choose **Home Videos and Photos**, name it YouTube and select the dedicated folder. Disable movie metadata lookups for this library if you see unrelated matches. Run **Scan Library** after the test. Enable real-time monitoring where supported. For network storage, also set a periodic scan under Scheduled Tasks.

If Jellyfin runs in another container, add a read-only bind mount under that service's existing volumes list. The left side must be the same host folder as RIPSTREAM_LIBRARY.

```yaml
- /srv/media/YouTube:/media/ripstream:ro
```

Recreate the Jellyfin container with its updated volume configuration, then use **/media/ripstream** in its library settings. For a native server use its local path. Jellyfin and RipStream may see different paths to the same files.

## Request just one video

Run this on the server between checks. Replace the example address. You can also use a youtu.be or Shorts link.

```sh
docker compose run --rm ripstream --video 'https://www.youtube.com/watch?v=VIDEO_ID_HERE' --temporary
```

With `--temporary`, the video goes under **Watch Once/Requests**. Omit that flag to keep it under **Requests**. If a subscription check already has the state lock, wait for it to finish. Repeat unsuccessful manual requests yourself. The worker retries failed subscription downloads automatically.

This release finishes each download before playback. There is no button in Jellyfin and no simultaneous streaming while a file downloads. Jellyfin sees a complete, seekable file after the next library scan.

## Optional Watch Once cleanup

The Watch Once switch in the editor routes selected downloads to a separate folder. **Deletion is off by default.** Without the following settings those videos stay there. Use one Jellyfin viewer for this feature, ideally in a personal library. Watched status for that viewer can allow a file to be removed for everyone.

1. In Jellyfin create a dedicated API key for RipStream. Store only the key in **config/jellyfin.key** on your server. Allow only the worker and administrators to read it. Keep it out of the JSON, browser editor, source control and logs.
2. Find the chosen viewer's user ID from the Jellyfin user edit page or the server API. Use a server URL the RipStream container can reach. Prefer HTTPS. A private Docker network shared with Jellyfin can use the Jellyfin service name. The example below assumes that separate network connection is already in place. The word localhost inside RipStream refers to RipStream itself.
3. In config/subscriptions.json replace only the watch_once section. Start with dry_run. Use the root as seen by **Jellyfin**, including any container path. It must be the parent of Watch Once. This release supports POSIX paths for cleanup.

```json
"watch_once": {
  "mode": "dry_run",
  "server": "http://jellyfin:8096",
  "user_id": "REPLACE_WITH_THE_VIEWER_ID",
  "library_path": "/media/ripstream",
  "grace_hours": 24
}
```

4. Validate with `docker compose run --rm ripstream --check`. Mark a test recording watched and let the worker see it. After the grace period, check the log for **would remove**. Use at least one hour. Review the named files before enabling deletion.
5. To opt in, change dry_run to delete. Time already spent eligible in dry_run counts. Qualifying files can be removed on the next check. Set mode to off to stop cleanup. If you need a permanent copy, save one outside Watch Once first.

Only completed files RipStream recorded and hashed under Watch Once qualify. The selected viewer must have watched the item, with no resume point or favorite. An active or paused session by any user protects it. The worker checks the file identity, hash, exact path, watched state and active sessions again before removal. Ambiguous matches and failed checks leave the file alone. The worker never calls a Jellyfin delete endpoint. Removed subscription items stay in the database and are skipped on later checks.

## How the worker behaves

- Each tab is its own subscription. It checks up to the most recent 100 entries. If the server is offline for more than 100 new uploads per tab, some may be missed. New uploads are detected by ID. A changed title alone does not download another copy.
- The first check can include 0 to 50 recent uploads. Backfill only applies when a tab is first added. An upcoming or active stream can be saved when its recording becomes available. A failed first check keeps the backfill request for next time.
- Publicly available links only. There are no cookies or account credentials from the desktop app. YouTube may require login or restrict requests from some hosts. Check logs before increasing the polling rate.
- Files use **Channel folder/Video title [YouTube ID].mkv**. RipStream requests the best available streams and remuxes them without re-encoding. The site may have already compressed the original. Jellyfin may transcode for a particular device.
- Keep space for temporary downloads in state plus a completed file in the media folder. A crash can leave a transfer directory or hidden .part file. Inspect leftover temporary files only with the worker stopped. Preserve the SQLite database to keep the download history.
- Optional top-level JSON fields include max_per_channel (default 5 per check, maximum 50) and reserve_mb (default 1024). The free-space check runs before each download and before copying to the library. Check intervals can be 5 to 1440 minutes. An empty list downloads nothing.
- Use one worker per state directory. It takes a SQLite lock while checking. Removing a subscription stops new saves for it. Watch Once rules still apply to previously saved temporary files until you turn cleanup off.
- No cloud account, Jellyfin plug-in or Kubernetes cluster is required. The Compose image is configured for nonroot execution on Linux amd64 and arm64. A Kubernetes deployment would use one replica, persistent state and the same shared media volume.

## Maintenance and verification

The included tests run on Python 3.12+ without network access or Docker. Run `python -m unittest discover -s tests -v` in this directory. The test suite uses simulated feeds and Jellyfin responses. A real server test is still required, especially before enabling deletion.

The image pins the downloader and its JavaScript support. If YouTube changes, check the yt-dlp release notes, update the matching versions in requirements.txt and rebuild. Verify the new image with one video before switching over.

- [Jellyfin library configuration](https://jellyfin.org/docs/general/server/libraries/)
- [Jellyfin container storage](https://jellyfin.org/docs/general/installation/container/)
- [Jellyfin scheduled tasks](https://jellyfin.org/docs/general/server/tasks/)
- [Jellyfin API](https://api.jellyfin.org/)
- [yt-dlp and its options](https://github.com/yt-dlp/yt-dlp)
- [JavaScript runtime support](https://github.com/yt-dlp/yt-dlp/wiki/EJS)

