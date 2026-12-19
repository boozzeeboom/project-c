v0.3.0

Farm Lighting, Deep Mine Shafts & Cable Studio Polish

0.3.0 closes the December cycle: 623 commits from v0.2.10 (0.2.35 → 0.2.60 → 0.2.95 → 0.3.0). It is a systems-and-content milestone, not just art: GT crafting (622 items / 3,308 recipes), the voxel mine, the Cloud Navigator UI hub, the sound system, 900 NPC quests, economy 2.0, 59 Himalayan farms, the Steamworks district, global water and performance work T-PERF26-70. The detailed entries for those systems are below (v0.2.95 / v0.2.60 / v0.2.35); this entry covers the final 0.2.95 → 0.3.0 delta (11 commits, 19 Dec 2026).

Farm lighting
- T-FARMLIGHT01: PRIMUM_FARMLIGHT lamps added to all 60 FARM_GEN prefabs (4,845 light sources); HimalayaEast_Generated connected to the pool (6,982 sources total), ALIC group PRIMUM_FARMLIGHT (mult 20, OUT curve). Play Mode NOT RUN; pool cost risk (unknown, 3.4-14.3 ms estimate).

Deep mine generator (T-MINE-GEN02 / 02a / 02b)
- Scale 1.07, deep shaft with grotto (150 m; 10-300 range), elevator starting from the top, shaft doorway collider carved so CharacterController can enter, elevator entry unblocked, fall animation on ascent (IsGrounded now respects _onPlatform). Play Mode NOT RUN.

Cable Studio / WIRE (T-WIRE01)
- Fixed point/edit/connect modes; thick cable bundles with per-vertex thickness and scalable spread; applying thickness and bundle overrides to existing cable runs; per-run overrides and run selection in Edit mode; multi-select cable runs for group editing; chaotic bundle twist multiplier.
- Final version bump to 0.3.0 in BootstrapScene (versionText), autopilot package pin updated.

Notes
- Almost every 0.3.x feature is code+content+Edit-Mode verified, Play Mode NOT RUN (user verification pending).
- Floating Origin: working host rebase F8/F9/auto and pilot catalog 313 entries (missing=0), but runtimeRebaseReadiness remains NOT_READY.
- Multiplayer 2+ clients: audit T-MPREV01 only (docs); pure client does not start, ship boarding on a client is dead, FO is host-player driven, admin RPCs are unguarded, pickup/drop and economy are not transactional/idempotent, ship NetworkTransforms are not ServerAuthority, scenes X_4/X_5 are disabled/missing.
- Full reports: docs/dev/RETRO_v0.2.10_to_v0.3.0_2026-12-19.md and docs/dev/PROJECT_STATE_v0.3.0_2026-12-19.md.

----------------------------------
v0.2.95

GT Crafting, Cloud Navigator, Voxel Mine & Himalaya

The largest content-and-systems segment of the cycle (264 commits, 10-19 Dec 2026): GT01 crafting overhaul, Cloud Navigator integrations, the voxel mine, 900 NPC quests, global water, 59 Himalayan farms and T-PERF57-70. Everything below is compile/Edit-Mode verified; Play Mode NOT RUN unless noted.

Crafting GT01 (88 commits across 0.2.60-0.2.95)
- 622 GT items and 3,308 recipes (3,306 GT + 46 legacy; 3,354 recipe assets), 13 stations (6 legacy + 7 GT: Crusher, Smelter, FormingPress, Lathe, Wiremill, Assembler, ChemicalReactor), 7 blueprint items, OR/ANY ingredient slots, chemistry (125 recipes), molten/IL tiers, 42 food re-types, 34 new PF_Item icons (1,627 items with icons).
- One-screen Crafting UI: recipe browser with search/filters, item card "how to make / where used", goal chain tree, CnTip, states/CTAs, no emoji; Cloud Navigator integration (Kraft scene, recipe search, station chips, R in bag, map deep links).
- ItemRegistry 1,915/1,915 (1,916 with quest items), 622/622 reachability, 7 GT stations placed at Mira's workshop; skill gate is a Phase 2 stub (INT only). Manual Play Mode path/Bake/F8-F9 pending; temp spec generators not fixed; 58 duplicate-output recipes in spec; .meta/gitignore clone risk.

