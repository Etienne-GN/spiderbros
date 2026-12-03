# Spider Bros

A dark co-op action platformer: spiders with guns and laser sabers, crawling on walls and
ceilings, swinging on silk, fighting their way through the insect world. Side-scrolling
co-op levels in the spirit of classic platformers, SpiderHeck-style weapons and controls.

Built with Godot 4.7 (.NET) and C#. Targets Linux and Windows desktop.

## Modes

| Mode | What it is |
| --- | --- |
| **Story** | Solo or 2P co-op levels with lives and checkpoints. Baron Vespa has taken Princess Lacewing; the brothers Itsy and Bitsy go after her. |
| **Waves** | Survive endless waves of bugs in an arena. Fallen spiders come back between waves. |
| **Versus** | Spider vs spider in an arena: free for all, people vs CPU, or 2 vs 2. Up to 4 spiders. |
| **Parkour** | No enemies, just you and the clock. |

All modes work locally (1-2 players on one screen) and online over LAN (2 players, plus
CPU spiders in Versus).

## Controls

| | Keyboard + mouse | Gamepad |
| --- | --- | --- |
| Move | A / D | Left stick |
| Climb / reel silk | W / S | Left stick |
| Jump | Space | A |
| Aim | Mouse | Right stick |
| Weapon | Left click | RT / RB |
| Web (hold to swing) | Right click | LT / LB |
| Throw weapon (hold empty-handed to recall) | Q / middle click | Y |

Local player 2 uses a gamepad. Without one, player 2 uses the arrows (move + aim), Enter
(jump), Right Shift (weapon), Right Ctrl (web) and / (throw).

## Layout

- `sim/`: the game itself as a **pure deterministic C# simulation** (no Godot, 16.16
  fixed-point math, seeded RNG): spiders, silk, weapons, bugs, CPU spiders, mode rules.
  Every peer steps it with the same inputs and stays bit-identical.
- `ArcadeCore/`: the reusable netcode carried over from the `nest` project: ENet session,
  lockstep loop with input delay and desync hashing, lobby handshake.
- `scenes/`: Godot side. Menu, game scene (input, camera, lockstep wiring), procedural
  renderer (`WorldView`, `SpiderRig` legs, `BackgroundView`, `Theme`), HUD.
- `tools/genlevels.py`: level builder. Levels are drawn with rectangle helpers and emitted
  to `sim/Levels.data.cs`: edit the script, then
  `python3 tools/genlevels.py > sim/Levels.data.cs`.
- `tests/SpiderSim.Tests`: NUnit tests (movement, silk, determinism per mode, CPU spiders).

## Build and run

Requires Godot 4.7.2 .NET (`godot-mono`) and the .NET 9 SDK.

```bash
dotnet build
dotnet test tests/SpiderSim.Tests
godot-mono --path .
```

Debug flags (after `--`), handy for screenshots and for testing online play on one machine:

```bash
godot-mono --path . res://scenes/Game.tscn -- --mode=versus --demo          # 4 CPU spiders
godot-mono --path . res://scenes/Game.tscn -- --mode=waves --net=host --bots=2
godot-mono --path . res://scenes/Game.tscn -- --net=join --addr=127.0.0.1
# also: --level=N --humans=N --bots=N --autoshot=out.png --frames=N
```

## Export (Linux / Windows)

Install the export templates first: download `Godot_v4.7.2-stable_mono_export_templates.tpz`
from the Godot release page and put the contents of its `templates/` folder in
`~/.local/share/godot/export_templates/4.7.2.stable.mono/`. Then:

```bash
mkdir -p build/linux build/windows
godot-mono --headless --path . --export-release "Linux" build/linux/spiderbros.x86_64
godot-mono --headless --path . --export-release "Windows" build/windows/SpiderBros.exe
```

Online play uses UDP port 4055; the host may need to allow it through their firewall.
