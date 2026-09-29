# Fluent Folder Library

240 custom folder icons in eight collections of 30. The library uses soft, stylized 3D forms based on the Windows 11 folder silhouette. All PNG and ICO files have real alpha transparency.

Open [the gallery](index.html) to browse, search, switch backgrounds, and download individual files.

| Collection | Folder |
| --- | --- |
| Colors | `colors` |
| Materials | `materials` |
| Creative apps | `apps-creative` |
| Development apps | `apps-development` |
| Productivity apps | `apps-productivity` |
| Work concepts | `concepts-work` |
| Life concepts | `concepts-life` |
| Digital concepts | `concepts-digital` |

## Files and use

- `png/<collection>/`: 512 × 512 RGBA exports for each delivered icon.
- `ico/<collection>/`: Windows icons with 16, 20, 24, 32, 40, 48, 64, 128, and 256 px frames.
- `templates/folder-master.png`: the blank generated master at its original 1254 × 1254 resolution.
- `templates/folder-master.ico`: the blank master in the same nine Windows sizes.
- `templates/windows-11-folder-reference.svg`: the unchanged vector reference used for the master.
- `previews/`: all icons at larger sizes and actual 16, 24, and 32 px ICO frames on light and dark backgrounds.
- `catalog.json`: names, stable IDs, collections, and file paths.
- `generation.json`: exact generation prompts, source hashes, revisions, and export details.
- `validation.json`: file, native Windows loading, visual review, and browser results.

Import the ICO files with Icon Replacer's collection import, or choose an ICO through a folder's Windows customization settings. PNG files are previews and source assets; use ICO files for Windows folder icons.

The export aligns the folder silhouettes to a shared canvas and baseline. Each ICO frame is reduced from its large source with Lanczos filtering in premultiplied alpha. Small frames are embedded directly, without an extra resize by the ICO writer. No sharpening or hard alpha threshold is applied to the visible artwork. At 16 px, complex emblems naturally carry less detail.

All 240 icons were reviewed at 16, 24, and 32 px on light and dark backgrounds. Windows loaded all nine sizes for every icon and the master: 2,169 native loads with the expected dimensions and 32-bit color. The gallery loaded all 240 previews, and its search, theme, size, and download controls were checked in a desktop browser. Applying icons through Explorer remains a separate integration check.

## Sources and authorship

The shape reference is [Windows 11 FOLDER.svg on Wikimedia Commons](https://commons.wikimedia.org/wiki/File:Windows_11_FOLDER.svg), a community vectorization by PantheraLeo1359531 of the Windows 11 23H2 folder from `imageres.dll.mun`. It is not an official Microsoft vector download. The source page records its attribution and public-domain status.

[Folder11](https://github.com/icon11-community/Folder11) inspired the idea of themed collections. Its collection artwork was not copied.

The master and the collection artwork were generated with OpenAI imagegen. App emblems are custom interpretations, not official logo files. App and product names identify their themes and remain associated with their respective owners.

The collection uses 40 selected sheets of six independent variants, with targeted revisions where needed. These are static icon sets. The full provider sources and spritesheet review artifacts are retained locally under `artifacts/icon-library-production/`; the public library contains the selected exports and their provenance.
