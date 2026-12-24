# Watt Widget

**English** · [Русский](README.ru.md) · [Українська](README.uk.md)

A small Windows widget that sits on your desktop and shows what your computer is doing: how many watts it draws from the wall, how loaded and hot the processor and graphics card are, and how much memory is in use.

![Showreel: watts from the wall, the widget turns from green to red as the computer heats up, an alert appears, then light, muted and compact looks](docs/reel.webp)

<sub>The pictures come from the widget itself, with example numbers.</sub>

## What it does

**Colour tells you when to worry.** Green is calm, lime and amber mean it is getting warm, red means danger. You do not have to read the numbers.

**It warns you.** If something overheats or a known power supply reaches its limit, a red banner appears with a short sound and advice on what to do. Each kind of alert can be turned off.

**It sets itself up.** It recognises your processor and graphics card and uses the limits for those models, so there is nothing to configure.

**It looks the way you like.** Dark or light, bright or muted colours, only the cards you need, or one compact line.

![Dark, light and muted looks](docs/looks.png)

**It can be glass.** Make the widget see-through and choose how strongly to blur what is behind it.

![Background blur from 0 to 100 percent](docs/blur.gif)

**It updates from the widget.** When a new version is out, a line appears under the cards. Update with one click or close it.

![Compact view with a notice about a new version](docs/update.png)

## Install

1. Download **WattWidget.exe** from the [latest release](https://github.com/digitalklondike/watt-widget/releases/latest).
2. Open it. Windows will probably say "Windows protected your PC", because the file has no paid signature. Click **More info**, then **Run anyway**.
3. Choose whether it should start with Windows and click **Install**.

<img src="docs/install.png" width="440" alt="Install window">

It installs only for you, without administrator rights. **Run without installing** just starts it.

You need 64-bit Windows 11, or Windows 10 version 1903 or newer. If Smart App Control is on in Windows 11, it blocks unsigned programs and there is no "Run anyway" button; you can [build the program yourself](#build-it-yourself) to read what you run, but Smart App Control may still block the result.

**Update:** when a new version is out, a line appears at the bottom of the widget. Click **Update** and it downloads and replaces itself, keeping your settings. The cross hides the line until the next version. You can also download the new file and open it.

**Remove:** Windows Settings → Apps → Installed apps → Watt Widget → Uninstall. Settings are deleted too.

## Use

- Drag the widget anywhere. Hover over it for the pin, compact view, settings and hide buttons.
- Right-click the widget or its icon near the clock for the menu.
- **Start with Windows** is in the settings, in the menu and in the install window.
- Settings also have the theme, language (English, Russian, Ukrainian), opacity, background blur, and which cards and alerts to show.

![Settings](docs/settings.png)

## Processor temperature

Windows does not give programs the processor temperature. The widget takes it from any of these if one is running:

- [MSI Afterburner](https://www.msi.com/Landing/afterburner/graphics-cards)
- [Core Temp](https://www.alcpu.com/CoreTemp/)
- [HWiNFO](https://www.hwinfo.com/), with **Shared Memory Support** turned on in its settings

Everything else works without them.

## Where the numbers come from

| What | How |
| --- | --- |
| Processor load and power | Windows performance counters |
| Graphics card | The NVIDIA or AMD driver, or Windows itself for anything else |
| Watts from the wall | **An estimate**: processor + graphics card + a fixed amount for the rest, divided by the efficiency of the power supply. Only a wall meter gives the exact figure. On battery, a laptop reports the real draw. |
| Power supply rating | Read over USB from some Corsair and NZXT units. Others report nothing, so it is estimated from your parts and corrected upwards if your computer draws more. |
| Overheating limits | The graphics card's own limit from its driver, and a table of processor families |

**Internet:** the program goes online only to ask GitHub for the number of the latest version, shortly after it starts and then twice a day, and to download an update when you click the button. It sends nothing about you or your computer. Turn the check off with **Tell me about new versions** in the settings.

## What has been tested

Tested on a desktop with an Intel processor and an NVIDIA card. Support for AMD graphics cards, laptops and USB power supplies has only been tested with simulated data. If something looks wrong on your computer, click **Copy details for a bug report** in the settings and [open an issue](https://github.com/digitalklondike/watt-widget/issues/new/choose).

## Build it yourself

Nothing to install: the script uses the C# compiler that comes with Windows.

```powershell
git clone https://github.com/digitalklondike/watt-widget
cd watt-widget
powershell -ExecutionPolicy Bypass -File build.ps1
```

`tests\logic.ps1` runs the checks. `tests\install.ps1` and `tests\update.ps1` install the program for real, so they are meant for a clean machine.

Released files are built by [GitHub Actions](.github/workflows/build.yml) from this code. To verify a download:

```powershell
gh attestation verify WattWidget.exe --repo digitalklondike/watt-widget
```

## License

[MIT](LICENSE)
