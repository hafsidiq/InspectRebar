# Changelog

## [0.1.3] - 2026-12-21

### Added
- Bars of neighbour elements reaching into the selection (stek / lap of the column below, footing dowels, beam anchors, slab bars): sets 'Dari kolom bawah', 'Dari balok', 'Dari pelat'... cut to the host (column hosts show 1000 mm of the column below, as pyRebar). Shown only, never counted.

## [0.1.2] - 2026-12-21

### Added
- Formwork m2 from the host properties pyRebar writes (PYR_Formwork_Side / _Soffit / _Total) when no formwork element is found (formwork model not linked).
- Installer option to turn the update check off (settings.ini); README: code signing policy and privacy policy.

## [0.1.1] - 2026-12-21

### Added
- The installer checks GitHub first: when a newer release exists it offers to download and run that one.
- Formwork found by contact when no PYR_HostId matches (copied / re-created models, other formwork tools): elements touching the concrete faces, in this model or a loaded link wherever it is placed; PYR_Formwork_Area is used when present.

### Fixed
- Stirrups and ties of pyRebar wireframe now become solid 3D bars (diameter from PYR_Stirrup_Spec).

## [0.1.0] - 2026-12-21

### Added
- Reads pyRebar data: bar sets per part (colour, show / hide), model lines / wireframe output, formwork (layer, transparency, m² and m²/m³).
- Window laid out like pyRebar's Inspect Element: cards and tabs per element, per set, per diameter, formwork & concrete, log.
- Inspect Rebar button (ribbon tab "Inspect") for Revit 2025, 2026 and 2027.
- Inspect the selected columns, beams, floors, walls, foundations or stairs (or the host of a selected rebar); pick them when nothing is selected.
- Own 3D view per user (`Inspect Rebar - <user>`) with a section box around the elements, or the active 3D view.
- Layers: concrete, hosted Revit Rebar, surrounding elements. Transparency typed per group, applied with Apply / Enter; concrete is see-through only while rebar is shown.
- Visual style, detail level, rebar not obscured (Fine detail for solid rebar).
- Quantities: concrete volume, rebar length and weight per diameter, total and kg/m3, read from the model.
- Daily update check against GitHub Releases (notification only, nothing is downloaded).
- Per-user installer (no admin) that finds the installed Revit versions.
