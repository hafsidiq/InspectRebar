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

## Limits
- No Area / Path Reinforcement, no fabric.
- No export, and no temporary rebar from pyRebar input (those stay in pyRebar).
- Elements in linked models are not inspected.
- The window works on one model at a time.

## Updates
Once a day the add-in asks GitHub for the latest release. When there is a newer one, the window shows a download link. Nothing is downloaded or installed automatically.

## Build
```
dotnet test -c Release
dotnet publish src/InspectRebar -c Release -o publish
iscc /DAppVersion=0.1.0 installer\InspectRebar.iss
```
Pushing a tag `vX.Y.Z` builds, tests and publishes the installer to GitHub Releases.

Made by the author of [pyRebar](https://github.com/hafsidiq/pyRebar), the paid rebar-modelling extension for Revit.
