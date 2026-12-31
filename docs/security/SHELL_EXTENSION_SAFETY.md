# Shell extension safety

Status: implemented; monitored through native smoke proof
Date: 2026-12-31

## Rule

Explorer integration must be thin. The shell command should identify the selected Target, present bounded commands, and delegate mutation behavior to tested code.

## Allowed In Shell Path

- Determine whether selection is a supported folder or `.lnk`.
- Read the language from the app preferences, at most 2 KB.
- Add one menu entry with the app icon, for up to 64 selected folders and shortcuts.
- Start the packaged app with the selection and the pointer position.
- Return clear failure status.

## Not Allowed In Shell Path

- deep recursive scanning,
- network scans,
- blocking operations with no timeout,
- reading the icon library,
- arbitrary EXE/DLL icon extraction,
- heavy WinUI surfaces hosted inside Explorer,
- mutation logic duplicated from Core Engine.

## Failure Policy

If any selected item is not a local folder or a `.lnk`, the entry stays hidden. A failed start returns its error code and changes nothing.

Changes from the app and the CLI serialize by canonical Target path with a
bounded wait. A busy Target returns a retryable error instead of interleaving
`desktop.ini` or `.lnk` writes; unrelated Targets remain independent.

If restore-history persistence fails after a delegated mutation, AppModel
attempts compensation before releasing the Target lock. A failed compensation
returns both causes as a partial failure instead of reporting success or hiding
the unresolved Target state.

The same rule applies after restore: if the `Restored` status cannot be saved,
the recorded applied icon is reapplied before the lock is released, keeping the
Target consistent with the still-`Applied` durable record.

## Evidence

The native smoke test checks one entry in English and Spanish, its icon, its flags, folders, shortcuts, several items at once, and that a selection with an ordinary file shows nothing. The menu no longer reads the library, so its size does not affect the menu.

## Context-Menu Coexistence

`Test-MsixLifecycle.ps1` snapshots and hashes every non-Icon-Replacer context-menu registration before cleanup, after install, and after uninstall. It fails on any unrelated registry change or unexpected Explorer process restart. Every mutating invocation requires the explicit `-ApproveExplorerRegistration` switch. Fresh-install and interactive proof still require an uninstalled baseline. A separate `-UpgradeInstalledPackage -KeepInstalled` path accepts exactly one installed package only when snapshot preflight proves that the candidate is validly signed, identity-compatible, and strictly newer; it updates without the duplicate-prone pre-install uninstall. `-InteractiveProof` holds the approved clean-baseline manual session and owns uninstall plus baseline verification. Before registration it persists the restore-state baseline with current-user DPAPI protection, and `-RecoverInterruptedProof` can finish cleanup after a terminated shell without reinstalling. Recovery snapshots are stored under `artifacts\context-menu-recovery`.
