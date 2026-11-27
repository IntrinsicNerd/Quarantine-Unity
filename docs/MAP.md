# Map screen and dash radar (step 16)

## Map screen (`Runtime/Player/MapScreen.cs`, `src/Quarantine.Formats/CityMap.cs`)
- **Open:** Tab or M while driving, or Pause ▸ Map. **Close:** Tab, M or Esc (Esc does not open the pause menu on the way out). Time stops while it is open (`Time.timeScale = 0`), so the cab, traffic and peds hold still.
- **Controls:** arrows / WASD pan, mouse wheel or +/- zoom 1×, 2×, 4× (integer pixel zoom of the original art).
- **What is drawn**, all built at runtime from the game files and never saved:
  - KEMOMAP1–4.ZZZ assembled into the 640×400 map, with the current district's colours brightened from the EXE table (see FORMATS.md "City map").
  - That district's bays from `BAY%d.DAT` (MAPICONS 127+type: red, green and cyan squares; the legend names red = weapon, green = repair, cyan is unlabelled), as the original, which loads only the current district's file.
  - The cab: the EXE's heading icon (MAPICONS 120–127 by octant) inside the red diamond (MAPICONS 135), at the fitted district transform.
  - The 320×40 panel from KEMOMAP1 rows 0–39 with MAPICONS text: "CURRENT LOCATION" (the EXE string), the district name, and `BLOCK x,y` = the nearest COLLDAT road cell to the cab (6-cell search; `OFF ROAD x,y` if none). Money from `DashReadouts.Money`.
  - SCITY (The Underground) is not on the city map: no marker, the panel says `OFF THE CITY MAP`.
- **Our design:** the view centres on the cab (the original puts it 100 rows from the top of the 200-row screen, so the marker sits a little lower there); zoom and pan; the location line. Dist/fare/time are filled while a fare rides (step 17: distance in km, price, time left with the fare timer on), and the destination is marked with MAPICONS 118. The same screen is the passenger screen (docs/TRAFFIC.md "Fares").
- The screen is composed as 320×200 palette indices (`MapView.Compose`) and drawn 4:3 with `OnGUI`.

## Dash radar (`Runtime/Player/Radar.cs`, `CockpitOverlay.SetReadouts`)
- The small screen at the top centre of CAB.IMG (index 0x4F, x 181–214, y 6–29). The cab is the dot already in the art at (197,18).
- Every active car (red) and pedestrian (yellow, our design: the reference shots only show red dots) within **Settings ▸ Dash radar range** (metres, default 150) is a 2×2 dot, forward = up. Range maps to 11 dash pixels. Dots are drawn only over the screen colour, so they clip to its rounded corners.
- With nothing in range the dash is byte-identical to before (the radar adds no pixels).
- Step 17: a fare's destination is a white dot, pinned to the edge when beyond the range.

## Tests
- xUnit `MapTests` (skip without data): EXE constants, quadrant assembly, BAY placement, and a re-derivation of `RoadFit`.
- `-executeMethod Quarantine.Editor.MapTest.MapBatch -dataPath dir -outDir dir`: the map with the cab at each district's Spawn (`map_STEM.png`) and at the COLLDAT road cell nearest it (`map_STEM_road.png`), plus `map_KCITY_zoom4.png`. Fails unless the panel names the district and the road-cell marker is on road-black map pixels.
- `-executeMethod Quarantine.Editor.MapTest.RadarBatch -dataPath dir -outDir dir`: KCITY after 30 s of traffic, ranges 50/150/500 m: radar dots = an independent count of active cars + peds in range, drawn pixels only inside the radar screen, empty radar = unchanged dash.
- Both exit by themselves (no `-quit` needed).
