# RipStream privacy and storage guide

Applies to the development builds in this checkout. The features you use determine which services receive requests. Keep recordings and exports in a location you trust, including any cloud sync settings you have chosen for that folder.

## What leaves the device

- Local conversion reads your selected media and writes to your destination. The Mac converter works with local recordings. On Linux, submitting a supported public link contacts the provider through the separately installed media tools.
- Windows, Android and Mac request a small version list from GitHub, normally once a day. The request omits file names, links, completed jobs and account details. An optional Windows copy of the GitHub CLI can use its existing authenticated session to read the version list in the public source repository. The product page and download host receive normal web requests, including your network address.
- Opening the browser extension reads the active tab’s title and URL. Sending a link passes the selected address and mode to Windows for review. Copy link uses the system clipboard, which may retain or sync its contents.
- Online preview and conversion contact the selected site and media hosts. On Windows, opening Firefox, Brave or Chrome for sign-in lists the selected browser’s standard profile folders and opens the site in a regular tab. After confirmation the bundled downloader can read cookies for all sites in the selected profile for one video or one batch. Ending access leaves that profile signed in. Choose **Separate Firefox** for an isolated temporary profile. Close that window so RipStream can remove it. Startup retries abandoned temporary profiles. Sign out or revoke the session at the provider if needed.
- Windows playlist searches can send title and artist to MusicBrainz or open a YouTube search. Watch now opens YouTube. Imported lists, review decisions and local attachments remain local. The standalone developer prototypes are excluded from the local Windows candidate.
- Android uses the system picker for owner exports. Select only files you intend to process. Public link retrieval is separate from those imports.

## What stays on disk

Windows keeps preferences, update cache and review history in `%LOCALAPPDATA%\Cutroom`. Temporary Firefox profiles use the OneTime subfolder. Each output folder can hold a hidden `.cutroom-batch-v1.tsv` journal. Close RipStream before backing up or removing state. Removing the journal loses duplicate detection. Disable browser links in F1 before removing the last copy.

Android keeps history and check results in app storage. Clearing storage or uninstalling can erase history. Media saved in Downloads is separate. Back up wanted recordings first. Mac keeps the recent update result in app preferences. Linux exports go to the selected folder.

## Support

Send the version, operating system, steps and sanitized error. Anyone can see reports on the public issue tracker. Omit private URLs, session cookies, source files, local paths, exports, sign-in screens, keys, raw logs and account identifiers. Use the sample clip to reproduce a problem when possible.
