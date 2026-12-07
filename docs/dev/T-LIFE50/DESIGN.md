# T-LIFE50 — Life Support Structures (Steampunk / Dieselpunk)

## Scope
50 procedural station assets for the sky civilisation's life-support layer:
wind protection, heating/boiler plants, water, air, power and shelter support.
Every asset is a Blender-generated FBX with one root, static shells merged by
material, separate moving parts with baked pivots, plus a Unity prefab carrying
procedural material variants, a generic mechanism driver, close-range spatial
audio and primitive Shuriken VFX.

## Conventions
- Unity root: `LS_<Name>_01`, model child `Model`.
- Blender material names: `M_LS_<Palette>` (mapped to project procedural bases).
- Moving part names: `<Root>_Rotor_##`, `_Damper_##`, `_Piston_##`, `_Slide_##`.
  Pivots are authored in Blender: rotor = axis centre, damper = hinge edge,
  piston = rod socket, slide = closed position with travel along local Z.
- FX anchors: `FX_Steam_##`, `FX_Smoke_##`, `FX_Heat_##`, `FX_Spark_##`,
  `FX_Dust_##`, `FX_Water_##`, `FX_Ember_##`. The Unity builder replaces the
  anchor with a particle system; anchors are never rendered.
- No part floats: every frame, pipe, ladder, railing and stack lands on a
  plinth, beam, bracket or another mesh with overlap; movers sit on axles.
- Scale tiers: L = local (4–12 m), D = district (14–35 m), G = global (40–90 m).

## Catalog

### A. Wind protection (WSP) — 8
| # | Asset | Tier | Moving parts | VFX | Audio |
|---|---|---|---|---|---|
| 01 | `WSP_WindbreakWall` | L 14×4×6 | 2 dampers | dust | vent |
| 02 | `WSP_StormShutterBank` | L 10×3×8 | 4 shutters | dust | vent, creak |
| 03 | `WSP_BreakwaterTower` | D 18×18×28 | 3 vane rotors | wind dust | vent |
| 04 | `WSP_BlastDeflector` | L 8×6×4 | 1 damper | dust | creak |
| 05 | `WSP_WindFence` | L 20×2×7 | 0 (perforated panels) | dust | vent |
| 06 | `WSP_StormGate` | D 16×6×14 | 2 gate slides + wheel | dust | vent, ratchet |
| 07 | `WSP_AeroSpike` | G 26×26×62 | 4 spiral fins | wind | vent |
| 08 | `WSP_HailCanopy` | L 12×5×5 | 0 | dust | vent |

### B. Heating / boiler plants (HTR) — 14
| # | Asset | Tier | Moving parts | VFX | Audio |
|---|---|---|---|---|---|
| 09 | `HTR_BoilerHouse_Small` | L 12×9×8 | 1 fan rotor, 2 dampers | steam, smoke | boiler |
| 10 | `HTR_BoilerHouse_District` | D 28×18×15 | 2 fans, 4 dampers | steam, smoke | boiler |
| 11 | `HTR_BoilerHouse_Mega` | G 52×34×26 | 3 fans, 6 dampers | steam, smoke, ember | boiler |
| 12 | `HTR_ThermalStation` | D 22×16×12 | 2 pumps, 3 valves | steam, heat | steam |
| 13 | `HTR_HeatAccumulator` | L 8×8×13 | 1 valve wheel | steam | steam |
| 14 | `HTR_RadiatorBank` | L 7×2×5 | 0 | heat | steam |
| 15 | `HTR_SteamManifold` | L 6×3×3 | 6 valve wheels | steam | steam |
| 16 | `HTR_CoalFeeder` | L 9×5×6 | 1 auger rotor, 1 slide | dust, smoke | boiler |
| 17 | `HTR_AshPit` | L 8×7×7 | 1 conveyor rotor | dust | boiler |
| 18 | `HTR_StovePyro` | L 2×1.5×2.4 | 1 damper | heat | steam |
| 19 | `HTR_GeothermalProbe` | D 16×16×22 | 2 pumps | steam | steam |
| 20 | `HTR_HeatPipeBridge` | L 12×3×6 | 0 | heat | steam |
| 21 | `HTR_SteamVent` | L 4×4×9 | 1 damper | steam | vent |
| 22 | `HTR_BoilerFeedPump` | L 5×3×3 | 1 flywheel, 1 piston | steam, water | pump |

### C. Water support (WAT) — 8
| # | Asset | Tier | Moving parts | VFX | Audio |
|---|---|---|---|---|---|
| 23 | `WAT_DewCollector` | L 5×5×8 | 1 fan rotor | water drip | pump |
| 24 | `WAT_CondenserBank` | D 18×8×12 | 3 fans | steam, water | pump |
| 25 | `WAT_WaterTower_Small` | L 7×7×11 | 0 | water drip | water |
| 26 | `WAT_WaterTower_Mega` | G 24×24×52 | 1 pump | water drip | pump |
| 27 | `WAT_IceHarvester` | D 14×10×13 | 2 fans | heat, dust | fan |
| 28 | `WAT_MistCatcher` | D 20×10×18 | 0 | water drip | vent |
| 29 | `WAT_PumpStation` | L 9×7×6 | 2 pumps, 1 valve | water | pump |
| 30 | `WAT_SnowMelter` | L 7×5×5 | 1 auger, 1 damper | steam, water | pump |