Cloud Navigator (T-UI22, T-MCN01-03, T-RCN01-02, T-DCN01, T-CN01)
- Cloud Navigator becomes the main UI hub (Aura mod, 44 files): Map, Atlas, Skills, Market, Repair, Dialog, Craft, Quests, Ship, Calendar, Customisation, Rose. CN bound to P; legacy CharacterWindow disabled.
- Market/contracts as a unified three-column screen (search, buy/sell segment, filter chips, item/contract card, animations), Repair section, Dialog section (server NPC context, portrait/name/role/faction), drag & drop equip/unequip/compare, shared UI stack and focus guards.
- T-UI22 "Liquid Cloud" unified style for ~25 windows (glass veil + halo, motion, reduced-motion, sorting table, ScaleMode 1920x1080 Match 0.5); T-UI21 CloudToastView/Lane (9 notification types); T-UI23 radial pickup/removal HUD (self-check 53/53); T-UI19 Atlas, T-UI20 Liquid Cloud backgrounds.

Voxel mine T-VOX00-38 (41 commits)
- Portal scene MineScene_0_0 (outside the 6x4 grid, portal at Mira in WorldScene_0_0), shared world (seed + delta journal, late-join snapshot), block 1x1x1 m, chunk 16^3.
- Core (9 files): potential generator, GT veins v2 (20 seeds, 12 ores, 10 active defs + 3 disabled, indicator stones), reveal map, collapses, VoxelLight 0..15, cell shapes (Full/BeamX/BeamY/BeamZ/Slab/Corner), VoxelBeamSnap. Runtime 17 files: VoxelWorldHost (journal+seq, dig/beam/module validation, drops, broadcast, snapshot), VoxelMineWorldView, MinePortalService, VoxelMineSaveStore (VoxelMine.json v2), VoxelMineSfx/Lighting/BlockFx.
- Mesh modules (crate, barrel, 4 m rails, rail stop), dark SSAO mine renderer ProjectC_URP_Renderer_Mine, helmet/belt lamps, Stone item (2954), break progress/VFX (VoxelBreakOverlay), material-specific dig sounds + F11 volume, mine respawn, FO co-shift (T-VOX11), catalog 313 entries. Release gate: dormant until T-VOX10/11; Play Mode NOT RUN; electricity T-VOX40-45 after 0.3.x.

NPC content
- T-NPC-QUESTS: 900 quests (500 low / 300 mid / 100 high), 100 chains x 9, 200 roots, 5 guilds x 180, 300 item quests, 2 fail branches per quest, CR + guild rep + INT XP; 1,121 NPCs in roles, 20 CSV slices, 7,300 nodes / 22,800 edges. Validation 0/0; 1 residual major + P1 minor in FINAL_REVIEW; Play Mode NOT RUN.
- T-NPC-DIALOGUE: 1,132 authored DialogTrees for 1,133 NPCs (8 CSV families), 0 dangling edges; Ignatius unlocked_all node still unreachable; Play Mode NOT RUN.

Combat / knowledge / stats
- T-CB20 S0-S6: server skill gates (learned+known+weaponMask+throwRange/NoAmmo, SkillVisibility), server-owned hit moment with context snapshot, SkillCastStarted broadcast, animation contract (hitMomentSeconds/castDurationSeconds/applyRootMotion), CN UX and honest rejection toasts, RNG knowledge loss on death. Skill animations remain placeholder until Mixamo milestone.
- T-QKN01 / T-KNFACT01: server tracking sync, honest knowledge unlocks, fallback dialogs, reward broadcasts, map/house FO shift; VEIL factory knowledge (knownFactories, 500 m proximity, UnlockVeilFactory action, map/Atlas/CN layer). Some conditions are stubs (always false).

Economy & contracts
- Economy 2.0 rules (143 goods / 79 markets / 20 NPC ships): 1,000-day simulation baseline -1.23B CR -> tuned +10.30M CR (2,404 voyages); fractional regen, NPC market sales, seeded budgets, price guard, capacities, ship GUIDs (T-ECON06), market migration 1->2, loaded-scene market registration.
- T-CON01/02: 72 contract points on all farms, producer->consumer generation, distance-based deadlines, save migration, live timer countdown in both UIs. Free Traders market and canonical PRIMUM/farm prices (T-MKT-PRICE01). Play Mode NOT RUN.

