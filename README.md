# SAMMI CORE Extensions

You can download any extension you want and install on your bridge. I will try to provide here a quick explanation about the usage of each extension.

Consider supporting this work following my social pages:

- Kick: https://kick.com/jzturrini
- Twitch: https://twitch.tv/jzturrini
- Twitter: https://twitter.com/JzTurrini
- Tiktok: https://tiktok.com/@JzTurrini

All Extensions and Decks Available here are Free to Use. If you want to donate anything to support me, you can use this link here: https://streamlabs.com/jzturrini348/tip

## Sammi Bridge Evolution

A Windows program that opens your SAMMI Bridge in its own window, so you don't need to keep a browser tab open during your stream. It stays in the system tray and adds:

- **Text to speech:** gives extensions access to the voices installed on Windows (SAPI5).
- **Voice control (optional, Brazilian Portuguese only):** say a phrase and SAMMI presses the button.
- **Voice Logs:** a window with each phrase recognized, the confidence and what was done with it.

### Requirements

- Windows 10 or 11 (64-bit) and SAMMI Core.
- [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0), only to build the program.
- [WebView2 Runtime](https://developer.microsoft.com/en-us/microsoft-edge/webview2/). Windows 11 usually already has it.

### Install

1. Download this repository (**Code > Download ZIP**) and extract it.
2. Open a terminal in the `SammiBridgeEvolution` folder and run:

    ```powershell
    dotnet publish -c Release -r win-x64 --self-contained true -o C:\SammiBridgeEvolution
    ```

3. Close the Bridge in your browser, so you don't have two running at the same time.
4. Open `C:\SammiBridgeEvolution\SammiBridgeEvolution.exe`.
5. The first time, choose the `bridge.html` file, inside the `bridge` folder of your SAMMI Core. The program remembers it.

To start it from a Stream Deck, use the **Open** action with the path of the `.exe`.

### Changing the Bridge folder

The folder is saved in `config.json`, next to the `.exe`. Edit it, or delete the file to be asked again. Use `/` or `\\` in the path, never a single `\`:

```json
{ "sammiPath": "C:/SAMMI Core/bridge" }
```

### Tray menu

Closing the window only hides it. Right-click the icon near the clock to see:

- **Show Fullscreen** / **Hide to Tray**
- **Voice Control:** turns voice control on or off. It is always on when the program starts.
- **Microphone:** the microphone used for voice control.
- **Voice Logs:** opens the log window. It shows how many phrases are waiting to be analyzed, and **Limpar registro e fila** clears the log and discards the waiting phrases.
- **Exit:** closes the program for real.

### Voice control (Brazilian Portuguese)

It replaces the SAMMI Voice app, so don't run both. The rest of the program works without it.

1. Install these three packages from Microsoft, in this order:
    1. [Speech Platform Runtime 11](https://www.microsoft.com/en-us/download/details.aspx?id=27225): the page has two files with the same name. Use the one that installs the **x64** version.
    2. [Speech Platform SDK 11](https://www.microsoft.com/en-us/download/details.aspx?id=27226): `x64_MicrosoftSpeechPlatformSDK.msi`
    3. [Runtime Languages 11](https://www.microsoft.com/en-us/download/details.aspx?id=27224): `MSSpeech_SR_pt-BR_TELE.msi`
2. Copy the `SAMMI Voz BR` folder from this repository into your SAMMI Core folder, next to the `bridge` folder. When you update the program, update this folder too.
3. In SAMMI Core, keep the local API server on. The default port is 9450. If you use another port or a password, set the same values in the SAMMI Voice app settings, because they are read from there.
4. Open Sammi Bridge Evolution and choose your microphone in the tray menu.
5. In SAMMI, add a **SAMMI Voice** trigger with your phrase to a button and save the deck. New phrases work in a few seconds, without restarting.

Tips:

- Use phrases with 2 or 3 words and make a short pause before and after them. A phrase in the middle of a sentence is usually missed.
- A button can have several SAMMI Voice triggers, one for each variation of the phrase.
- Wildcards (`*`) are not supported.
- Phrases with less than 60% confidence are ignored. Voice Logs shows the confidence of each one.
- Encrypted decks can't be read. For buttons in them, also write the phrase in `SAMMI Voz BR\frases.txt`.

## General Utilities

- **Clear Invisible Characters from String**
    - Removes invisible or non-printable characters (like zero-width spaces, BOM, or directional marks) and normalizes the text.
- **Convert Seconds to Readable Time**
    - Converts a number of seconds into a human-readable format (minutes, hours, days, months, years). Supports English (en) and Portuguese (pt).
- **Friendly Short Number**
    - Formats large numbers into short, friendly strings using suffixes like K, M, B, etc.
- **Convert Seconds to DHMS**
    - Converts seconds into days, hours, minutes, and seconds, with zero-padding for readability.
- **Convert Color to OBS Format**
    - Converts a 24-bit BGR integer (SAMMI format) into a 32-bit unsigned RGBA integer compatible with OBS Studio.
- **Regex Return from String**
    - Removes all substrings from a string that don't match a given regular expression pattern.
- **String Split Lines to Array**
    - Splits a string with multiple lines into an array of strings, one index for each line.
- **Convert Number to Currency Format**
    - Formats a numeric value with custom thousand and decimal separators, a fixed number of decimal places, and optional rounding modes. You can also prepend or append strings (prefix/suffix) to the formatted result.
- **Friendly Date/Time**
    - Formats seconds into a human-readable relative time string (e.g., "5 minutes ago").

## Simple TTS

**Important:** this version only speaks inside [Sammi Bridge Evolution](#sammi-bridge-evolution). It doesn't work with the Bridge open in a regular browser.

- **Simple TTS**
    - Use this command to read a text out loud with the selected voice and speed.
- **Simple TTS With Callback**
    - This command is similar to "Simple TTS" but includes additional functionality. You can specify a button name to trigger when the speech starts and a variable to set when the speech completes.
- **Estimate TTS Time (in MS)**
    - This command estimates the time it will take to read a given text aloud at a specified speed. The estimated time is returned in milliseconds and can be saved to a variable.
- **Simple TTS Actions**
    - This command allows you to perform specific actions related to the text-to-speech functionality, such as stopping the current speech or refreshing the page.

### Adding better voices

Simple TTS uses the SAPI5 voices installed on your computer. Windows usually comes with at least one for its language, so try it first: open the **Simple TTS** tab in the Bridge, choose a voice and click **Test Voice**.

For natural voices, such as Francisca and Antonio (pt-BR), you can use [NaturalVoiceSAPIAdapter](https://github.com/gexgd0419/NaturalVoiceSAPIAdapter), a free program by another developer:

1. Download the zip from its [Releases](https://github.com/gexgd0419/NaturalVoiceSAPIAdapter/releases) page and extract it to a permanent folder. Don't move or rename that folder after installing.
2. Run `Installer.exe` and install the **64-bit** version. It asks for administrator permission.
3. Keep the Microsoft Edge online voices enabled. This is the easiest option, but it needs internet and can be slower. If your language is missing, add it in **Included languages**.
4. To use voices without internet on Windows 11, go to **Settings > Accessibility > Narrator** and use **Add natural voices**. HD voices may not work.
5. Close the installer, then exit Sammi Bridge Evolution from the tray menu and open it again. The new voices appear in the list.

If a Narrator voice doesn't appear, the adapter's [wiki](https://github.com/gexgd0419/NaturalVoiceSAPIAdapter/wiki/Narrator-natural-voice-download-links) explains how to use older versions of the voices from a folder. This adapter is not made by Microsoft and can stop working after a Windows update.

If you find any bug or want to ask for a new feature/change, please open a ticket here on github.

## Casterlabs Caffeinated

Triggers SAMMI buttons from [Casterlabs Caffeinated](https://casterlabs.co/) chat commands and messages. This is useful for platforms such as TikTok.

It has two parts: a plugin that runs a WebSocket server inside Casterlabs, and a SAMMI extension that connects to it. Events go one way only, from Casterlabs to SAMMI.

### 1. Install the plugin on Casterlabs

1. Download [`original-caffeinated-sammi-bridge-1.0.0.jar`](casterlabsPlugin/original-caffeinated-sammi-bridge-1.0.0.jar).
2. In Casterlabs Caffeinated, go to **Settings > Plugins** and click **Open Plugins Folder**.
3. Copy the `.jar` file into that folder.
4. Back in **Settings > Plugins**, click **Load** next to the file. If it isn't in the list, restart Casterlabs.

### 2. Install the extension on SAMMI

1. Download [`Casterlabs Caffeinated.sef`](extensions/Casterlabs%20Caffeinated.sef).
2. In SAMMI Core, open the Bridge menu, choose **Install an Extension** and select the file.
3. Reload the Bridge.
4. Open the **Casterlabs Caffeinated** tab in the Bridge. The status must be **Connected**. If Casterlabs is closed, it tries again every 5 seconds.

### 3. Create the command on Casterlabs

1. Go to **Chat Bot > Commands** and click **Create another command**.
2. Set the sentence to: When someone from **TikTok** (or **Any Platform**) **runs** !`yourcommand`, **execute**. You can also use **says the words** or **sends a message** instead of **runs**.
3. Paste this code in the box and change `myEvent` to the name you want:

    ```js
    Plugins.callServiceMethod(
        "com.sammi.caffeinated.bridge",
        "sammi",
        "sendEvent",
        [
            "myEvent",
            JSON.stringify({
                username: event.sender.username,
                platform: event.sender.platform,
                text: rawArgs,
                payload: event
            })
        ]
    );
    ```

`rawArgs` is what the person wrote after the command, and `payload` has the complete event.

### 4. Create the button on SAMMI

1. Create a button and add an **Extension Trigger** with this text. The name must be the same one used in the code:

    ```
    Casterlabs Caffeinated: myEvent
    ```

2. The trigger receives `type`, with the event name, and `data`, with the fields you sent, such as `username` and `text`.

Keep Casterlabs Caffeinated and the SAMMI Bridge open for it to work.

### If it stays Disconnected

- Check that the plugin is loaded in **Settings > Plugins**.
- The address is `ws://127.0.0.1:7373/sammi-bridge`. The plugin reads it from `sammi-bridge.properties`, in the plugins folder. The extension always uses port 7373, so keep the same port there.
- If you installed an older version of the extension, install the current one again.
