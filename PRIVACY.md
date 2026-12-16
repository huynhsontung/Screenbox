# Screenbox Enhanced - Privacy Policy

Screenbox Enhanced is a fork of [Screenbox](https://github.com/huynhsontung/Screenbox) by Tung Huynh. This policy covers builds published from this repository.

## Your media stays on your device
Your library, watch history, playback positions, custom titles and custom posters are stored locally on your device. None of it is uploaded anywhere.

## Telemetry
Screenbox Enhanced sends no crash reports, usage data or telemetry of any kind.

## Optional online metadata
Screenbox Enhanced can look up series titles, synopses, release years and poster art online. **This is off by default, and the app makes no request to any metadata service until you turn on Settings > Libraries > Online metadata.**

When it is on, a lookup works as follows:

- **What is sent:** a search term built from a folder's name, cleaned of things like "Season 2". For a bare season folder such as `Season 1`, the parent folder's name is used instead. File names, full folder paths, file contents and watch history are never sent.
- **Who receives it:** only the services you enable:
  - [AniList](https://anilist.co) (`graphql.anilist.co`)
  - [Jikan](https://jikan.moe), an unofficial MyAnimeList API (`api.jikan.moe`)
  - [TMDB](https://www.themoviedb.org) (`api.themoviedb.org`), which needs your own API key
- **Poster images** are downloaded over HTTPS from the address the service returns, and saved locally.
- **Your TMDB API key** is stored in the app's local settings on your device. It is sent only to TMDB, and it is never logged.

Each service's own privacy policy governs what it does with the requests it receives. You can turn the feature off at any time. Already-downloaded posters, synopses and release years stay on your device until you change or remove them. A lookup never renames your folders: the names you see are always your own.

## Optional Discord activity
Screenbox Enhanced can show what you are playing on Discord. **This is off by default, and nothing is sent until you turn on Settings > Discord > Show what I'm playing on Discord.**

When it is on, a small helper inside the app passes the activity to the Discord app running on your PC, and Discord shows it to your Discord friends:

- **What is shared:** the name of the show, film or song, the episode number, the episode title (you can hide it), whether it is playing or paused, and that you are browsing when nothing plays.
- **Artwork:** only a poster that came from AniList, Jikan, TMDB or an image link you pasted, and only while Show artwork is on. Your own files are never uploaded. Otherwise the Screenbox Enhanced icon shows.
- **Never shared:** file paths, your library and your watch history.

Discord's own privacy policy governs what Discord does with your activity. Turning the setting off clears it.

## Pasted image links
When you paste an image link into Edit folder, the app downloads the image from that address over HTTPS (and, if the link is a web page, the image that page points to) and saves it on your device as the folder's poster.

This product uses the TMDB API but is not endorsed or certified by TMDB.