World & atmosphere
- T-WATER01-06 global water: SEA=450 m, terrain remap 600/4400 -> 0/5000 with 55 basins (2.7% land below sea), single opaque unlit follower plane (GlobalWaterUnlit), FO hooks, VeilFactory/CommTowers >=650 m, 496/496 ruins reconciled, deathY=0. No swimming/reflections/rivers in v1; Play Mode NOT RUN.
- T-HIMALAYA01: eastern ridge, Central + Branch_1..10 ferries, 59 procedural farms on towers, 59 stations, 826 GENERATED_FARM_CROWD residents; T-FARMGEN02/03: 9 specializations, adaptive supports and 2,242 support assets; T-SUPPORT-TRUSS01/V2; T-MINE-GEN02.
- StwFill and Steamworks scene integration continued from 0.2.60; PrimumNavFrame navmesh and district house plates in WorldScene_0_0.
- T-DOCKPAD01-07: final pad system, 4 tiers, 71 objects, platform mover/auto-undock, 65 Himalaya dock station assets. Stage 07 Play test NOT RUN.
- T-PERF57-70: WorldScene_0_0 716 MB -> 26.83 MB binary Mixed, PRIMUM_CITY_BAKED, 46 rebased meshes binary-serialized, SupportCard (254k->2.6k verts), SignDistanceCuller/HLOD 1000 m, GTA crowd streaming (62 layouts / 2,848 records, 60/180 m rings, pools 96/256), ZonePollHub (72 market + 69 comm zones), async audio banks, combat/docking/FO spawn spikes removed. Play Mode NOT RUN; enter/exit Play not reduced (~74-100 s exit, ~100-118 s enter); object diet deferred.
- T-MPREV01 (audit only, 13 Dec): 9 docs, P0-P3 plan, no code changes. Floating Origin catalog 313 entries, missing=0; runtimeRebaseReadiness NOT_READY.

----------------------------------
v0.2.60

Steamworks District, Industry, Farms & Economy Rules

212 commits (3-10 Dec 2026): industrial content and world fill, companions, social skills/stats, economy rules, crowd combat and performance 40-56. Compile/Edit-Mode verified; Play Mode NOT RUN.

Steamworks district (in-game steampunk quarter, NOT Valve Steam)
- T-STEAM50-54: 50 procedural buildings STW_01..50 (residential/production/metalworks/civic/infrastructure/trade), 190 MECH_* mechanisms, 65 hinged doors, 30 procedural WAVs, 1,255 MeshColliders, LOD1 50 buildings (STW_HLOD_L1), lights/signs.
- T-STWFILL01-03: 2,069 district houses with unique A-N numbers and 3D address plates, PrimumNavFrame navmesh replacement. Blender audit 50/50, doors 65/65 passable.

Industrial stations & city props
- T-LIFE50/51: 50 life-support structures (101 moving parts, 18 WAV, 18 M_LS_* materials, 9 VFX kits, 9 props). T-VEIL01: 4 VeilFactory variants (A 60x44x66 m / 46,802 tris; B/C/D), procedural placement (39 in scene later), 14 WAV. T-WINDMILL01: hybrid windmill v3, 42.9 m, 32.6 m rotor, 33,170 tris, lightning VFX and procedural audio. T-AIRP01, T-WTRP01, T-WST01, T-SATD01, T-DOCKCRANE01, T-COMMT10 (10 comm towers 127-163 m with LODs, T-dialog link, map markers), T-CITYPROP01 (100 city props), T-STLOD01 (LOD1 for 39-40 station prefabs).

Farms, mines, companions
- T-FARMPARTS01: Farm_parts kit (18 prefabs) with LOD1/Box colliders. T-FARMGEN01/02: procedural farm generator from seed, 9 specializations, new buildings, adaptive support trusses, farm merchants/crowd, 23 boxed goods. T-SUPPORT-TRUSS01/V2: generated trusses to terrain, PORT_V3 supports. T-MINE-GEN01 + T-MINE-REV01: Mining_parts kit (container house, rail tunnel, cart, shaft elevator, props), strict tools (pickaxe/axe/geological hammer), rack at Mira, material-specific mining SFX. T-COMP01-03: companions — 2 base (flying sphere, ground crawler) + 20 mid-poly Blender companions, archetypes, rarity, variations, bonuses, progression, CompanionBench station, 20 recipes, 60 audio clips.

