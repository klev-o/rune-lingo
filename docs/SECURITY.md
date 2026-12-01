# Data handling and game integration

- The add-on processes ordinary text only from the channels selected by the player. It skips protected values and checks whether a line is censored where the game exposes that check. While chat is restricted, it hides the strip and clears the transmit queue.
- When WoW is in the foreground, Companion reads the locator and signal strip from the visible game window. It processes the pixels in memory. Pixel Relay is the capture method available in the released interface.
- Chat text and translations are kept in memory for the session. The user can explicitly export a text file. Add-on preferences are stored in WoW SavedVariables. Windows settings and glossary edits are stored in the user's local application data.
- Translation goes to the local Ollama API on `127.0.0.1:11434`. The client disables proxies and redirects for this connection and checks that the model is local. Ollama can contact its model sources when the user requests a download. Companion can contact GitHub for updates and for the official Ollama installer.
- The overlay is a separate Windows window. Companion offers preview and copy for replies. The player pastes and sends them manually. RuneLingo uses no game memory reads, network packet capture or game input injection.

See the [public release review](PUBLIC_RELEASE_REVIEW.md) for the applicable Blizzard and distribution rules. To report a security issue, remove player names, private messages and any credentials from examples before sharing them.
