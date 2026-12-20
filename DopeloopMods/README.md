# Dopeloop Mods

非官方《Definitely Not Fried Chicken / Dopeloop》（v1.0.45）MelonLoader Mod 合集。  
中文说明在上，English version below.

[中文](#中文) · [English](#english)

---

## 中文

三个 Mod，一个仓库：**存档时间点**、**雇佣佣兵**、**工具箱**（时间/速度、批量经营、批量员工、按需求轮休的智能排班、袭击管理、数据百科、画质性能、金钱修改）。

> 本仓库包含源码、可直接安装的 DLL、文档和实机截图；**不包含**游戏本体、MelonLoader 二进制、用户存档或测试备份。

### Mod 列表

| Mod | 版本 | 快捷键 | 功能 |
| --- | --- | --- | --- |
| **DopeloopSaveMod**<br>[说明](docs/SAVE_POINTS.md) | v1.0.0 | `F8` | 存档时间点列表、保存当前进度、加载所选历史存档、返回主菜单（自动保存并重启游戏）。 |
| **DopeloopMercenaryMod**<br>[说明](docs/MERCENARIES.md) | v1.1.0 | `F9` | 4 种价格对应的装备方案，雇佣真正的守卫佣兵，最多 16 名；装备与人数随存档保存。 |
| **DopeloopToolbox**<br>[说明](docs/TOOLBOX.md) | v1.1.0 | `F10` | 7 个分页：时间/速度、批量经营、批量员工（含智能排班）、袭击管理、数据百科、画质性能、修改器。 |

三个 Mod 同时安装时的顶部工具栏：

```
[ 游戏修改器 ]  [ 存档时间点 ] [ 返回主菜单 ]  [ 雇佣佣兵 ]
       F10              F8                         F9
```

### 工具箱 v1.1.0 重点功能

- **时间/速度**：暂停、0.5x、1x、2x、4x、8x；设置当天时刻，或前后调整 ±1 / ±6 小时。
- **生产加速器（Mod 虚拟设备）**：产品进化速度 2x / 5x / 10x。
- **批量经营**：修复全部设备、补满员工需求、设备接受全部品质。
- **批量员工**：按职业（工人/守卫/工程师/清洁工）雇 1 名、雇满、解雇全部，使用游戏原生价格与容量。
- **智能排班**：每 0.2 秒读取每名员工的饥饿、膀胱、娱乐、卫生、精力。任一需求 ≤60 或平均 ≤65 就安排休息；同一地块最多 1/3 员工同时休息（紧急需求 ≤30 可优先休息）。休息满 60 个计时单位后调用游戏 `Wake()`，将全部需求恢复到最大值并返岗。读档后自动接续。
- **袭击管理**：显示活跃袭击组与敌人数，立即击退当前袭击，可选自动击退新袭击。
- **数据百科**：93 件装备的部位、强度、目录价与 Prefab，支持搜索、筛选和翻页。
- **画质性能**：画质等级、帧率上限、VSync、MSAA。
- **修改器**：加钱、减钱、设为余额、清零；以及运行时修改开关的一键重置。

![工具箱：智能排班](docs/screenshots/toolbox_staff_smart_schedule.png)

### 截图

<p>
  <img src="docs/screenshots/save_points.png" width="420" alt="存档时间点面板">
  <img src="docs/screenshots/mercenaries.png" width="420" alt="雇佣佣兵面板">
</p>
<p>
  <img src="docs/screenshots/toolbox_operations.png" width="420" alt="工具箱：批量经营">
  <img src="docs/screenshots/toolbox_wiki.png" width="420" alt="工具箱：数据百科">
</p>

更多截图：[docs/screenshots](docs/screenshots)

### 安装

环境要求：

- Windows / Steam 版 Definitely Not Fried Chicken（Dopeloop）**v1.0.45**。
- 游戏目录已安装 **MelonLoader 0.7.3（IL2CPP）**。本仓库不附带 MelonLoader。
- .NET 6 或更新运行时（供 MelonLoader 的 `net6` 组件使用）。本机使用 .NET 7 + `rollForward: Major` 的 runtimeconfig。

安装步骤：

1. 安装 MelonLoader 并至少启动一次游戏，确认已生成 `MelonLoader\Il2CppAssemblies`。
2. 把 [`dist/Mods`](dist/Mods) 中的三个 DLL 复制到游戏目录的 `Mods` 文件夹（与 `DNFC.exe` 同级）：
   - `DopeloopSaveMod.dll`
   - `DopeloopMercenaryMod.dll`
   - `DopeloopToolbox.dll`
3. 也可以直接使用 [`dist/DopeloopMods_v1.1.0.zip`](dist/DopeloopMods_v1.1.0.zip)：里面是三个 DLL 和简版安装说明，把其中的 `Mods` 文件夹合并到游戏目录即可。
4. 通过 Steam 启动游戏并加载存档。顶部会出现三个入口，分别按 `F8` / `F9` / `F10` 打开。

旧版单 Mod 发布包位于 [`dist/releases`](dist/releases)。DLL 与压缩包的 SHA-256 在 [`dist/SHA256SUMS.txt`](dist/SHA256SUMS.txt)。

### 从源码构建（可选）

项目引用本机游戏目录里的 MelonLoader 生成程序集，默认 `GameDir` 为 `E:\SteamLibrary\steamapps\common\Dopeloop`；其他路径用 `-p:GameDir=...` 覆盖：

```powershell
dotnet build mods/DopeloopToolbox/DopeloopToolbox.csproj -c Release -p:GameDir="C:\Path\To\Dopeloop"
dotnet build mods/DopeloopMercenaryMod/DopeloopMercenaryMod.csproj -c Release -p:GameDir="C:\Path\To\Dopeloop"
dotnet build mods/DopeloopSaveMod/DopeloopSaveMod.csproj -c Release -p:GameDir="C:\Path\To\Dopeloop"
```

`dist/Mods` 已包含适用于 v1.0.45 的预编译 DLL，不构建也可以直接使用。

### 仓库结构

```
DopeloopMods/
├── README.md
├── LICENSE
├── .gitignore
├── dist/
│   ├── Mods/                    # 可直接安装的 DLL
│   ├── DopeloopMods_v1.1.0.zip  # 三个 Mod + 安装说明
│   ├── SHA256SUMS.txt
│   └── releases/                # 单 Mod 发布包
├── docs/
│   ├── TOOLBOX.md
│   ├── MERCENARIES.md
│   ├── SAVE_POINTS.md
│   └── screenshots/
└── mods/
    ├── DopeloopSaveMod/         # 源码 + csproj
    ├── DopeloopMercenaryMod/    # 源码 + csproj
    └── DopeloopToolbox/         # 源码 + csproj
```

### 已知限制

- 工具箱的**批量经营**目前只有设备/员工维护类操作；一键补货、一键收获、地面清理尚未实现。
- **生产加速器**是 Mod 虚拟设备效果，不是可放置的实体建筑。
- **智能排班**是每 0.2 秒按当前需求轮休的实时控制器，不是提前数天的排班规划。地块 #1 上游戏不会让 Home 日程的员工离场，Mod 仍会在 60 个计时单位后通过游戏 `Wake()` 恢复需求。
- 读档后自动接续的智能排班没有保存开启前的原日程快照；在这种情况下关闭智能排班，会把受影响员工恢复到默认日程 0。
- **画质性能、游戏速度、生产加速、自动击退**只在本次运行有效（可用“快捷重置”或重启恢复）；金钱、雇佣/解雇、排班和佣兵随正常存档保存。
- 在长期存档上使用修改功能前，建议先用存档 Mod 的 `F8` 面板保存一个可回退时间点。

### 版本记录

- **DopeloopToolbox v1.1.0**：按需求轮休的智能排班、读档后自动接续，更新文档与截图。
- **DopeloopToolbox v1.0.0**：首个 7 分页工具箱。
- **DopeloopMercenaryMod v1.1.0**：$100 / $300 / $600 / $1000 四档装备方案，武器与护甲真实装备并保存。
- **DopeloopMercenaryMod v1.0.0**：初始 $100 佣兵雇佣面板（上限 16）。
- **DopeloopSaveMod v1.0.0**：存档时间点、加载所选存档、返回主菜单。

### 免责声明

这是非官方爱好者 Mod，与 Dope Games 无关；游戏内容与商标归其各自权利人所有。使用 Mod 的风险请自行承担，并请备份存档。

### 许可

本仓库的 Mod 源码与文档采用 [MIT License](LICENSE)，Copyright (c) 2026 uuik2020。
游戏本体、游戏截图与相关商标归 Dope Games 及其权利人所有，不属于本许可的授权范围。

---

## English

Three mods, one repository: **Save Points**, **Mercenaries**, and **Toolbox** (time/speed, production boost, batch operations, staff management, need-based smart scheduling, attack control, item encyclopedia, graphics shortcuts and money cheats).

> This repository contains source code, ready-to-install DLLs, documentation and in-game screenshots. It does **not** contain the game, MelonLoader binaries, user saves or test backups.

### Mods

| Mod | Version | Key | What it does |
| --- | --- | --- | --- |
| **DopeloopSaveMod**<br>[Docs](docs/SAVE_POINTS.md) | v1.0.0 | `F8` | Lists save time points, saves current progress, loads a selected historical save, and returns to the main menu (auto-save + game restart). |
| **DopeloopMercenaryMod**<br>[Docs](docs/MERCENARIES.md) | v1.1.0 | `F9` | Four priced equipment tiers; hires real Guard mercenaries, up to 16. Weapons, armor, roster and count persist in saves. |
| **DopeloopToolbox**<br>[Docs](docs/TOOLBOX.md) | v1.1.0 | `F10` | Seven tabs: time/speed, operations, staff (including smart scheduling), attacks, item encyclopedia, graphics/performance, cheats. |

Top toolbar with all three mods installed:

```
[ Toolbox ]  [ Save points ] [ Back to menu ]  [ Mercenaries ]
    F10             F8                            F9
```

### Toolbox v1.1.0 highlights

- **Time / speed**: pause, 0.5x, 1x, 2x, 4x, 8x; set the time of day, or step ±1 / ±6 hours.
- **Production accelerator (mod device)**: 2x / 5x / 10x product evolution speed.
- **Batch operations**: repair all appliances, refill all employee needs, accept all product quality bands.
- **Batch staff**: hire one / fill / fire all per employee type, at native prices and capacity.
- **Smart scheduling**: reads Hunger, Bladder, Fun, Hygiene and Energy for every employee every 0.2 seconds. Any need ≤60 or an average ≤65 puts that employee on rest; at most one third of a plot's staff may rest at once (urgent needs ≤30 can override). After 60 timing units the mod calls the game's `Wake()`, restoring all needs to maximum and returning the employee to work. The schedule auto-resumes after loading a save.
- **Attack management**: active attack-group and enemy counts, immediately clear the current attack, optional auto-repel for new attacks.
- **Item encyclopedia**: 93 items with slot, strength, catalog price and prefab name; search, filter and paginate.
- **Graphics / performance**: quality level, FPS cap, VSync, MSAA.
- **Cheats**: add, subtract, set or clear bank balance; reset runtime cheat switches.

### Screenshots

<p>
  <img src="docs/screenshots/toolbox_staff_smart_schedule.png" width="420" alt="Toolbox: smart scheduling">
  <img src="docs/screenshots/toolbox_time.png" width="420" alt="Toolbox: time and speed">
</p>

More screenshots: [docs/screenshots](docs/screenshots)

### Installation

Requirements:

- Definitely Not Fried Chicken / Dopeloop **v1.0.45** on Windows (Steam).
- **MelonLoader 0.7.3 (IL2CPP)** installed in the game folder. It is not bundled here.
- A working .NET 6 or newer runtime for MelonLoader's `net6` component. This project was tested with .NET 7 and a `rollForward: Major` runtimeconfig.

Steps:

1. Install MelonLoader and run the game once so `MelonLoader\Il2CppAssemblies` is generated.
2. Copy the three DLLs from [`dist/Mods`](dist/Mods) into the game's `Mods` folder (next to `DNFC.exe`): `DopeloopSaveMod.dll`, `DopeloopMercenaryMod.dll`, `DopeloopToolbox.dll`.
3. Alternatively use [`dist/DopeloopMods_v1.1.0.zip`](dist/DopeloopMods_v1.1.0.zip): it contains all three DLLs plus a short install guide. Merge its `Mods` folder into the game folder.
4. Launch the game through Steam and load a save. The toolbar entries open with `F8` / `F9` / `F10`.

Single-mod packages are in [`dist/releases`](dist/releases). SHA-256 hashes for DLLs and zips are in [`dist/SHA256SUMS.txt`](dist/SHA256SUMS.txt).

### Build from source (optional)

The projects reference MelonLoader-generated assemblies from your local game folder. The default `GameDir` is `E:\SteamLibrary\steamapps\common\Dopeloop`; override it with `-p:GameDir=...` for another path:

```powershell
dotnet build mods/DopeloopToolbox/DopeloopToolbox.csproj -c Release -p:GameDir="C:\Path\To\Dopeloop"
dotnet build mods/DopeloopMercenaryMod/DopeloopMercenaryMod.csproj -c Release -p:GameDir="C:\Path\To\Dopeloop"
dotnet build mods/DopeloopSaveMod/DopeloopSaveMod.csproj -c Release -p:GameDir="C:\Path\To\Dopeloop"
```

Prebuilt DLLs for v1.0.45 are already in `dist/Mods`; building is optional. Detailed docs are currently written in Chinese.

### Repository layout

```
DopeloopMods/
├── README.md
├── LICENSE
├── .gitignore
├── dist/
│   ├── Mods/                    # ready-to-use DLLs
│   ├── DopeloopMods_v1.1.0.zip  # all three mods + quick install guide
│   ├── SHA256SUMS.txt
│   └── releases/                # single-mod packages
├── docs/
│   ├── TOOLBOX.md
│   ├── MERCENARIES.md
│   ├── SAVE_POINTS.md
│   └── screenshots/
└── mods/
    ├── DopeloopSaveMod/         # source + csproj
    ├── DopeloopMercenaryMod/    # source + csproj
    └── DopeloopToolbox/         # source + csproj
```

### Known limitations

- Toolbox **batch operations** currently cover appliance/employee maintenance only. One-click restock, harvest and floor cleaning are not implemented yet.
- The **production accelerator** is a mod-side virtual device effect, not a placeable building.
- **Smart scheduling** is a live needs-based rotation controller, not a days-ahead planner. On plot #1 the game keeps Home-schedule employees on-site; the mod still restores their needs with the game's `Wake()` after 60 timing units.
- A smart schedule that auto-resumes after loading a save has no original pre-enable schedule snapshot. Turning smart scheduling off in that session returns affected employees to default schedule 0.
- **Graphics settings, game speed, production boost and auto-repel** are runtime-only (use "快捷重置" or restart the game). Money, hiring/firing, schedules and the mercenary roster persist through normal saves.
- Back up your save with the Save Points panel (`F8`) before using cheats on a long-running save.

### Version notes

- **DopeloopToolbox v1.1.0** — needs-based smart rest rotation, automatic resume after save reload, refreshed docs and screenshots.
- **DopeloopToolbox v1.0.0** — first 7-tab toolbox.
- **DopeloopMercenaryMod v1.1.0** — four priced equipment tiers ($100 / $300 / $600 / $1000) with real equipped weapons and armor.
- **DopeloopMercenaryMod v1.0.0** — initial $100 mercenary hiring panel (up to 16).
- **DopeloopSaveMod v1.0.0** — save time points, loading a selected save, and return-to-main-menu.

### Disclaimer

These are unofficial fan-made mods and are not affiliated with Dope Games. Game content and trademarks belong to their respective owners. Use them at your own risk and back up your saves.

### License

The mod source code and documentation in this repository are licensed under the [MIT License](LICENSE), Copyright (c) 2026 uuik2020.
The game itself, game screenshots and related trademarks belong to Dope Games and their respective owners and are not covered by this license.