Stats, social skills, economy
- T-STATS-REV01: unified effective STR/DEX/INT calculation, XP for dialogs/trade/craft/gather/piloting/combat, real stat contributions (HP/gather speed, hit/crit/cooldowns, social/craft/knowledge).
- T-SOC-50: 50 social skills in 5 branches (BasicTalk, Barter, Persuasion, Leadership, Stargazer), effects wired into 15 systems.
- T-MKT-PRICE01: canonical prices, fees and assortment for PRIMUM and farms; Free Traders market on the mega-farm; T-CRAFT-REV01 (initial crafting review, 4 tables, 28 recipes, Ignatius), T-INV-ICON01/STACK01, T-RECIPE-AUDIT, T-KNOWLEDGE-PERSIST.
- T-SMITH20: 20 named PRIMUM blacksmiths (tables, dialogs, factions, placement at Mira); T-MERCH-DIAG: merchants and smiths returned to the street, shopfront from the street side, one-hit aggro.

Ships, UI, atmosphere, performance
- T-MOD05/06/07: 49 module catalog T1-T4, automatic external HULL scanner, all 49 low-poly module visuals; T-ENG03 engines/rotors on Albatross and Gigant; T-PAROM-28..32 ferry stations, no terminal turn; T-NS-DEPART6..10 + STAB01 (departure corridor, side locks, route climb, platform attitude); T-FENCE-ARCH01..07 + crash fix; T-ARM05 fit pass; T-SOUND16.
- T-UI19/20/21 + CN drag&drop/equip/customisation; T-SNOW01/02 procedural snow with occlusion; T-MOON01 moon sky pass; T-CONST01 sky dome refactor + Stargazer; T-WIND04 wind visual streaks; T-CLOUD60-65 storm refactor (auto-spawn, keep-out, lightning, turbulence, FBM/seed, far LOD, geometry growth spawn).
- T-PERF40-56: physics 40 Hz, door collider budget, VisibilityDirector without sqrt, ship layer 7, HLOD box bypass, incremental DetailDistanceCuller, NavLog zero-cost when disabled, T-LOD01b, T-CAM26 zoom fix. T-CROWD-PERF02/03 + T-CROWD-ID/HIT01-09/DET01: crowd dialog/damage/aggro/fighter promotion/pursuit, 36 animator budget.
- Engineering: WorldScene_0_0.unity removed from git (huge file) and added to .gitignore (11 Dec); Play Mode NOT RUN.

----------------------------------
v0.2.35

City Life, Sound Foundation & Ship Flight

136 commits (26 Nov - 3 Dec 2026): the first December segment — city NPC services, sound system foundation, armor/weapons production, ship flight and modules, altitude corridors, Floating Origin rebake, performance 26-39. Compile verified; Play Mode NOT RUN.

NPC services & items
- 80 named PRIMUM merchants (guild/free-trader/villager factions, gender-matched models, personal trade tables, placement in trade alleys, shop tab in dialog, sell-all test mode, reputation +0.1 per 100 CR) and the smith upgrade flow on ItemVariation (Bronze/Steel/Composite/Antigrav tiers); reputation pricing -75%..+100% and refusal at negative rep.
- T-VAR01 ItemVariationGenerator: deterministic seed+profile+item variations (rarity/quality/stats/price/durability), editor window, server API, JSON cache, self-test; not yet wired into pickups/loot/markets.
- T-ARM01/03a/04/04a/04b: 76 armor items from decimated/rebaked art with mirrored pairs and measure-based fitting; T-WPN03a/04: weapon/gadget decimation and 53 prefabs; T-ITEM-VIS01/02: 20 low-poly pickup archetypes, 3D drop visuals with itemId network sync, surface placement; T-CHAR-RES01 humanoid rig for residents.

Sound foundation T-SOUND01-15
- ProjectMixer/AudioMixProfile, listener on player camera, footsteps by surface/bones, world sound map (city/port/wind/ships), 120 crowd lines, 26 dispatcher lines, menu and distant music, city life/night, multilingual city/farm voices, distant metal banks (2x24), player character sounds (jump/breath/hit/damage/death; male/female voices), F11 runtime tuner with presets and VU meter; normalization tooling. Play Mode NOT RUN.

Ships & navigation
- T-SHIP-FLIGHT01: helmsman rework (server drive, class time scale 1/1.5/2.5/8, yaw 24/15/7/2 deg/s, side grip, lift limiter, command TTL 400 ms, axis modifiers). T-MOD05 catalog 49 modules T1-T4; T-CAPTAIN01 20 ship captains (models, deck patrol, loot key, dialogs); T-SHIPNAV01 deck navmeshes for 20 ships; T-SHIPDECK-03 exit without teleport; T-ALT01-04 altitude corridors 1200-4450 m with permits, HUD/map, warnings/voice, camera feedback; T-COMM-01/02 radio UI, scanner, antenna modules; T-GIGANT01 visual for the giant ship; T-ENG03 supplies engines.

