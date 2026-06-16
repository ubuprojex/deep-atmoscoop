# Deep Gas Extractor

A mod for **Solar Expanse** that adds the **Deep Gas Extractor** — an orbital building that pulls usable
amounts of **nitrogen** out of gas and ice giants.

## Why

Giving a planet a breathable atmosphere needs a lot of nitrogen, but in the base game nitrogen is painful to
source: **Titan** is essentially the only good supply, and it holds barely enough for a single world. The gas
giants are *full* of nitrogen, but a normal Orbital Gas Extractor (atmoscoop) harvests every gas in
proportion to how common it is — and the giants are ~99% hydrogen and helium-3, so you get almost no
nitrogen for your trouble.

The Deep Gas Extractor fixes that. It works like a standard atmoscoop but its intake is tuned to
**preferentially capture nitrogen**, so a few of them on the right planets can supply enough nitrogen to
terraform **multiple worlds** — without the tedium of scraping it together one source at a time.

## What it does

- Adds one orbital building, the **Deep Gas Extractor**, buildable on gas/ice giants.
- It scoops the giant's atmosphere like a normal extractor, but the haul is mostly **nitrogen** (with
  helium-3 as a useful byproduct).
- The giants' nitrogen content is rebalanced so the **ice giants — Uranus and Neptune — are the best
  sources**, with Saturn a solid secondary and Jupiter the weakest. (Flavour: the ice giants are rich in
  ammonia and other nitrogen compounds deep below their cloud tops.)
- Unlocked by the same research as the base game's Orbital Gas Extractor.

## Requirements

- **Solar Expanse** with **BepInEx** installed.
- **Teddit** (the Solar Expanse data-mod loader) — this mod uses it to register the building and apply the
  planet changes.

## Installation

Copy the contents of this repo's `plugins/` folder into your game's `BepInEx/plugins/` folder, so you end up
with:

```
Solar Expanse/BepInEx/plugins/
├── Deep Gas Extractor/                     (the plugin DLL + config)
│   ├── DeepGasExtractor.dll
│   └── DeepGasExtractor.cfg
└── Teddit/mods/Deep Gas Extractor/         (the building, research, and planet data)
    ├── facilities.yaml
    ├── research.yaml
    └── deposits.yaml
```

Then launch the game. Research the Orbital Gas Extractor technology (if you haven't already) and the Deep Gas
Extractor will appear in the orbital build menu.

> **Note:** the planet nitrogen rebalance reliably applies on a **new game**. On an existing save the giants
> may keep their original nitrogen amounts, but the building itself still works everywhere.

## Balance & configuration

The building costs about **10× a base atmoscoop** (1500 alloys, 200 polymers, 100 electronics, plus 200
exotic alloys) and runs at roughly **100× the throughput**, so one Deep Gas Extractor does the work of a
whole field of ordinary scoops.

Roughly how much of the haul is nitrogen, per planet (at default settings):

| Planet            | Nitrogen share of the haul |
| ----------------- | -------------------------- |
| Uranus / Neptune  | ~91%                       |
| Saturn            | ~76%                       |
| Jupiter           | ~56%                       |

Everything is tunable in `BepInEx/plugins/Deep Gas Extractor/DeepGasExtractor.cfg` under `[DeepAtmoscoop]`:

- **`Enabled`** — turn the nitrogen bias off (the building then behaves like an ordinary atmoscoop).
- **`NitrogenWeight`** — how strongly nitrogen is favoured. Higher = purer nitrogen but a smaller gap
  between planets; lower = more helium-3 byproduct but a bigger advantage for the ice giants.
- **`ThroughputMultiplier`** — overall extraction rate. Lower it if the default feels too generous.

## Building from source

Requires the .NET SDK. Point the build at your game install:

```bash
dotnet build Source/DeepGasExtractor/DeepGasExtractor.csproj -c Release \
  -p:SolarExpanseDir="/path/to/Solar Expanse"
```

The build compiles the plugin and copies it into `Solar Expanse/BepInEx/plugins/Deep Gas Extractor/`. The
Teddit data files (`facilities.yaml` / `research.yaml` / `deposits.yaml`) are not copied by the build — copy
them into `BepInEx/plugins/Teddit/mods/Deep Gas Extractor/` manually after editing.
