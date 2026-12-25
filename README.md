# Watt Widget <a href="https://www.linkedin.com/in/nikitahoriachko/"><img src="docs/linkedin-glow.svg" align="right" height="36" alt="LinkedIn"></a>

**English** · [Русский](README.ru.md) · [Українська](README.uk.md)

A small Windows widget that sits on your desktop and shows what your computer is doing: how many watts the processor and graphics card draw, how loaded and hot they are, and how much memory is in use.

<a href="https://github.com/digitalklondike/watt-widget/releases/latest/download/WattWidget.exe"><img src="docs/download-en.svg" height="60" alt="Download for Windows"></a>

Free, for 64-bit Windows 10 and 11. The download starts right away: open the file and click **Install**.<br>If Windows shows a blue warning, click **More info**, then **Run anyway**. [Why?](#install)

![Showreel: watts, the widget turns from green to red as the computer heats up, an alert appears, then light, muted and compact looks](docs/reel-1.8.webp)

<sub>The pictures come from the widget itself, with example numbers.</sub>

## What it does

**Colour tells you when to worry.** Green is calm, lime and amber mean it is getting warm, red means danger. You do not have to read the numbers.

**It warns you.** If something overheats or a known power supply reaches its limit, a red banner appears with a short sound and advice on what to do. Each kind of alert can be turned off.

**It names the culprit.** When the processor or graphics card gets hot, the widget says which program is behind it. Click either card to see the three programs that load it most, go to one of them, or close it. Closing is always confirmed, works like the cross in the window's corner, and lets the program ask&nbsp;to&nbsp;save&nbsp;first.

![The widget names Google Chrome as the cause of the heat, lists the three busiest programs and asks before closing](docs/programs-1.8.png)

**It sets itself up.** It recognises your processor and graphics card and uses the limits for those models, so there is nothing to configure.

**It looks the way you like.** Dark or light, bright or muted colours, only the cards you need, or one&nbsp;compact&nbsp;line.

![Dark, light and muted looks](docs/looks-1.8.png)

**It can be glass.** Make the widget see-through and choose how strongly to blur what is behind it.

![Background blur from 0 to 100 percent](docs/blur-1.8.gif)

**It updates from the widget.** A new version shows up as a line under the cards. One click installs&nbsp;it.

![Compact view with a notice about a new version](docs/update-1.8.png)

## Install

1. Download **WattWidget.exe** from the [latest release](https://github.com/digitalklondike/watt-widget/releases/latest).
2. Open it. Windows will probably say "Windows protected your PC", because the file has no paid signature. Click **More info**, then **Run anyway**.
3. Choose whether it should start with Windows and click **Install**.

<img src="docs/install-1.8.png" width="440" alt="Install window">

It installs only for you, without administrator rights. **Run without installing** just starts it.

You need 64-bit Windows 11, or Windows 10 version 1903 or newer. If Smart App Control is on in Windows 11, it blocks unsigned programs and there is no "Run anyway" button; you can [build the program yourself](#build-it-yourself) to read what you run, but Smart App Control may still block&nbsp;the&nbsp;result.

**Update:** when a new version is out, a line appears at the bottom of the widget. Click **Update** and it downloads and replaces itself, keeping your settings. The cross hides the line until the next version. You can also download the new file and open it.

**Remove:** Windows Settings → Apps → Installed apps → Watt Widget → Uninstall. Settings are deleted too.

## Use

- Drag the widget anywhere. Hover over it for the pin, compact view, settings and hide&nbsp;buttons.
- Right-click the widget or its icon near the clock for the menu.
- **Start with Windows** is in the settings, in the menu and in the install window.
- Settings also have the theme, language (English, Russian, Ukrainian), opacity, background blur, and which cards and alerts&nbsp;to&nbsp;show.

![Settings](docs/settings-1.8.png)

## Processor temperature

Everything else is found by itself, but Windows does not give programs the processor temperature. Press **Turn on** in the processor card and the widget reads the sensor itself: Intel Core and every AMD Ryzen.

Windows allows that only through a driver and asks for permission once. The widget downloads the open, signed [PawnIO](https://pawnio.eu/) driver if it is not there yet and adds a small service that reads only the temperature. The widget itself keeps running without administrator rights. The settings turn it off and remove it again. Some anti-cheat programs may dislike drivers.

Without it the widget takes the temperature from any of these if one is running:

- [MSI Afterburner](https://www.msi.com/Landing/afterburner/graphics-cards)
- [Core Temp](https://www.alcpu.com/CoreTemp/)
- [HWiNFO](https://www.hwinfo.com/), with **Shared Memory Support** turned on in its settings

Without them, some computers, mostly laptops, still have a sensor near the processor that Windows can read. The widget uses it once it is sure the sensor is real, and marks the figure with ~. If there is no such sensor, the widget says so, and names the program that has kept the processor busy for a minute instead of the one that heats it.

## Where the numbers come from

| What | How |
| --- | --- |
| Processor load and power | Windows performance counters. Without a power counter, the widget shows no watts for it. |
| Graphics card | The NVIDIA or AMD driver, or Windows itself for anything else |
| Watts at the top | The sum of what the processor and graphics card report about themselves, nothing is guessed. The board, memory, disks and fans have no sensors, so the whole computer draws more, and a wall meter shows more. On battery, a laptop reports its whole draw. |
| Power supply rating | Read over USB from some Corsair and NZXT units. Some ready-made computers have it written in the motherboard. An ordinary unit tells the computer nothing, so pick the rating from its label in the settings. Until then the widget shows the watts without the load in percent. |
| Overheating limits | The graphics card's own limit from its driver, and a table of processor families |

**Internet:** the program goes online only to ask GitHub for the number of the latest version, shortly after it starts and then twice a day, and to download an update, or the driver for the processor temperature, when you click the button. It sends nothing about you or your computer. Turn the check off with **Tell me about new versions** in the settings.

## What has been tested

Tested on a desktop with an Intel processor and an NVIDIA card. Support for AMD processors and graphics cards, laptops and USB power supplies has only been tested with simulated data. If something looks wrong on your computer, click **Copy details for a bug report** in the settings and [open an issue](https://github.com/digitalklondike/watt-widget/issues/new/choose).

## Build it yourself

Nothing to install: the script uses the C# compiler that comes with Windows.

```powershell
git clone https://github.com/digitalklondike/watt-widget
cd watt-widget
powershell -ExecutionPolicy Bypass -File build.ps1
```

`tests\logic.ps1`, `tests\programs.ps1` and `tests\computers.ps1` run the checks. `tests\front.ps1` opens a window for a few seconds, `tests\click.ps1` takes the mouse. `tests\install.ps1` and `tests\update.ps1` install the program for real, so they are meant for a clean machine.

Released files are built by [GitHub Actions](.github/workflows/build.yml) from this code. To verify a download:

```powershell
gh attestation verify WattWidget.exe --repo digitalklondike/watt-widget
```

## License

[MIT](LICENSE). The two sensor modules in [src/pawnio](src/pawnio) are from [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules), LGPL 2.1.