World & systems
- T-FO09S Floating Origin 1-click catalog rebake + DDOL auto-classification; T-FO09W WorldAltitude; T-FO09U Primum navmesh in city frame; T-JITTER-NPC (10 commits) — user acceptance PASS 29.11, temporary probe removed. T-LOAD02/03 cold start/menu/loading overlay; T-ADM-10/11 item giveaway/credits/farm teleports; T-GEN01 procedural content draft; T-NAV-MEGAFARM01/ FARM-NPC01; T-WIRE01 initial Cable Studio (painted networks, baked ribbon meshes, sparks); T-CLOUD52-54 cloud reconstruction (noise, half-res, depth history, local trail, static jitter); T-UI18/03; T-NAME01 NPC names; T-EDITOR-NET01 Play Mode reload guard; T-EDITOR-SCENEVIEW-COMFORT.
- T-PERF26-39: regression fixes after 0.2.10 (physics death spiral, deck proxy leak, fleet CCD, 50 Hz ContractWorld.SaveAll, dialog/audio/ship/quest spikes, Primum traversal, lidar/knowledge/targeting), T-PERF29-39 captures.

----------------------------------
v0.2.10

Global Optimisation & Animation Research

Version 0.2.10 is a technical milestone. Where 0.2.0 filled the world with content, this one makes it run smoothly: 185 commits of profiling-driven fixes, a new cloud rendering pipeline, a finished port for Primum, mass character rigging — and honest animation research that was deliberately kept out of the build.

Performance (T-PERF01-25)
- A measure-first loop: small diff, clean compile, separate commit, Profiler capture from the user, then a documented verdict. Baseline: 21,842 colliders, 2,800 door controllers, 5,898 ms of trigger events and 30,180 KB of allocations in one frame.
- Trigger avalanche removed: ship console callbacks 2,082 + 10,786 -> 0 + 0, SendTriggerEvents self time 38.20 ms -> 0.189 ms (-99.8%), comm-zone callbacks 5,541 -> 0.
- Garbage cleanup: GetComponent null-error messages 202.9 -> 31.25 KB/frame (-85%), four trigger callbacks 65,703 KB -> 0 KB across 102,925 calls; FixedUpdate allocations 46 KB -> 0 B.
- Registries replace scene scans for doors, NPCs and chests: NetworkPlayer.Update 3.922 -> 0.886 ms, zone lookups 1.443 -> 0.258 ms; one global Physics.SyncTransforms per frame cuts wind cost 43.9% and NPC cruising 48.4%.
- NavMesh warnings 671 -> 18, shadow budgets 0.347 -> 0.159 ms (City) and 0.324 -> 0.172 ms (Ships), Floating Origin executor 0.1874 -> 0.0426 ms (-77%), editor gizmos self time 25.6 -> 10.3 ms.
- Latest capture: PlayerLoop median 21.33 ms. Routes differ between captures, so no strict A/B — the overall FPS gain is not attributed to the fixes.

Clouds v4 (T-CLOUD43-51)
- Seven stages on top of the volumetric renderer: dual-HG lighting with multi-scatter and powder, coverage/form/detail/stable noise layers, half-res raymarch with bilateral depth-aware upscale, temporal reprojection, sun-space self-shadowing with sun rays, and de-flickering behind ships.
- Displacement runaway capped and follow-target limited to the player's ship; cloud heights now survive Floating Origin rebases (T-FO09T). Zero shader errors at every stage; visual acceptance and GPU measurements for later stages still pending.

World, characters and ships
- Primum Port v2/v3 pipeline: the port is placed in WorldScene_0_0 with 216 renderers / 15 materials, zero URP/Lit slots.
- FENCE and SplineRoad: spline-based fence generator (steel bar and brick styles, 25/25 self-check) and generative roads with surface probing and colliders.
- 106/106 characters re-rigged as Humanoid avatars, including fingers; NPC catalogs (12k and 40k) also 106/106 with 0 errors.
- NPC ships: a FIFO departure queue with slot TTL, adaptive lift and chimney, plus eight course gates so ships leave the dock without colliding. Player is saved on the deck and regains control after exiting a ship.
- Day/night: profile cloning fixed (color drift came from writing hueShift into the asset); new color filters and isolated Volume profiles.

