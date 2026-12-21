# LoftForge fuselage geometry API v1

[简体中文](API.md) · **English**

## Import or export in the hangar

1. Place a LoftForge part and open **Edit LoftForge stations** from its right-click menu.
2. Use **Copy JSON** to export its geometry, or copy a raw JSON object and choose **Paste JSON** to replace the editable draft. Importing is undoable and does not execute scripts or require an internet connection.
3. Check the preview, clearances, and attachment points, then choose **Apply to part** to commit the geometry. Colliders, symmetry partners, attachments, and FAR update at that point. Tank capacity is recalculated when the geometry changes. Part type, wall thickness, paint, and fuel settings are not stored in the JSON profile.

## Profile format

Start with the [example](example.json) and use the [JSON Schema](loftforge.schema.json) for the complete field list. The root object contains `format` (`loftforge/1`) and `stations`. Use metres and degrees, with numbers rather than strings. Required station fields are `y`, `width`, and `height`. Stations must be strictly increasing in `y`, at least 0.02 m apart, with a total span of 0.25–40 m and 2–128 stations. Local +Y points toward the nose; local −Z is up.

Use `power` for a superellipse (`2` is the default ellipse), or preserve `outline` when editing an exported custom polygon. The schema checks structure; the plugin additionally checks station spacing, outlines, and folding between adjacent stations. Passing the schema does not guarantee the absence of all self-intersections.

## C# integration

Reference `LoftForge.dll` and use the `LoftForge` namespace. Use JSON for interchange; the compiled profile string is the plugin's save format.

```csharp
if (LoftForgeApi.TryCompile(json, out string profile, out string error))
{
    LoftForgeApi.TryExport(profile, out string canonicalJson);
}
```

With the target part's station editor open on the Unity main thread, call `TryPreviewJson(json, out string error)` on that part's module. Success creates an undoable draft; the player still confirms **Apply to part**. `EditorBusy` means the editor is closed, a drag is in progress, or the paint panel is open. Other common errors include `Required`, `UnknownKey`, `GapError`, and `Fold`. A position after `@` is a zero-based parse offset.

Validate an example offline from the source root using the .NET 10 SDK:

```powershell
dotnet run --project Tests -c Release -- --validate docs/example.json
```

The command prints the compiled profile on success or an error and exit code 1 on failure.