### D. Air (AIR) — 6
| # | Asset | Tier | Moving parts | VFX | Audio |
|---|---|---|---|---|---|
| 31 | `AIR_Scrubber_Small` | L 6×6×9 | 1 fan | steam | fan |
| 32 | `AIR_Scrubber_Tower` | G 22×22×46 | 3 fans, 2 dampers | steam, smoke | fan |
| 33 | `AIR_IntakeStack` | D 12×12×24 | 1 fan | wind dust | fan |
| 34 | `AIR_ExhaustStack` | D 12×12×28 | 1 damper | steam, smoke | vent |
| 35 | `AIR_FanBank` | L 8×4×5 | 3 fan rotors | dust | fan |
| 36 | `AIR_PressureLock` | L 6×5×4 | 2 gate slides | steam | steam |

### E. Power (PWR) — 7
| # | Asset | Tier | Moving parts | VFX | Audio |
|---|---|---|---|---|---|
| 37 | `PWR_DieselGenset` | L 5×3×3 | 1 flywheel, 1 fan | smoke, spark | diesel |
| 38 | `PWR_GeneratorHall` | D 20×14×10 | 2 flywheels, 2 fans | smoke, spark | diesel |
| 39 | `PWR_FlywheelAccumulator` | D 14×12×11 | 1 heavy flywheel | spark | electric |
| 40 | `PWR_Substation` | D 16×12×10 | 0 | spark, heat | electric |
| 41 | `PWR_SteamTurbine` | G 40×26×22 | 1 turbine rotor, 2 fans | steam, smoke | turbine |
| 42 | `PWR_BatteryBank` | L 7×3×4 | 0 | spark | electric |
| 43 | `PWR_DynamoWheel` | L 8×4×9 | 1 water wheel | water | water |

### F. Shelter / habitat support (SHL) — 7
| # | Asset | Tier | Moving parts | VFX | Audio |
|---|---|---|---|---|---|
| 44 | `SHL_BunkerHatch` | L 4×4×3 | 2 hatch dampers | dust | creak |
| 45 | `SHL_ShelterPod` | L 7×6×6 | 1 fan | steam | fan |
| 46 | `SHL_AirlockGate` | L 6×4×5 | 2 gate slides | steam | steam |
| 47 | `SHL_GreenhouseRig` | D 18×10×9 | 2 fans | steam, water | pump |
| 48 | `SHL_FuelDepot` | D 20×14×9 | 2 pumps | smoke | pump |
| 49 | `SHL_WorkshopShed` | L 10×7×6 | 1 fan | smoke, spark | diesel |
| 50 | `SHL_SignalBeacon` | G 18×18×38 | 1 beacon rotor | ember | beacon |

## Audio set (procedural, Resources/Audio/Machines/LifeSupport)
`LS_Boiler_Loop`, `LS_Diesel_Loop`, `LS_Fan_Loop`, `LS_Turbine_Loop`,
`LS_Pump_Loop`, `LS_Steam_Loop`, `LS_Water_Loop`, `LS_Electric_Hum_Loop`,
`LS_Vent_Loop`, `LS_Valve_Clank_01`, `LS_Valve_Clank_02`,
`LS_Steam_Release`, `LS_Metal_Creak`, `LS_Ratchet`, `LS_Ignition`,
`LS_Siren`, `LS_Spark_Crackle`, `LS_Coal_Shovel`.
All loops are seamless; one-shots are mono 16-bit WAV. Prefab sources are 3D,
linear rolloff, minDistance 1.2–2.6 m, maxDistance 18–34 m.

## Materials
`M_LS_Steel` (diesel olive), `M_LS_Steel_Dark`, `M_LS_Boiler` (warm brown),
`M_LS_Teal`, `M_LS_Copper`, `M_LS_Brass`, `M_LS_Rust`, `M_LS_Concrete`,
`M_LS_Brick`, `M_LS_Safety` (oxide orange), `M_LS_Plate`, `M_LS_Glass`,
`M_LS_Lamp_Red`, `M_LS_Lamp_Green`, `M_LS_Canvas`, `M_LS_Rubber`,
`M_LS_Wood`, `M_LS_Ash`.

## Unity pieces
- `ProjectC.World.LifeSupport.LifeSupportMechanism` — rotors, dampers,
  pistons, slides; auto-resolved axes from mesh bounds; global speed multiplier.
- `ProjectC.World.LifeSupport.LifeSupportAudio` — fade-in loops, random
  one-shot accents, F11-friendly master volume.
- `ProjectC.EditorTools.Stations.LifeSupportPrefabBuilder` — imports the six
  category FBX files, builds one prefab per root, assigns materials, wires
  movers by name, creates audio sources and particle systems from FX anchors,
  adds box colliders from renderer bounds and validates all 50.

## Verification (user runs play mode)
1. Compile → 0 errors.
2. Menu `ProjectC/Stations/Life Support/5. Build All` → console report
   `50/50 prefabs, 0 problems`.
3. Open any prefab: moving parts animate in play mode, loops audible within
   ~20 m, VFX visible at anchors, no floating parts or empty material slots.