Research and infrastructure
- MotionBricks (T-MB01-06): a 49-commit investigation of NVIDIA's generative motion model. Baking, retargeting, root motion and a runtime sidecar all worked, but the result was no better than existing crossfades. Closed with a STOP verdict; no model, package or runtime code shipped.
- ELIO: a standalone web prototype of the board-game rules from the book, with an AI arena, headless balance runs and a research site.
- Player build compiles again (T-BUILD01); autopilot package pinned to a git source; URP light prefilter flags updated.

Notes
- Floating Origin rebasing still works, but runtimeRebaseReadiness remains NOT_READY.
- Play Mode verification after the last performance changes is performed by the user; the agent marks runtime checks as NOT RUN.
- Full retrospective: docs/dev/RETRO_v0.2.0_to_v0.2.10_2026-11-26.md.

----------------------------------
v0.2.0

World Content & Visual Fill

The world comes alive. Version 0.2.0 is a content milestone: the city of Primum is rebuilt as a real, walkable, optimized world, farms and ships get their final visuals, the UI is ported to the new v4-2 design, and loading/culling/lighting are tuned for performance. No new core mechanics — pure content and polish, as promised for 0.2.0.

Primum (the city)
- Primum rebuilt from raw import into merged, optimized prefabs: ~20k renderers reduced to ~1.2k, materials reduced 24,378 -> 7,081 slots (105 source names -> 45 targets + 31 variants), zero URP/Lit slots left in city and farms.
- 10,811 colliders generated for the city (houses 10,355 / base 74 / admin 382) so every building and alley is walkable and collidable.
- 2,363 doors placed as prefab instances with controllers — enter any building.
- 2,087 light sources with a nearest-light pool (<=96 active within 140 m) and day/night groups; lamps flicker individually; Forward+ rendering instead of the 4-light-per-object limit.
- HLOD: city triangles reduced 5.41M -> 267k (-95%) with L1 (>3 km) and L2 (>12 km) impostors; visibility director culls sub-pixel objects; city draw calls 46-48 at L1, 2 at L2.
- Y-up mesh rebase applied to 22 chunks (1:1 verified, max error 0.00003 m) so procedural materials read correctly on every face.
- House numbering and discovery: 534 house markers; opening a house's radius (15 m) reveals it on the map; farms always shown. Chart window gains "Houses" (discovered) and "Farms" layers.

Farms
- Farms 0-0, 0-2 (Timber), 0-3 (Rice), 0-4 (Cereal) and the Mega-Refinery 1 finished: M_PC_* material palette, doors and lamps as prefabs, static merges (90-121 batches per farm), colliders (up to 521 on farm 0-4).
- Mega-Refinery: 10,106 source meshes merged into 32 batches, 89 colliders (482k triangles, 0 degenerate), 500 door prefabs, 278 lamps, 9 material variants. Pending in-scene placement via Floating Origin pipeline.

Ships
- 17 NPC ships receive final reference visuals and rebaked deck navmeshes (Heavy, Medium, Light, HeavyII classes); Lorraine (class S) and Albatross get M_PC_* palette, merge and LOD.
- Ship "Gigant" — the largest ship in the game (floating city for 300+ people) — modeled and registered.
- Parom (ferry) routes: visual merge of parom + parom-ferma, client-side interpolation of cabin position, physics sync on cabin move, camera follows platform 1:1, edge-damping in meters so the cabin no longer flies straight over sagging cables. Trolley prefab prioritized over baked-in cabin; cabin preview at route stations (editor).
- HeavyII pilot shadow budget and LOD measured (LOD0 1538 / LOD1 235 / LOD2 104 draw calls).

UI (v4-2 port)
- Main Menu ported to the mod's v4-2 design: 3D atmosphere (sky, veil, ropes with ferry, dust, day cycle), smoke field, letter blow-out, altimeter ribbon, project blocks; fixes for tab readability, blur cascade, gamma blending; Inter font; fast first-click entry; world preload behind the menu; loading screen with progress on Start.
- Cloudy Navigator ("Cloud Map") ported steps 0-9 plus A7-A13: data feed, motion layer (48-pool), preview stage with its own camera, actions (quests, contracts, exchange-zone transfer), equipment slots, character preview with studio light, connection graph with sagging cables and sticker notes, calendar with notes, appearance button, skill learn/forget/slot binding, six combat slots, two graphs, navigation to calendar/relations/ship/cargo/quests.
- 168 new 2D icons imported as sprites and wired into asset Sprite fields across 17 categories (Actions, Categories, Combat, Contracts, Crafting, Equipment, Factions, Gathering, Knowledge, Map, NPC, Quests, Ship, Skills, Stats, Trade, Weapons).

