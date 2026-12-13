# Hollow Knight: Smash C-Stick (Right Stick Aerials)

![Smash C-Stick Banner](assets/banner.jpg)

[![Nexus Mods](https://img.shields.io/badge/Nexus%20Mods-Hollow%20Knight%20%23350-da8e35?style=flat-square)](https://www.nexusmods.com/hollowknight/mods/350)
[![Release](https://img.shields.io/github/v/release/Purre1y/HollowKnight-SmashCStick?style=flat-square)](https://github.com/Purre1y/HollowKnight-SmashCStick/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg?style=flat-square)](LICENSE)

A lightweight **BepInEx 5** mod for **Hollow Knight** that brings true *Super Smash Bros.* **C-Stick 4-way directional attacks** to your controller's **Right Analog Stick** — with **ZERO air momentum loss**, even on **Back-Air**!

一款面向《空洞骑士》的轻量级 **BepInEx 5** Mod，为手柄右摇杆带来真正原汁原味的《任天堂明星大乱斗》**C-Stick 四向空招**手感——即使空中向前全速飘移时拉**空后（Back-Air）**，也**完全不会改变你的横向动量**！

- **Nexus Mods**: https://www.nexusmods.com/hollowknight/mods/350
- **Direct Download**: [GitHub Releases](https://github.com/Purre1y/HollowKnight-SmashCStick/releases/latest)

> Playing **Hollow Knight: Silksong (DLC Ready)**? Check out the sister mod **[Silksong-SmashCStick](https://github.com/Purre1y/Silksong-SmashCStick)** ([Nexus Mods #1474](https://www.nexusmods.com/hollowknightsilksong/mods/1474)) with Auto-Crest 8-way aerials!

---

## Why a Mod instead of Steam Input / Macros? / 为什么要做成 Mod？

In vanilla Hollow Knight, turning around (`FaceLeft` / `FaceRight`) and reversing horizontal velocity (`rb2d.linearVelocity.x`) happen inside the same 50Hz `FixedUpdate -> Move()` physics step. External remappers (Steam Input, JoyToKey, hardware macros) have to inject a reverse Left Stick press to turn around, which inevitably pulls you backwards or misfires as a forward slash.

**Smash C-Stick** hooks directly inside `HeroController`:
- **Zero-Momentum Back-Air / Forward-Air / Up-Air / Down-Air**: Flips facing cleanly for Left/Right slashes without touching `rb2d.linearVelocity` — keep 100% of your forward air drift while slashing behind you!
- **L3 Tap-to-Charge + Right Stick Directional Nail Arts (`大劈 / 旋风斩 / 冲刺斩`, v1.1.0)**:
  - **Tap L3 (Left Stick Click) Once**: Arms a one-shot vanilla Nail Art charge (100% native charge speed & unlock rules; auto-disarms on damage/Focus/Spell/cutscene).
  - **When Fully Charged**: Flick Right Stick **Left / Right (`←` / `→`)** for zero-momentum **Left / Right Great Slash** (or **Dash Slash** while dashing!); flick **Up / Down (`↑` / `↓`)** for **Cyclone Slash** (when unlocked; otherwise cancels into Up-Air / Down-Air); or press native **Attack (`A`)** / tap **L3** again to unleash normally.
  - **While Still Charging (Not Full Yet)**: Flick Right Stick in **ANY** direction or press native **Attack (`A`)** to cancel immediately into an emergency aerial/slash with zero delay!
- **True Smash C-Stick Feel (60° Hysteresis)**: Single-trigger per flick with 60° angular hysteresis (releasing a diagonal never misfires an adjacent direction) + 120ms input buffer so attacks never drop during Quick Slash or pogo chains.
- **Full Vanilla Compatibility & Hardened State Checks**: Invokes vanilla `HeroController.DoAttack()` and trusts `CanAttack()` as the single source of truth (immune to stale PlayMaker `focusing`/`casting`/`superDashing` lockouts after boss interrupts), so **Quick Slash, Mark of Pride, Longnail, Grubberfly's Elegy, Fury of the Fallen, Wall Slash, Nail Recoil, and all 3 Nail Arts** work 100% natively.
- **Smart Ground Controls (Customizable)**:
  - **Mid-Air**: All 4 directions (Up / Down / Left / Right) fire instant zero-momentum aerial slashes.
  - **On Ground (default)**: Right Stick **Up** = instant Up-Slash (Up-Tilt); Right Stick **Left/Right** = instant horizontal slashes (Side-Tilts); Right Stick **Down** = instant vanilla Look-Down camera (great for checking ledges!); **Left Stick Up/Down** camera look remains 100% intact.
- **Works with Every Controller**: Reads InControl's native `rightStick` vector (Xbox, DualSense/DS4, Switch Pro, 8BitDo, etc.).

---

## Installation / 安装方法

1. Install **[BepInEx 5 (win x64)](https://github.com/BepInEx/BepInEx/releases)** into your Hollow Knight folder (`hollow_knight.exe` directory).
2. Download `HollowKnight-SmashCStick-v1.1.0.zip` and extract `BepInEx/plugins/SmashCStick.dll` into your Hollow Knight folder.
3. Launch Hollow Knight! Your right stick is now a Smash C-Stick.

*(To uninstall cleanly, simply delete `BepInEx/plugins/SmashCStick.dll`.)*

---

## Configuration / 配置项

After launching the game once, edit `BepInEx/config/com.smashcstick.hollowknight.cfg`:

| Key | Default | Description |
| --- | --- | --- |
| `Enabled` | `true` | Toggle the mod on/off / 开关 Mod |
| `ActivationThreshold` | `0.55` | Right stick flick magnitude to trigger (0.25–0.90) / 触发阈值 |
| `ResetThreshold` | `0.28` | Return-to-center threshold before re-triggering same direction / 回中重置阈值 |
| `InputBufferSeconds` | `0.12` | Input buffer window for responsive combos / 预输入缓冲时间（秒） |
| `AllowHoldRepeat` | `false` | `false` = Smash single-flick feel (60° hysteresis); `true` = hold to repeat / 推住是否连劈 |
| `NailArtTrigger` | `LeftStickToggle` | `LeftStickToggle`（推荐：点按 L3 开启单次自动蓄力，推右摇杆左右出大劈/冲刺斩、上下出旋风斩，未满蓄推任意方向或按 A 立即出紧急空招）/ `LeftStickHold` / `RightStickToggle` / `RightStickHold` / `NativeAttackOnly` / `Disabled` |
| `RightStickUpDownCyclone` | `true` | When fully charged & Cyclone Slash unlocked, Right Stick Up/Down triggers Cyclone Slash (`false` cancels into Up-Air/Down-Air) / 满蓄上/下推是否出旋风斩 |
| `GroundUpSlash` | `true` | Grounded Right Stick UP performs Up-Slash (Up-Tilt) / 地面上推出上劈 |
| `GroundSideSlash` | `true` | Grounded Right Stick LEFT/RIGHT performs Side-Tilt / 地面左右出横劈 |
| `GroundDownBehavior` | `LookDown` | Grounded Right Stick DOWN: `LookDown` (vanilla instant look-down) / `None` / `NormalSlash` / 地面下推行为 |
| `BlockRightStickLookUp` | `true` | Prevent right stick UP from triggering camera look-up / 屏蔽右摇杆抬头看镜头 |

---

## Building from Source / 从源码编译

```powershell
.\build.ps1 -HollowKnightDir "D:\SteamLibrary\steamapps\common\Hollow Knight"
```

## License

MIT License — see [LICENSE](LICENSE).
