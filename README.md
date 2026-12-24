# Watt Widget

**English** · [Русский](README.ru.md) · [Українська](README.uk.md)

A small Windows widget that shows how many watts your computer draws from the wall, plus processor, graphics card and memory load and temperatures. The cards change colour as things heat up: green, lime, amber, red.

![The widget when calm, busy and overheating](docs/states.png)

## Install

1. Download **WattWidget.exe** from the [latest release](https://github.com/digitalklondike/watt-widget/releases/latest).
2. Open it. Windows will probably say "Windows protected your PC", because the file has no paid signature. Click **More info**, then **Run anyway**.
3. Choose whether it should start with Windows and click **Install**.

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

`tests\logic.ps1` runs the checks. `tests\install.ps1` installs and removes the program for real, so it is meant for a clean machine.

Released files are built by [GitHub Actions](.github/workflows/build.yml) from this code. To verify a download:

```powershell
gh attestation verify WattWidget.exe --repo digitalklondike/watt-widget
```

## License

[MIT](LICENSE)
