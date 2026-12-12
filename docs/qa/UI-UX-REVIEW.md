# Icon Replacer UI review plan

12 December 2026 · Proposed work · Baseline `8bb5e97`

Start with restore targets and update accuracy. P1 means a risk of acting on the wrong item or a misleading state. P2 adds friction. P3 covers small clarity issues.

The evidence comes from nine English WinUI captures in `.scratch/ui-capture/views/` and the existing video summary `.scratch/ui-capture/review-library.jpg`. The offscreen host used synthetic data, dark mode and a 1280 × 800 DIP view. The PNGs are 1600 × 1000 pixels. Text scale is unknown.

## P1 · Identify the target before restoring its icon

In `library.png`, “Recent changes” gives a name and time beside each restore arrow. The full history in `recent.png` also shows the parent, type and state. Two folders named “Sketches” in different locations would look alike in the compact list. The sample has unique names, so this is a risk to reproduce.

[RecentCompactTemplate](../../src/IconReplacer.App/MainPage.xaml#L269) omits the parent. [RestoreAutomationName](../../src/IconReplacer.App/ViewModels/MainPageModels.cs#L133) uses the display name alone. [RestoreRecordAsync](../../src/IconReplacer.App/ViewModels/MainPageViewModel.cs#L411) acts on the record ID. The user needs to distinguish the records before invoking the command.

**Change** — Show enough of the parent path to tell matching names apart. Retain the target type. Expose the full target in the tooltip and accessible name. If space runs out, lead users to the full row before offering Restore.

**Accept when** two same-named targets in different folders can be identified with the pointer, keyboard and Narrator. Restore one test record. Only its state changes and its restore action becomes unavailable in both lists.

## P1 · Verify what the Store build tells users

`about.png` shows “Checks the latest published GitHub Release.” and “You're up to date”. The [About section](../../src/IconReplacer.App/MainPage.xaml#L978) always names GitHub. In Store builds, [CheckAsync](../../src/IconReplacer.AppModel/GitHubReleaseUpdateService.cs#L48) returns `UpToDate` without checking for a newer version. [CheckForUpdatesAsync](../../src/IconReplacer.App/ViewModels/MainPageViewModel.cs) turns that result into a claim users may rely on. This is a source finding. The capture simulates a direct release.

**Change** — Use the distribution policy to show “Microsoft Store manages updates” in Store builds. Omit the GitHub check and freshness claim there.

**Accept when** the Store package shows who manages updates without claiming a check ran. The direct build still distinguishes a current version from “Update available” with a version link, as in `about-update.png`.

## P2 · Identify skipped files

`library-warning.png` says “Some icons were skipped” and “2 files could not be previewed.” Users cannot tell which files to repair. [RefreshCoreAsync](../../src/IconReplacer.App/ViewModels/MainPageViewModel.cs) reduces each [catalog warning](../../src/IconReplacer.Core/IconCatalogWarning.cs) to a count.

**Change** — Add a keyboard-accessible details action to the warning. Show the path, collection and reason for each skipped file.

**Accept when** two invalid icons in different collections produce two identifiable entries. Valid icons stay visible. A clean refresh clears the warning and details.

## P2 · Explain an empty history

`recent-empty.png` shows a blank panel below “Recent changes”. Users cannot tell if history loaded. [RecentSectionRoot](../../src/IconReplacer.App/MainPage.xaml#L805) only contains a list. The library already says “No icon changes yet.” in `library-empty.png`.

**Change** — Reuse that message after a successful history load with zero records. Keep loading and error states distinct.

**Accept when** the message disappears with the first record. Preserve the “Applied” and “Restored” states and their different Restore button states in `recent.png`.

## P3 · Match counts to nouns

`library.png` and `library-no-results.png` show “3 icons in 1 collections”. The grammatical error persists during search. [ApplyCatalog and ApplyFilter](../../src/IconReplacer.App/ViewModels/MainPageViewModel.cs) use fixed plurals.

**Change** — Choose the icon and collection forms independently. Keep the filtered total visible.

**Accept when** “1 icon in 1 collection”, “3 icons in 1 collection” and “0 icons in 0 collections” all render correctly. Searching for “Travel” still shows “0 of 3 icons”.

## P3 · Describe the theme choice

`settings.png` says “Mica frames the window and Acrylic is reserved for navigation and command surfaces.” [SettingsSectionRoot](../../src/IconReplacer.App/MainPage.xaml#L840) describes materials without explaining the effect of “Use system setting”.

**Change** — Replace the material description with “Follow the Windows theme or choose Light or Dark for Icon Replacer.”

**Accept when** the text explains all three options and the radio group retains its “App theme” accessible name.

## Evidence limits and follow-up

The [fixture](../../scripts/ui-capture/IconReplacer.cs) skips library startup, so library commands lack a real path. It reuses app artwork and changes how history rows load. The video summary shows dim side rows becoming clearer as “Launcher” filters the gallery. Exclude disabled commands, repeated artwork and transient dimming from the defect count.

“Launcher” in `library.png` looks softer than the PNG tile. Compare a known multi-size ICO with the same artwork in PNG at the same display scale. Check the decoded size in `IconThumbnailCache.cs` before treating sample softness as a rendering defect.

For each fix, repeat the affected state and its recovery. Follow the [QA matrix](TEST-PLAN.md) and [accessibility checks](ACCESSIBILITY_ACCEPTANCE.md) for keyboard access, contrast themes and scaling. The captures do not establish input behavior, motion timing or packaged behavior.