Camera
- SpringArm camera reworked for moving platforms: samples through target history, anti-pop relative to target, 1:1 platform follow, lag applied only to local motion; no jitter on ferries.
- High-speed camera (admin run/noclip) no longer lags or jumps: lag capped at 2.5 m, snap removed, interpolation eased above 25 m/s, smoothing squeezed to 25% above 30 m/s.
- Broken zoom in ThirdPersonCamera prefab fixed (zoomStepPercent 50 -> 0.2, zoomChaseSpeed 50 -> 8).

Loading and culling
- World loading screen activates the scene after 0.9 with frames for rendering; background world preload disabled in MainMenu.
- Culling final acceptance (T-CULL01): Stage 8 PASS at 2,229 draw calls (from 27,131 on the heavy city pose), visibility director, shadow budget, HLOD switching. Light tracks L1-L6 closed (fade-in 0.15 s accepted, fade-out 0.30 s rejected by hold gate).
- Ship and door culling under GRD via VisibilityDirector.

Houses and map
- House numbering and discovery: 534 numbered house markers; discovering a house (15 m radius) reveals it on the chart; farms always shown; chart gains "Houses" (discovered) and "Farms" layers.

Notes
- Floating Origin rebasing works (F8/F9 pass on Primum, farms, ships) but runtimeRebaseReadiness remains NOT_READY (contracts/partial runtime evidence) — unchanged from 0.1.91.
- NPC navigation unchanged (LOS 97% from 0.1.90); terminal pain (docks) is the next focus.
- Play Mode verification is performed by the user; the agent marks runtime checks as NOT RUN.

----------------------------------
v0.1.45 

World, Ships & Named Crews
Since v0.1.31, the project has expanded with improved world and ship data, corrected FBX engine and propeller pivots, and a server-authoritative named crew system for NPC ships. Named pilots, ship-local crew manifests, deck anchors, ship attachment, spawning, and captain identities are now in place. Outside the Git history, the Primum port received a full blocking and low-poly pass, and the first light ship was modeled in low-poly style.
----------------------------------
v0.1.31

Markets & Contracts

Full contract lifecycle: board offers, active contracts, and completed records are now handled separately, so board updates no longer affect contracts you've already accepted.
New Receipt flow: Accept → Claim Cargo → Transport → Submit.
Contract cargo is now locked to its contract — it can't be sold, unloaded, or used in another contract.
Delivery completion is verified server-side (owner, state, location, ship, and exact cargo amount) before rewards are granted.
If a save fails, the whole economic operation rolls back — no partial states, no duplicate rewards or debt.
Distance data added for 12 market zones.
Factions

Faction identities moved to a stable data layer with data-driven combat relations.
Quests

First onboarding quest (Onboarding Alfa) now works end-to-end: pickup, NPC dialogue, objectives, and rewards.
Quests tab redesigned in the character window.
The stakeout/spy HUD now shows all objectives of the quest you're tracking.
Quest dialogue and objectives localized (RU/EN).
UI & Interaction

Contextual interaction hints (Talk/Use) for NPCs and world objects.
Gameplay input is now blocked while menus are open (dialogue, market, inventory, crafting, skill trees, customization, comm panel) — no more accidental attacks.
Trade / NPC Ships

Random NPC cargo trade mode.
Cargo limits now scale from the assigned ship.
World

Ship and cargo setup pass; minor world adjustments.

----------------------------

0.1.20 - # Markets & Contracts — Core Refactoring Stage Completed
As part of the contract system audit, we fixed several issues that could lead to the loss of active contracts, rewards being issued without cargo delivery, and state desynchronization after a save error.

## What Was Wrong
Previously, board offers, active contracts, and completed records shared the same logic. Because of this:
* **Contract list regeneration** could delete an already accepted contract.
* **A failed contract** could continue to occupy an active slot.
* **A delivery contract** could be completed without the cargo being correctly written off.
* **A Receipt contract** lacked a fully functional issue-and-return lifecycle.
* **A persistence error** could save only a partial economic operation.

