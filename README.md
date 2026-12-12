# Steam Punk Usage Gauges

Track your weekly Claude Code usage with a pair of steampunk gauges on your Windows desktop. The left needle shows usage across all models. The right shows Fable usage when your plan reports it. Each colored peg marks an even pace for the week. If the needle passes the peg, you're using that allowance faster than planned.

**[Download Steam Punk Usage Gauges for Windows](https://github.com/USAtibor/steam-punk-usage-gauges/releases/download/v2.4.0-beta.1/SteamPunkUsageGauges-Windows.zip)** · Free · 2.4.0 Beta 1 · [See all eight designs](#instrument-skins)

![Brassworks in action. The left needle passes the green pace peg halfway around the dial.](docs/pace-demo.gif)

Halfway through the week, the peg sits at 50%. Watch the needle move from 32% to 68% and cross the peg. The demo and screenshots use sample readings.

## Get started on Windows

1. On Windows 10 or 11, [install Claude Code](https://code.claude.com/docs/en/setup) and sign in to the account you want to monitor.
2. Download `SteamPunkUsageGauges-Windows.zip` from the [beta release](https://github.com/USAtibor/steam-punk-usage-gauges/releases/tag/v2.4.0-beta.1). The beta is unsigned. You can verify the ZIP against [SHA256SUMS.txt](https://github.com/USAtibor/steam-punk-usage-gauges/releases/download/v2.4.0-beta.1/SHA256SUMS.txt).
3. Extract the ZIP and open `SteamPunkUsageGauges.exe`. Right-click a dial and choose **Appearance** to pick a skin.

**Microsoft Defender update, December 12, 2026.** Microsoft reviewed the original Beta 1 executable, classified it as **Not malware**, and removed the detection. We rescanned the unchanged ZIP and EXE with updated Defender definitions. Both scans found no threats. [Read the review and scan results](https://github.com/USAtibor/steam-punk-usage-gauges/issues/1).

## Reading the instrument

By default, each peg follows the seven days ending at the reset time Claude Code reports for that allowance. Two different reset times produce two different peg positions. The pegs move every five seconds between usage checks. A missing allowance displays a dash. A peg appears once its reset time is known.

Hover over a peg to see the precise target, or click it to see that dial’s schedule in local time. **Ctrl+T** opens the weekly pace panel. To use the same Saturday 7 p.m. local goal for both dials, right-click the instrument and choose **Pace schedule**. Existing installations with saved settings keep their Saturday goal.

![The weekly pace panel compares sample usage with the target and lists daily checkpoints.](docs/weekly-pace.png)

## Controls

- Drag either dial or the housing to move the instrument. Its placement, size, appearance, and pin setting are remembered.
- Click the **small gear below the left dial**, or right-click the housing, then choose **Appearance** to preview and select a skin.
- Choose **Instrument size** or **Always on top** in the same menu. Ctrl+P toggles the pin. Hide and exit are also in the menu. Clicking the notification-area icon brings the widget back.
- The **jewel below the right dial** shows the connection state. Hover for the last check, click it or press F5 to refresh. Automatic checks run every five minutes. Manual checks have a 30-second cooldown.
- Hover over either dial to see usage, the pace difference, and the reset time. On a failed refresh, the jewel turns amber. When a reading expires, its needle clears while the peg follows the last known weekly schedule.

## Instrument skins

![Eight available instrument skins, with names and sample readings.](docs/skins.jpg)

With the widget focused, press the shortcut to switch immediately.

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

Steam Punk Usage Gauges asks your installed copy of Claude Code for its structured `get_usage` report. Authentication and requests to Anthropic are handled by Claude Code. The widget sends no chat prompts, runs no model tools, and has no analytics or developer-operated server. It keeps usage readings in memory and asks Claude Code to disable nonessential traffic for that process.

The widget saves the instrument’s appearance, size, position, pin and schedule choice in `UsageMeter.settings.json` beside the executable or in `%LOCALAPPDATA%\ClockworkUsageMeter`. It does not open credential files, collect API keys, or write usage logs. The project is independent of Anthropic.

## Build

Run `.\Build.ps1` in PowerShell. It uses the Windows .NET Framework 4.8 compiler and WPF. Run `.\Build.ps1 -Verify` to test the meters, reset schedules, and desktop controls. Add `-Live` to check a signed-in account, or `-PreviewDirectory <folder>` to render the instrument, skins and schedule with sample readings.

## Release verification

Maintainers can check a prepared Windows package with `.\Test-Release.ps1 -Package <zip> -Executable <exe> -ChecksumFile <SHA256SUMS.txt>`. The check runs Microsoft Defender on the archive and the standalone executable, then verifies that the original files and packaged executable still match. It also rejects missing or unexpected archive entries. It never runs the app.

Scan results apply to the files and definitions tested. If Defender still flags the download, leave it quarantined and [report the detection name and security intelligence version](https://github.com/USAtibor/steam-punk-usage-gauges/issues/1). Keep protection enabled.

[License](LICENSE.txt)
