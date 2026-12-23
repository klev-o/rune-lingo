# Changelog

## Companion 0.15.3

- On exit, Companion asks Ollama to unload the models used for translation during the session. Minimizing to the tray leaves normal idle unloading in effect.

## Companion 0.15.2

- Shows progress during manual and startup update checks.
- Adds a GitHub Releases button for opening the latest release in a browser.
- Offers installation after a successful check finds a newer Companion version with a verifiable installer.

## Companion 0.15.1

- Improves dungeon chat translation for loot rolls, weekly quests, full clears, portal requests, and directions.
- Improves compact enchant listings in English and Russian, including gear slots, spell power, healing bonuses, and weapon types.
- Updates the built-in Forever glossary with verified enchant names and adds regression coverage for compact listings.

## Companion 0.15.0

- Adds a choice of 12 interface languages in Settings, using the same language list as chat translation.
- Applies the language immediately to menus, settings, the tray, and status messages while keeping the current draft and capture session.

## Add-on 0.8.4

- Shows when WoW restricts access to chat and pauses Pixel Relay.
- Labels the optional `/i` channel for dungeons and battlegrounds.
- Refreshes the in-game translation overlay as soon as WoW restores chat access.

## Companion 0.14.0

- Adds an expanded community glossary, import and export of glossary packs, and more contextual translation of WoW chat.
- Improves translation of trades, portal requests, daily and weekly quests, abbreviations, and short replies.
- Preserves WoW links and repeated glossary terms more reliably.
- Adds the option to include automatic translations when exporting captured chat.
- Works with the current RuneLingo add-on 0.8.3.

## Companion 0.13.1 and add-on 0.8.3

- Adds a Windows installer with automatic WoW Forever detection and a Companion-only mode for CurseForge users.
- Adds first-run setup for Ollama, model selection and a test translation. Companion can check GitHub Releases and update separately from the add-on.
- Includes twelve translation targets, a configurable game glossary, session history and export.
- Adds channel selection and a Pixel Relay test. The in-game window supports incoming translations and outgoing drafts that players review and send themselves.
- Uses the RuneLingo icon for the Windows executable, installer and shortcuts.