## What Changed
### Separated the Contract Lifecycle
Available offers, player's active contracts, all contract records, and completed/failed contracts are now stored separately. This allows for safe board updates without affecting already accepted contracts.

### Made Delivery Completion Server-Authoritative
Before completion, the server now verifies the owner, contract state, location, ship, and exact cargo amount. Cargo is written off before rewards are granted. If an error occurs at any stage, the state rolls back.

### Implemented Full Receipt Flow
Receipt contracts now follow this sequence:
```text
Accept Contract → Claim Cargo → Transport → Submit Contract
```
Cargo is issued via a distinct operation and marked as belonging to a specific contract, player, and ship. This cargo cannot be sold separately, unloaded, or used in another contract. 

Upon cancellation or expiration, the cargo returns to the reserve. If the cargo was never issued, no debt is incurred.

### Added Global Rollback for Persistence Errors
When a save fails, not only the contract data is rolled back, but also related assets:
* Cargo
* Credits
* Debt
* Active indexes
* Receipt ownership metadata

This prevents partially applied economic operations.

### Updated Network and UI
Added a distinct RPC operation for claiming Receipt cargo and verifying ship ownership and zone. The UI now features a cargo claim button, a `[CONTRACT]` indicator, and locks preventing manual unloading of contract cargo.

### Updated Configuration
* Contract timers moved to `ContractCatalog`.
* A full distance graph has been calculated for 12 deployed `MarketZones`.
* Two locations without a fully functional `MarketZone` remain disabled.

## Results
The contract system is now significantly better protected against:
* Disappearance of active contracts
* Duplicate reward payouts
* Completion without cargo
* Sale or loss of Receipt cargo
* Partial state saving
* Duplicate debt or reward accrual

------------------------------------------------

✅ 0.1.15 — Quests, Character & Main Menu (Complete)
In short: quests work end-to-end, switching your character's gender is seamless, the main menu is more user-friendly, and the world remembers exactly where you left off.
• Quests: First onboarding quest (Onboarding Alfa) — full loop: pickup, NPC dialogue, objectives, rewards
• Quests: No duplicate rewards, turn-in only available upon completing all objectives, NPC proximity check
• Character: Male/female body model toggle — model, skeleton, and animations swap entirely; skills remain fully functional after switching
• Main Menu: Language selection, external link buttons, changelog, version display, settings panel, solo-dev notice
• Saving: Ship position preserved when returning to menu, ship keys, equipment persistence
• Camera: Stable spring-arm camera
• Visuals: Personalized edge detection
A post-apocalyptic sky MMO sandbox inspired by the book Integral Pyavitsa. Survivors live on floating islands high above the Cloud Sea. You are a trader and a pilot: take on cargo, haul it through storms and wind corridors, fight off pirates, invest in your ship — and set off again.
Trade → Fly → Fight → Upgrade → Battle
The game is currently at version 0.1.0 — the foundation is in place. From here we move through milestones, each one a complete, playable stage.

-------------------------------------------------

✅ 0.1.0 — Foundation (Complete)
~4 months of development, 1,621 commits. Nearly the entire core has been built:
• Economy, combat, ships, quests — 90%+ of the codebase • Architecture designed for multiplayer from day one: "the server decides, the client displays" • A 480×320 km world, 24 zones, day/night cycle, thunderstorms • Cloud Ocean 3.0 — volumetric clouds, ship trails, storm cells, lightning • Content creation toolkit: quests, dialogues, and NPCs can be built with zero coding • Localization into 9 languages
➡ 0.2.0 — World Content. Hand-crafted quests, NPCs, routes, ship types. No new mechanics — pure content and polish.
🚢 0.3.0 — Visuals. Full ship and environment models replacing primitives.
⚔ 0.4.0 — Skills Come Alive. Animations and VFX for all combat abilities.
🎧 0.5.0 — First Start-to-Finish Playable Build. Audio and polish. A complete playthrough from beginning to end with comfortable visuals.
🖥 0.6.0 — Interface. UI/UX: HUD, menus, new-player onboarding.
🤝 0.7.0 — Co-op. Steam: friends, invites, up to 4 players.
🌐 0.8.0 — MMO. Server build. Dedicated servers: seamless world, accounts, anti-cheat.
🏆 1.0 — Release. Final visuals and audio. A fully polished co-op MMO.

--------------------------------------------------