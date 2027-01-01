# Sunrise

🌐 **Language:** [🇬🇧 English](./README-English.md) | [🇷🇺 Русский](./README-Russia.md)

SCP:SL anti-cheat that actually works.

Created to prevent common exploits and add server authority in places where it lacks.

**Defeated cheats:** Silent aim, Spinbot, Wallhack (players, spectators & pickups), Item pickup through walls, FastPickup, BigStep, NoRecoil, Tesla Gate bypass, Door / Locker / Elevator Manipulator, and [common exploits](#-common-exploit-patches).

---

[![Downloads](https://img.shields.io/github/downloads/ui2506/Sunrise/total?label=Downloads&color=333333&style=for-the-badge)](https://github.com/ui2506/Sunrise/releases/latest)
[![Discord](https://img.shields.io/discord/1277301350828478525?style=for-the-badge&logo=discord&logoColor=f9f9f9&label=Discord&color=5865f2)](https://discord.gg/9nAaRVNCq3)

---

# Features

## 🔫 Server-Side Backtrack

> Silent aim doesn't aim, spinbots fire in random directions, fake rotation prevents aiming.
> Cheaters are forced to use aim lock, which is much easier to notice.

The default latency compensation system (Backtrack) in SCP:SL
allows shooters to send their own and the target's position and rotation at the moment of firing.
The server does minimal position validation and no rotation validation, opening the door for exploits like silent aim and shooting through walls.

We replace this default system with a more secure server-side solution, effectively eliminating the possibility of such exploits.

The system works by recording a precise history of each player's position and rotation. When a player fires,
the server no longer trusts client-provided data. Instead, it locates the closest valid entry in the player's actual historical data,
ensuring that only legitimate shots, based on real past positions and rotations, are processed.

## 🧱 Anti-Wallhack

> Significantly reduces wallhack effective range inside the facility.

In the base game, the server sends data about players from 36 meters away, regardless of walls or room boundaries.
Sunrise significantly limits this by introducing a visibility system based on room layouts.

Inside the facility, the server checks whether the target's room is visible from the observer's room, for example through an open passage.
In 15.0 Beta, Surface rooms sit outside the room grid, so the room visibility map does not apply there. When enabled, `RaycastAntiWallhack` checks line of sight between players on the Surface.

Edge cases like SCP abilities (e.g., SCP-049's sense, enraged SCP-096's targets, or SCP-939's hearing) and sound/light cues are respected to preserve vanilla gameplay mechanics.

### Raycast Anti-Wallhack

![Preview](https://github.com/ui2506/Sunrise/blob/master/Previews/RaycastWallhackPreview.gif)

Raycast Anti-Wallhack is an additional feature that complements the system by using raycasts to confirm visibility.
It yields almost perfect results, though it adds extra CPU work when many players are close together.
If needed, you can disable it separately in the configuration file.
It is recommended to use the `Benchmark` option in the config (which logs periodic stats and an average round summary on round restart) to measure performance on your server.

On custom maps, use the `Glass` layer (14) instead of `Default` (0) for the colliders of transparent or invisible primitives, including tinted windows.
Sunrise's visibility raycasts ignore colliders on `Glass` but treat those on `Default` as obstacles regardless of the material's opacity.

### Spectator Anti-Wallhack

The `SpectatorAntiWallhack` option restricts what spectators can see: spectators only receive player visibility that is currently visible to the living player they are watching (with a small ~0.3s delay when appearing).
During the death camera, a 30-meter radius is used. Overwatch still sees all players.

### Pickup Anti-Wallhack

The `PickupAntiWallhack` option hides ground pickups using room visibility and raycasts. Hidden pickups are excluded from the client's network observers, so their spawn and observer-based updates are withheld until they become visible. By default, they are hidden again when visibility is lost; set `PickupAntiWallhackKeepSeenPickupsVisible` to `true` to keep already-seen pickups visible.

Hidden pickups are checked about every 0.1 seconds and visible pickups are rechecked after 1 second (extra raycasts continue on the next update in crowded areas). Pickups within 3 units of the observer or a directly visible pickup are shown within the normal visibility range (30m indoors, 50m on Surface). Spectators mirror their target's visible pickups; Overwatch, radios, active SCP-244, active SCP-018, and thrown projectiles are excluded. Custom maps need correct collision layers, just like player raycast visibility.

## 📦 Pickup Validation & Anti-FastPickup

> Prevents picking up items through walls and picking up items faster than allowed.

By default, the server does not perform line-of-sight checks when a player attempts to pick up an item, allowing cheaters to grab items through walls, doors, and other obstacles.

The `PickupValidation` module validates pickups in two ways:
- **Line-of-sight check:** When a player starts searching a pickup (including ammo and dropped SCP-330 candy, excluding body armor and rescaled pickups), a raycast from the player's camera along their latest recorded look direction — with a latency- and TPS-compensated nearby sphere-cast fallback — must hit the requested pickup within 3 meters.
- **FastPickup detection:** Tracks the search start time against the expected search duration (`SearchTimeForPlayer`), accounting for player latency. Pickups that finish significantly early are blocked and handled via `FastPickupDetectConfig`.

## 🪜 Anti-BigStep

> Detects and blocks illegal upward step-up movement cheats.

The `AntiBigStep` module monitors client movement packets for sudden upward displacement that exceeds legitimate jump/movement velocity (while ignoring elevators, noclip, recent role spawns, and server position overrides).

When the module detects suspicious upward movement, it checks the new position against known unreachable spots (`BannedPositions`). These include Light Containment Zone corridor ceilings (above 3.2m) and mapped spots in `HczMicroHID`, `HczTestroom`, `HczWarhead`, and `HCZ_Intersection_Junk`.

- **BigStep** triggers at most once every 10 seconds per player if the new position is in a restricted area.
- **Possible BigStep** triggers at most once per second per player elsewhere.

Sunrise restores the player's server position in both cases, even during the cooldown.

If you notice other common BigStep spots that should be covered, feel free to open an issue on [GitHub Issues](https://github.com/ui2506/Sunrise/issues).

## 🎯 Anti-NoRecoil

> Detects sustained weapon bursts with unnaturally low recoil.

The `AntiNoRecoil` module analyzes sustained firing bursts using recorded aim history (`BacktrackHistory`), compensating for steady aim movement and skipping shots near vertical pitch limits.

When a burst produces unusually low aim deviation across repeated firing intervals, it triggers the action configured in `AntiNoRecoilDetectConfig`.

## ⚡ Server-Side Tesla Damage

> Prevents cheaters from bypassing Tesla Gate damage.

In the base game, Tesla Gates rely on clients to report themselves getting hit.
Cheaters can exploit this, making them fully immune to Teslas.

Sunrise adds a hybrid server-side system. The plugin simulates Tesla Gate bursts on the server for a decreased duration to account for latency,
tracking players in the shock area while the server-side burst is active. After a short delay, it verifies if players reported the damage as expected.
If a player did not report the damage, the server forces Tesla damage to be applied.

## 🚪 Interaction Validation (Doors, Lockers, Elevators & Handcuffs)

> Blocks attempts to handcuff players through walls or use doors, lockers and elevator panels without looking at them.

Both settings are enabled by default and can be changed independently.

- `DoorInteractionValidation` checks that the player is looking at the selected door button, locker compartment or elevator panel.
- `HandCuffValidation` checks that the player has a clear line of sight to the person they are handcuffing.

Sunrise casts a ray from the player's camera along their latest recorded look direction. To account for high ping or low server TPS, Sunrise can check a nearby point. A second ray must reach the same collider without hitting an obstacle first.

## 🚨 Karma and detection reports

Sunrise tracks karma by user ID. Each detection that contributes to karma adds `karma_points` for `karma_duration` seconds. Points expire independently and survive reconnects within the same round.

| Detection | Configuration block | Default points | Default duration | Default immediate action |
| --- | --- | ---: | ---: | --- |
| Possible BigStep | `possible_anti_big_step_detect_config` | 10 | 60 s | None |
| FastPickup | `fast_pickup_detect_config` | 20 | 60 s | None |
| NoRecoil | `anti_no_recoil_detect_config` | 0 | 0 s | Ban |
| BigStep | `anti_big_step_detect_config` | 0 | 0 s | Ban |

Setting either the points or duration to `0` disables scoring for that detection only. Reports and immediate actions still work. A `detect_action` of `Ban` always skips scoring.

Each time a player gains points and the new total is at least `max_karma_count` (default 100), Sunrise applies `karma_action` (`Ban` by default, `Kick` or `Kill`). A karma ban uses `detect_ban_duration` from the triggering detection.

Set `max_karma_count` to `0` or `karma_action` to `None` to disable karma. Immediate actions still apply.

Configure staff reports and Discord notifications per detection with `detect_report` and `detect_webhook`.

When upgrading from the warning system, check `detect_action`, `karma_points` and `karma_duration` in each existing block. LabAPI preserves saved values. Missing karma fields in an existing block default to 10 points and 60 seconds.

## 🩹 Common Exploit Patches

- **SCP-3114 item use exploit:** Prevents SCP-3114 from shooting firearms or using usable items.
- **Handcuffed inventory exploit:** Prevents disarmed (cuffed) players from equipping items.

---

# 🛠️ Installation

1. Download `Sunrise.dll` and `0Harmony.dll` from a [Sunrise release for SCP:SL 15.0](https://github.com/ui2506/Sunrise/releases).
2. Place `Sunrise.dll` in `LabAPI/plugins/<port>/` and `0Harmony.dll` in `LabAPI/dependencies/<port>/`. Replace `<port>` with your server's port.
3. Start the server. LabAPI generates the configuration file the first time Sunrise loads.

This branch targets LabAPI 2.0.0-beta.2 and Harmony 2.4.3. LabAPI ships with the dedicated server. [LabAPI installation guide](https://github.com/northwood-studios/LabAPI/wiki/Installing-Plugins)

## Plugin configuration

All anti-cheat features are enabled by default.

1. Open `LabAPI/configs/<port>/Sunrise/config.yml`.
2. Set `max_karma_count` and `karma_action` for the shared threshold. Configure `detect_action` separately for each detection.
3. Save the configuration and restart the server.

## If server TPS drops

1. Set `benchmark: true` in the configuration of a server with many players and restart it.
2. Wait for a busy round to end and the next round to load.
3. Open the server's `.txt` log file in `LocalAdminLogs/<port>/`.
4. Search for `[AutoBenchmark] Average load over round`.
5. Check which features have the highest load percentages and decide which ones to disable.

---

# 🤝 Community & Contributions

If you want to contribute or just like the project, feel free to join the [Discord server](https://discord.gg/9nAaRVNCq3).
See [CONTRIBUTING.md](../../CONTRIBUTING.md) for more information.

---

# 📄 License

Sunrise is licensed under the MIT License.
You are free to use, modify, and include this project (or parts of it) in private or commercial projects.

See [LICENSE](../../LICENSE) for full legal terms.
