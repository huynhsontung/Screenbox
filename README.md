<p align="center">
  <img width="128" align="center" src="Screenbox/Assets/StoreLogo.scale-400.png" alt="Screenbox Enhanced logo">
</p>
<h1 align="center">
  Screenbox Enhanced
</h1>
<p align="center">
  A personal media centre for Windows, built on Screenbox
</p>

https://github.com/user-attachments/assets/fdee9b31-df43-4b74-88fe-b4aded5b5fd8

<p align="center">
  <sub>Two minutes, with sound. The app's screens are redrawn for the video, and the last section shows ideas that are planned but not in the app yet.</sub>
</p>

Screenbox Enhanced is a fork of [Screenbox](https://github.com/huynhsontung/Screenbox), the modern media player by [Tung Huynh](https://github.com/huynhsontung). Everything that makes Screenbox a fast, friendly player is still here. This fork adds a library layer on top, for people who keep a collection of series and films on their own drives.

Screenbox is licensed under GPL-3.0, and so is this fork. Credit for the player belongs to the original project. If you just want a great player, [get Screenbox from the Microsoft Store](https://www.microsoft.com/store/apps/9NTSNMSVCB5L).

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="/assets/images/docs/PC-HeroVideosPage-Dark.png?raw=true">
  <source media="(prefers-color-scheme: light)" srcset="/assets/images/docs/PC-HeroVideosPage-Light.png?raw=true">
  <img alt="Screenshot of the Screenbox Enhanced video library, with series posters grouped into categories, and episode counts, runtimes and unwatched totals under each." src="/assets/images/docs/PC-HeroVideosPage-Dark.png?raw=true" width="1248">
</picture>

## What this fork adds

### A library that knows your series

Every folder shows how many episodes it holds, their total runtime and how many you haven't watched yet. Episode numbers and titles are read from file names, so a season reads as an ordered list rather than a pile of files.

Artwork comes from a `poster.jpg` or `folder.jpg` in the folder, an image you pick yourself, or a frame from the first episode. With [online metadata](#optional-online-posters) switched on, it can also come from AniList, Jikan or TMDB.

### Categories

Sort your folders into categories of your own, such as Anime and Films. Each category is a section you can collapse, rename, reorder or delete, and you can drag a folder from one to another. To move several at once, Ctrl+click them (or right-click one and choose Select folders), then use Move to category. Folders you haven't sorted wait under Other folders. Music has a Folders tab of its own, with its own categories.

### Watched tracking

Episodes are marked watched as you finish them, and partly watched ones show how far you got. Right-click any episode to mark it watched or unwatched yourself, for something you watched elsewhere or skipped through.

![Screenshot of a season, with watched ticks on finished episodes, a progress bar on the episode in progress, and the Mark as watched menu open.](/assets/images/docs/PC-WatchedTracking-Dark.png)

### Pick up where you left off

Home opens on the episode you were last watching, with a Resume button, followed by a Continue Watching row and your recent media.

![Screenshot of the Home page, with the last episode watched and its Resume button, and a Continue Watching row below.](/assets/images/docs/PC-HomeContinueWatching-Dark.png)

### Skip the opening

When an episode has a chapter called Opening, OP or Intro, a Skip opening button appears in the corner for the first half of it, then fades away.

### Clip a section

Mark the start and end of a section while a video plays, and save it as its own MKV or MP4 file at the original quality. The original file is never changed. If the sound is Dolby or DTS, which some apps and chats play silent, you can convert just the audio for sharing. Clipping works on MKV and MP4 files, and a clip can start slightly before your mark. It arrives in the next release after v1.1.0.

### Audio and subtitles that stay put

The audio language you choose carries over to the next video. Right-click a track in the audio and subtitles menu, or middle-click it, to use it for every episode of that show, including seasons kept in other folders. If an episode doesn't have that track, a small ! on the button tells you.

### Make each folder your own

Give any folder a display name and poster of your choosing, and remove a custom poster to go back to automatic artwork. Pick a poster from a file, or paste a link to an image hosted anywhere and it is fetched for you. A link to a page that shows the image, such as a MyAnimeList page, works too. Your choices always take priority over anything found online.

![Screenshot of the Edit folder dialog with an image link pasted in and a preview of the poster it fetched.](/assets/images/docs/PC-EditFolder-Dark.png)

### Subtitle size

Make subtitles larger or smaller, from 50% to 250%, while a video plays. Use the size control under Options in the subtitle menu, or in Settings. It works on SRT and ASS subtitles inside MKV files. In ASS subtitles only the dialogue changes size, so signs and song lyrics stay where the file put them. Image subtitles such as PGS can't be resized.

The first size change on a file reads its subtitle track, which can take up to a minute for a large film on a hard drive. The video keeps playing at the original subtitle size until then.

### Your colours

Choose a dark, light or Ultra dark theme, and an accent colour: the warm Ember orange, your Windows accent, or one of your own. Tiles come in three sizes, and a soft glow behind each page can be turned off.

![Screenshot of the Appearance settings, with the theme, accent colour, tile size and background glow, and a live preview.](/assets/images/docs/PC-Appearance-Dark.png)

### Discord

Show what you're watching or listening to on Discord, with the show and episode, or the song and artist. It is off by default. See the [privacy policy](PRIVACY.md) for exactly what is shared.

### Optional online posters

Turn on online metadata in Settings to fetch posters from AniList, Jikan (an unofficial MyAnimeList API) and TMDB, using your own TMDB key. It is off by default and sends nothing until you switch it on. Only a cleaned-up folder name is sent, and your folder names are never changed. See the [privacy policy](PRIVACY.md).

![Screenshot of the Online metadata settings with AniList and Jikan enabled.](/assets/images/docs/PC-OnlineMetadata-Dark.png)

## Everything from Screenbox

![Screenshot of the Screenbox Enhanced video player, paused, with its controls showing.](/assets/images/docs/PC-HeroPlayerPageVideo_Dark.png)

- Plays almost any format, through VLC
- Gesture support for seeking and changing volume
- Window resize hotkeys (number row `1`-`4`)
- YouTube-inspired hotkey layout
- Picture-in-picture mode
- Save the video frame as an image
- Chromecast support
- Browse and play media over the network

## Install

Screenbox Enhanced is not on the Microsoft Store. Install it from the [latest release](https://github.com/KayTwoOne/ScreenboxEnhanced/releases/latest) instead:

1. Under **Assets**, download the `.zip` file and extract it.
2. Right-click `Install.ps1` and choose **Run with PowerShell**. The first time, it asks to trust the Screenbox Enhanced signing certificate (this needs administrator approval), then installs the app.

The package is signed with this project's own certificate rather than one from a certificate authority, so Windows has to be told to trust it once. You can also build the app from source, as described below.

## Contribute

Feel free to open an issue if you want to report a bug, give feedback, or ask a question. PRs are very welcome!

### For Contributors

- 📖 **[Contributing Guide](CONTRIBUTING.md)** - Complete guide for new contributors
- 🏗️ **[Project Structure](docs/PROJECT_STRUCTURE.md)** - Detailed codebase architecture overview

### Quick Start for Developers

1. **Prerequisites**: Visual Studio 2026 with UWP development workload
2. **Clone**: `git clone https://github.com/KayTwoOne/ScreenboxEnhanced.git`
3. **Build**: Open `Screenbox.slnx` and build the solution (Ctrl+Shift+B)
4. **Run**: Set platform to x64 and start debugging (F5)

See the [Contributing Guide](CONTRIBUTING.md) for detailed setup instructions.

## Translation

[![Crowdin](https://badges.crowdin.net/screenbox/localized.svg)](https://crowdin.com/project/screenbox)

Translations come from the original Screenbox project. Help translate it on [Crowdin](https://crowdin.com/project/screenbox)! Crowdin offers an intuitive UX for you to get started and is the recommended tool for localization. Translations are automatically synced to GitHub and published in the next minor update.

You can also translate the app locally without Crowdin. The project source language is English, United States. All localizable source files are in the `Screenbox\Strings\en-US` directory. Localizable file types are `.resw` and `.md`.

Make sure you have your translations in the appropriate folder under the `Screenbox\Strings` directory. We use a [IETF language tag](https://www.venea.net/web/culture_code) to name the folder that contains resources for that language (e.g. `fr-FR` for French (France), `es-ES` for Spanish (Spain)). Files in these folders are translated copies of the original resource files in `Screenbox\Strings\en-US`.

A typical workflow for translating resources:

1. Fork and clone this repo.
1. Create a folder for your language under `Screenbox\Strings` if there isn't one already.
1. Copy over any missing files from the `en-US` folder. 
1. Translate the `.resw` and `.md` files in the directory.
1. Once you're done, commit your changes, push to GitHub, and make a pull request.
