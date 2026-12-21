# LoftForge

[简体中文](README.md) · **English**

Procedural fuselages for KSP 1 with live cross-section editing, a JSON geometry API, and FAR support.

## What it does

Build a complex fuselage as a single part. Edit its cross-sections directly in the hangar and preview the draft before applying it. Applying updates the mesh, colliders, attachment points, and FAR geometry when FAR is installed.

- Three part types: open duct, closed hollow fuselage, and integral fuel tank.
- Edit 2–128 stations along a 0.25–40 m fuselage. Adjust station position, size, tilt, and roll; choose one of five transitions between stations.
- Use rounded profiles or editable 4–32-point polygons with per-edge curves and optional symmetry. Select finishes and colors with RGB or HEX.
- Version 0.9.0 adds JSON import and export for cross-section geometry and a C# API for external tools. Importing JSON updates the draft, not the committed part.

![The three LoftForge fuselage parts in KSP](docs/Skins.png)

[Part and profile diagram](docs/Parts.svg) · [Hangar editor](docs/StationEditor.png) · [Paint panel](docs/Paint.png) · [Changelog (Chinese)](CHANGELOG.md)

## Install and use

1. Copy `GameData/LoftForge` from the install ZIP into the KSP `GameData` directory. When upgrading, back up and replace the entire old `LoftForge` folder instead of merging folders.
2. In the editor, find a LoftForge part under **Structural**. Place it, right-click it, and select **Edit LoftForge stations**.
3. Edit the stations in the hangar, or choose **Paste JSON** to import a profile. Check the draft, then click **Apply to part**. Use **Copy JSON** to export the current draft.

The old P0 test part is no longer included. If a craft uses it, replace it before upgrading. P1 crafts retain the same internal part name, but dry mass and cost are recalculated for the current shell. Back up crafts before editing them: newer formats are not supported by older plugin builds.

**Optional integrations.** Install FAR and ModuleManager to have FAR analyze the generated geometry. Editing still works without FAR, but the plugin does not regenerate stock drag cubes to match the edited shape. RealFuels can manage fuel and capacity for the tank part when installed; review existing craft fuel settings after switching.

## JSON geometry API

[English API guide](docs/API.en.md) · [JSON Schema](docs/loftforge.schema.json) · [Example profile](docs/example.json)

JSON describes the fuselage geometry only. Part type, wall thickness, paint, and fuel settings remain separate.

## Build and test

Use .NET SDK 10 and the .NET Framework 4.7.2 reference assemblies. Copy `local.props.example` to `local.props` and point `KspDir` at your KSP installation, or pass `-p:KspDir=...` when building.

```powershell
dotnet build -c Release
dotnet run --project Tests/LoftForge.GeometryTests.csproj -c Release -- GameData/LoftForge
```

The Release build stages the plugin under `GameData/LoftForge/Plugins` in this repository. It does not modify your KSP installation. To rebuild the DDS textures, run `node tools/build-skins.cjs` in a Node.js environment with `sharp` installed.

## License

Copyright 2026 AAA-driver-Yang

Original LoftForge code and assets are licensed under [Apache License 2.0](LICENSE). See [NOTICE](NOTICE). KSP, third-party mods, and their content shown in screenshots are not licensed by this project. The source repository does not ship KSP, FAR, or RealFuels assemblies.
