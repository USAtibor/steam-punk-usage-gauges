# Steam Punk Usage Gauges

Track **Claude, Fable, Codex, Gemini and Grok** in one Windows desktop widget. Each needle shows how much of your weekly allowance you've used. The colored peg shows where you'd be at an even pace. When the needle passes the peg, you're spending faster than planned.

**[Download 4.2 Beta 1 for Windows](https://github.com/USAtibor/steam-punk-usage-gauges/releases/download/v4.2.0-beta.1/SteamPunkUsageGauges-ConceptV4.zip)** · Free · [Release notes](https://github.com/USAtibor/steam-punk-usage-gauges/releases/tag/v4.2.0-beta.1) · [SHA-256](https://github.com/USAtibor/steam-punk-usage-gauges/releases/download/v4.2.0-beta.1/SHA256SUMS.txt) · [Eight skins](#instrument-skins)

![Five brass gauges in Deco Dynamo showing sample weekly usage and separate Gemini and Grok countdowns](docs/Concept-V4-Grok.png)

*All screenshots and the animation use sample readings.*

**New in 4.2 Beta 1** · [Track Grok’s Weekly Premium Limit](#grok-weekly-limit) with a weekly pace peg and a countdown to reset. Press **Ctrl+M**, check **Grok** and choose **Apply layout**. Set **Dials per row** to **5** to match the preview.

## Pocket Watch mode

<img align="right" src="docs/Pocket-Watch.png" width="110" alt="Closed brass pocket watch with a green pace jewel">

Click the brass clasp between the dials or press **Ctrl+W**. With a single dial, look for the clasp below it. The watch floats above other windows at the bottom right of your primary screen, clear of the taskbar. Click the watch to restore your layout, size and position on the original monitor. If that monitor is disconnected, the gauges return on a connected screen.

Usage keeps refreshing while the watch is closed. Hover to see individual readings. Right-click to enable the optional **Watch sound**. The jewel shows the most urgent current reading in your active layout and skips stale readings.

| Jewel | Meaning |
| --- | --- |
| Green | At or below your weekly pace. |
| Amber | Above pace by less than 10 percentage points. |
| Red | At least 10 percentage points over pace, or out of allowance. |
| Gray | No current weekly pace is available. |

## Start on Windows

1. On Windows 10 or 11 with .NET Framework 4.8, extract the entire ZIP into its own folder.
2. Open `SteamPunkUsageGauges-ConceptV4.exe`. Right-click the widget and choose **Manage services** or press **Ctrl+M**.
3. Check the dials you want, then choose **Apply layout**. Hover over the jewel to check each connection. After signing in to a client, press **F5**.

**Upgrading from 4.0 or 4.1** · Choose **Exit** from the old widget's menu. Back up its folder, then extract the new ZIP into that folder. Keep `GaugesConceptV4.settings.json` and any existing `bin` folder in place. Your layout and Gemini mode carry over. Open the new EXE and press **F5** to refresh.

**4.2 Beta 1 is unsigned.** See the [release notes](https://github.com/USAtibor/steam-punk-usage-gauges/releases/tag/v4.2.0-beta.1) for the Windows ZIP checksum and the Microsoft Defender scan results for this build. Keep protection enabled. If a download is flagged, leave it quarantined and [report the version and detection name](https://github.com/USAtibor/steam-punk-usage-gauges/issues/new) without personal data.

## Choose your layout

**Main** starts with Claude, Fable, Codex and Gemini. Grok is optional in both layouts. **Compact** starts with Claude, Codex and Gemini. Press **Ctrl+D** to switch between them.

| Manage services | Two rows |
| --- | --- |
| ![Select services, preview the housing and change the order of the dials](docs/Concept-V4-Services.png) | ![Two dials per row with a Codex reset counter](docs/Concept-V4-Square.png) |

- Choose **Solo** to show a single dial or **Show all** to bring every dial back. The housing adjusts automatically.
- Use the arrows to reorder the dials. The two layouts share the order. Each saves its own selection and maximum **Dials per row**. Choose 1 to stack them vertically.
- **Apply layout** saves both layouts and activates the one you're editing. **Cancel** discards the draft.

| Solo | Compact |
| --- | --- |
| <img src="docs/Concept-V4-Solo.png" width="205" alt="A single Gemini dial and its weekly countdown"> | <img src="docs/Concept-V4-Compact.png" width="555" alt="Claude, Codex and Gemini in a compact row"> |

## Connect your accounts

Only the active layout checks usage. Each client handles its own sign-in. The account in a desktop client can differ from the one in your browser.

| Dial | How to connect |
| --- | --- |
| Claude and Fable | Sign in to [Claude Code](https://code.claude.com/docs/en/setup) with your subscription. Both dials share one check. Fable appears when the plan reports it. Hide both dials to stop Claude checks. |
| Codex | Sign in to the [Codex CLI](https://developers.openai.com/codex/cli/) with ChatGPT. The brass counter shows available on-demand resets when the client reports them. Opening the panel never spends a reset. |
| Gemini | Right-click and open **Gemini in Antigravity**. Enter the weekly percentage remaining and the local reset time, or opt into automatic checks with the supported Google CLI. The gauge follows the shared Gemini week, including Neon. |
| Grok | Sign in to Grok Build with the subscription account, or [save your Weekly Premium Limit](#grok-weekly-limit) from Grok Settings. |
| Custom | Choose **+ Add service** and enter a manual reading or select a local JSON report. No account client is required for a custom dial. |

<details>
<summary>Gemini setup and troubleshooting</summary>

**Automatic checks** require [Google Antigravity](https://antigravity.google/docs/install/) sign-in on Windows and Google's Windows x64 [Antigravity CLI](https://antigravity.google/docs/cli/reference/) 1.5.30 or 1.5.31, installed separately. Open **Gemini in Antigravity** and select **Turn on automatic checks**.

<img src="docs/Concept-V4-Gemini.png" width="455" alt="Gemini settings with the automatic checks button and fields for a manual weekly reading">

The widget looks for `bin\agy.exe` beside the EXE or `%LOCALAPPDATA%\agy\bin\agy.exe`. It verifies the file's SHA-256 before use and [disables CLI self-updates](https://antigravity.google/docs/cli-troubleshooting/) only during its own checks. Your usual CLI sessions keep their update settings. If another program replaces the file and the jewel reports **Unrecognized Antigravity CLI build**, use a widget version that supports the new build or enter a manual reading.

The CLI runs in its own home and working directory under `%LOCALAPPDATA%\SteamPunkUsageGauges\GoogleQuota`. Checks stop if the CLI cannot confirm that its separate profile has no MCP servers or plugins.

The dial uses the `gemini-weekly` bucket from `agy usage --json`. The five-hour limit appears in the details panel when available. A dash means the weekly reading is unavailable. The peg appears when Google reports a usable reset time.

**Manual entry** is the default for Gemini on a new installation. Find the weekly percentage **remaining** in Antigravity under **Settings → Models → Gemini Models**. If 20% remains, the dial shows 80% used. Saving a manual entry turns off automatic checks. The entry expires at reset.

</details>

## Grok weekly limit

Start with **Ctrl+M** and enable **Grok** in Main or Compact. The dial shows the percentage **used**. Click its peg for weekly checkpoints. Fold the widget with **Ctrl+W** to keep checking usage in Pocket Watch mode.

**Automatic readings** use the account signed in to the [Grok Build CLI](https://github.com/xai-org/grok-build) at `%USERPROFILE%\.grok\bin\grok.exe`. The widget checks the weekly allowance about every five minutes. It ignores prepaid balances, monthly spending limits and individual session totals. A missing percentage leaves the live reading unavailable. An explicit zero displays as **0%**.

**If the reset or percentage differs from Grok Settings**, check which account the CLI uses. Your browser can be signed in to another account. To switch the CLI’s saved sign-in, run `grok login`, choose the account with the subscription and press **F5** on the widget. This changes the login for your regular Grok CLI sessions too.

**Saved readings** are available without a CLI. Right-click the widget and choose **Grok weekly limit**. In Grok, open **Settings → Usage**. Enter the total percentage used and the local reset time, or copy the English **Weekly Premium Limit** text and choose **Paste usage**. Verify the values, then choose **Save reading**.

A **SAVED** dial shows the saved percentage with a running countdown. A live reading for the same reset minute takes over when usage reaches or exceeds that percentage. The saved reading expires at reset. You can also choose **Clear** to remove it.

## Add another service

Press **Ctrl+M** and select **+ Add service**. Choose a unique name of up to 14 characters and a source, then select **Add dial** and **Apply layout**. Use **Edit** to change or remove a custom dial. Removing it from both layouts leaves its source file intact.

- **Manual reading** accepts an amount used or remaining and a total allowance. For a percentage, leave the total at 100. An optional reset within seven days enables the weekly pace peg. A reading without a reset stays until edited.
- **Local JSON file** reads a report from another app or exporter about once a minute while visible. Services without a compatible report need an exporter or a dedicated connector for automatic updates.

<details>
<summary>JSON format and weekly reset</summary>

Choose a UTF-8 `.json` file up to 16 KiB on a local disk. Provide a positive numeric `limit` and exactly one numeric `used` or `remaining` between zero and the limit. The following report shows 25% used.

```json
{ "remaining": 750, "limit": 1000 }
```

For a weekly reset, add a `resetsAt` field with the next reset in ISO 8601 format, including the time zone. Use the actual time within the next seven days and refresh the report after reset. A missing or invalid file clears the reading. Use a dedicated usage report without passwords or API keys. The widget rejects network shares, symbolic links and junctions.

</details>

## Read the instruments

[Watch the pace peg demo](docs/pace-demo.gif). Halfway through the week, the peg sits at 50%. The needle crosses it as usage rises from 32% to 68%.

Click a peg or press **Ctrl+T** to see the reset times and daily checkpoints for your active dials. The pegs update every five seconds. Each allowance follows its own reset time. You can choose a Saturday 7 p.m. local goal for Claude and Fable.

The **Codex resets** counter glows green when a reset is available. **00** means the client reported zero. A dash means the count is unknown or needs refreshing. Small layouts prioritize the counter over secondary readouts.

<img src="docs/Concept-V4-Details.png" width="610" alt="Sample usage, Codex reset availability, five-hour limits and Gemini daily targets">

## Controls

| Control | Action |
| --- | --- |
| **Ctrl+M** | Add, hide, reorder or edit dials. |
| **Ctrl+D** | Switch between Main and Compact. |
| **Ctrl+W** or the brass clasp | Fold the gauges into a pocket watch. Click the watch to restore them. |
| **Ctrl+T** or a pace peg | Open usage and reset details. |
| **F5** or the jewel | Refresh active connections. Account checks normally run every five minutes, with a 30-second cooldown for manual refreshes. Hover for details if the jewel turns amber. |
| **Ctrl+P** | Toggle always on top. |
| Gear or right-click | Change size, skin or pace schedule, configure Gemini or Grok, hide or exit. |
| Drag the housing | Move the widget. Click the tray icon to bring it back. |

## Instrument skins

![Eight skin designs shown on paired dials](docs/skins.jpg)

The default is Deco Dynamo. Use the gear to preview all eight skins or switch with the shortcuts below.

| Shortcut | Skin | Housing | Image model |
| --- | --- | --- | --- |
| Ctrl+1 | Brassworks | Brass bezels and a green clockwork bridge | Nano Banana 3 |
| Ctrl+2 | Copper Boiler | Copper pipework and a red valve | GPT Image 2.6 Sunburst Max |
| Ctrl+3 | Aether Coil | Silver casing, a blue coil and navy dials | Seedream 5.5 |
| Ctrl+4 | Open Escapement | Exposed brass gear train, ruby bearings and pierced bridges | Nano Banana 3 |
| Ctrl+5 | Deco Dynamo | A stepped Art Deco crown, gold fan fluting and dark enamel | Nano Banana 3 |
| Ctrl+6 | Bathysphere | Bolted bronze portholes, sea-green patina and a red valve wheel | Nano Banana 3 |
| Ctrl+7 | Night Express | Oxblood enamel, a locomotive driving wheel and polished side rods | Nano Banana 3 |
| Ctrl+8 | Celestial Orrery | A brass armillary globe, silver stars and midnight-blue faces | Nano Banana 3 |

The five Brassworks variations used its blank housing as a reference in Higgsfield, with high thinking and transparent 2K PNG output. The app draws its live needles, pace pegs and readouts over each housing.

## Privacy

The widget asks the local Claude Code client for `get_usage` and the local Codex CLI for `account/rateLimits/read` over standard input and output. When Grok is enabled, the widget asks the local Grok Build CLI for `_x.ai/billing` over the same type of connection. The request opens no chat session. Google and Grok both support manual entry. The clients handle their own authentication and network requests. The widget sends no prompts, makes no reset or purchase requests, and has no developer-operated server. It keeps automatic readings in memory. It does not open credential files or save raw responses. The installed clients manage their own local state.

The widget saves appearance, layout, position, pin, watch sound and schedule choices, Google connection mode, custom dial names and file paths, and any manual values and timestamps in `GaugesConceptV4.settings.json` beside the executable, or in `%LOCALAPPDATA%\SteamPunkUsageGauges\ConceptV4.settings.json`. For a saved Grok reading, the widget stores only the percentage and the times of capture and reset. It reads clipboard text only when you click **Paste usage** and discards that text after parsing. Keep your settings file private. This is an independent project. No client executables, credentials or personal settings are bundled in the Windows ZIP.

## Build and test

Run `.\Build.ps1 -Verify` in PowerShell. It uses the Windows .NET Framework compiler, tests layout, service, pocket watch and desktop controls and simulates Codex, Grok and Google CLI responses over redirected pipes without starting those clients. Tests also verify that an unexpected integration blocks a Google quota request. To render sample screenshots, add `-PreviewDirectory .\obj\preview`. To check a signed-in client, add `-Live` for Claude, `-LiveCodex` for Codex or `-LiveGrok` for Grok Build. The optional Codex and Grok checks report which fields are available without printing account data.

The Windows ZIP contains `SteamPunkUsageGauges-ConceptV4.exe`, [the Windows guide](docs/Windows.txt) as `README.txt`, and `LICENSE.txt`. Use `.\Test-Release.ps1 -Package <zip> -Executable <exe> -ChecksumFile <SHA256SUMS.txt>` to check a prepared ZIP. This verifies the expected entries and hashes, runs Microsoft Defender on the ZIP and standalone EXE, then checks the files again. Results apply only to the files and definitions tested. Keep protection enabled and leave any flagged file quarantined.

[License](LICENSE.txt)
