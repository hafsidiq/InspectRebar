# Inspect Rebar

Free Revit add-in (MIT) to look at structural elements and their rebar in 3D. Works with Revit 2025, 2026 and 2027.

## Install
1. Download `InspectRebar-Setup-vX.Y.Z.exe` from [Releases](https://github.com/hafsidiq/InspectRebar/releases/latest).
2. Run it. No admin rights are needed. It finds the Revit versions on your computer and ticks them.
3. Start Revit. The button is on the **Inspect** tab.

Uninstall from Windows Settings → Apps → "Inspect Rebar".

## Use
1. Select columns, beams, floors, walls, foundations or stairs. Selecting a rebar inspects its host. With nothing selected, the tool asks you to pick.
2. Click **Inspect Rebar**. A 3D view `Inspect Rebar - <your Revit user name>` opens with a section box around the elements.
3. In the window:
   - **Show:** concrete, rebar, formwork, surrounding elements.
   - **Bar sets:** main bars, stirrups, ties, top / bottom beam bars, slab and stair sets... each with its colour; untick to hide.
   - **Transparency (%):** concrete, rebar, others. Concrete is see-through only while rebar is shown too.
   - **View:** visual style, detail level, own view or the active 3D view.
   - Press **Apply** (or Enter) to update the view. **Focus** selects and zooms to the elements.
4. **Cards and tabs** (per element, rebar per set, rebar per diameter, formwork & concrete, log) show concrete volume (m³), rebar length and weight per diameter (kg), total and kg/m³. Weight = π/4·d²·7850 kg/m³ of the bar type's nominal diameter.

Closing the window removes the temporary isolation and the transparency overrides it made.

## What is read
- Revit Rebar hosted by the elements (any add-in or manual).
- [pyRebar](https://github.com/hafsidiq/pyRebar) output: bar sets from the Comments it writes, model lines / wireframe from `PYR_Keys` / `PYR_RebarIds`, formwork surfaces (`PYR_Formwork_Area`). Weight is counted from Revit Rebar only; lines and wireframe give length.

- Bars of neighbour elements that reach into the selected elements (stek of the column below, dowels, anchors) are shown in 'Dari ...' sets, cut to the element. They are not counted: their weight belongs to their own element.

## Limits
- No Area / Path Reinforcement, no fabric.
- No export, and no temporary rebar from pyRebar input (those stay in pyRebar).
- Elements in linked models are not inspected.
- The window works on one model at a time.

## Updates
Once a day the add-in asks GitHub for the latest release. When there is a newer one, the window shows a download link. Nothing is downloaded or installed automatically.

## Code signing policy
Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

- Committers and reviewers: [hafsidiq](https://github.com/hafsidiq)
- Approvers: [hafsidiq](https://github.com/hafsidiq)

Every release is built from this repository by GitHub Actions (`.github/workflows/release.yml`) and each signing request is approved by hand.

## Privacy policy
This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

The only network access is the update check, which you can turn off:
- **What:** once a day the add-in, and the installer when it starts, read `https://api.github.com/repos/hafsidiq/InspectRebar/releases/latest` to learn the latest version. The request carries no model data or personal data (only the usual HTTP headers, with `InspectRebar/<version>` as user agent). [GitHub's privacy statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement) applies to that request.
- **Download:** a new installer is downloaded from this repository's GitHub releases only when you click *Update* in the add-in or *Yes* in the installer.
- **Turn off:** untick *Check GitHub for new versions* when installing, or set `check=0` under `[updates]` in `%APPDATA%\InspectRebar\settings.ini`.

## Build
```
dotnet test -c Release
dotnet publish src/InspectRebar -c Release -o publish
iscc /DAppVersion=0.1.0 installer\InspectRebar.iss
```
Pushing a tag `vX.Y.Z` builds, tests and publishes the installer to GitHub Releases.

Made by the author of [pyRebar](https://github.com/hafsidiq/pyRebar), the paid rebar-modelling extension for Revit.
