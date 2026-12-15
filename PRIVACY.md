# RipStream privacy and storage guide

[Getting started](https://github.com/Reliant2099/RipStream#first-launch) · [User manual](https://reliant2099.github.io/RipStream-Site/manual.html) · [Official downloads](https://reliant2099.github.io/RipStream-Site/)

RipStream’s official apps and browser extensions are free. They show **no ads or promotional pop-ups**, install no adware and include no sponsored offers. You may see file pickers, sign-in confirmations, update notices and download progress. Websites you open, including YouTube through **Watch now**, can show their own ads. RipStream doesn’t remove sponsorships from recordings.

## Where your backups go

RipStream saves a copy on your device or in the folder you choose. Local conversion and imports run on your device. RipStream doesn’t upload your recordings to a backup service or automatically keep a collection in sync. If you select a cloud drive or a synced folder, that service may download or sync files according to your settings. Keep a separate backup of important recordings and original exports.

- **Windows** saves to the folder under **Save to**. Preferences and the update cache live in `%LOCALAPPDATA%\Cutroom`. A hidden `.cutroom-batch-v1.tsv` in each collection folder records completed items. Keep it with the files to preserve duplicate detection. Close the app before moving settings and exclude temporary sign-in profiles in `OneTime` from backups.
- **Android** saves media in `Downloads/RipStream`. **My uploads** reads only the recordings or exports you choose in the system picker. RipStream keeps no permanent access to those source files. Batch history, recovery details and update results stay in app storage. Clearing that storage or uninstalling can erase history. Back up the files you want to keep first.
- **Mac and Linux** save to the destination you select. The Mac app also caches its last update check in app preferences.

## What leaves the device

- **Windows setup** lists the four tools needed for downloading and converting media. When you choose **Install**, Setup downloads up to 188 MB from the publishers on GitHub and checks SHA-256 hashes. It reuses a complete matching set of FFmpeg, FFprobe, yt-dlp and Deno when available.
- **Updates** on Windows, Android and Mac request a small version list from GitHub, normally once a day at launch. The request omits media links, filenames, job history and account details. Older portable Windows kits may use an existing GitHub CLI sign-in as a fallback. Web hosts receive normal connection details, including your network address.
- **Video links** contact the selected service and its media hosts when you start a preview or download. The Mac and Linux public previews convert local files. The Linux development build also supports public links through a separate installation of yt-dlp. Links passed to media tools may be visible in local process listings.
- **Browser extensions** read the current tab’s title and address when you open the popup. **Open in RipStream** sends the chosen address and mode to Windows for review. The extension sends no browser cookies. **Copy link** uses the system clipboard, which may retain or sync its contents. Clearing RipStream’s link field leaves the clipboard unchanged.

## Signing in

Windows can open the selected service in Firefox, Brave or Chrome. Check your account and browser profile before confirming. After confirmation the downloader can read cookies for **all sites in that profile**. Approval covers one video or one preview and one download of the selected titles. Ending access leaves your regular browser signed in.

Choose **Separate Firefox** for an isolated temporary profile. Close that window and its pop-ups so RipStream can remove the profile. RipStream retries cleanup at startup. To end a session at the provider, sign out or revoke it there. To disconnect the Windows browser extension, press **F1** and choose **Disable browser links**.

Android downloads public links signed out. For your own private uploads, use YouTube Studio or Google Takeout to get the files, then import them. Google handles sign-in.

## Support

[Issue reports](https://github.com/Reliant2099/RipStream/issues) are public. Include the app version, operating system, steps and a sanitized error. Use the sample clip if possible. Leave out private links, account details, cookies, file paths, raw logs, recordings, exports, keys and sign-in screenshots.
