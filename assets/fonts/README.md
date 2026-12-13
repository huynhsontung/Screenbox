# Screenbox Symbol Font

This folder holds the custom icons, in the [Unified Font Object](https://github.com/unified-font-object/ufo-spec) format, that are utilized across the application.

## Building the fonts

### Prerequisites

Install FontForge:

```powershell
winget install --id FontForge.FontForge --exact --source winget
```

Choose one of the following workflows to build the fonts.

### FontForge GUI

1. Start FontForge and open the font folder (`.ufo`) through the **Open** dialog.
2. Select `File` > `Generate Fonts... (Ctrl+Shift+G)`.
3. Select **TrueType** from the dropdown list.
4. In the **Options** dialog, clear all options except **TrueType Hints**.
5. Clear **Validate Before Saving**.
6. Select **Generate**.

### FontForge CLI

1. Open a terminal and navigate to the repository root folder.
2. Run:

   ```powershell
   ./scripts/Build-FontAssets.ps1
   ```

The generated font files are written to the `assets/fonts` folder.

### License

The font is licensed under the [SIL Open Font License, Version 1.1](OFL.txt).
