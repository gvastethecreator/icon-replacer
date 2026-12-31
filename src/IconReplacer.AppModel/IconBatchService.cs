using IconReplacer.Core;

namespace IconReplacer.AppModel;

public sealed record IconBatchFailure(TargetItem Target, IconReplacerError Error);

public sealed record IconBatchResult(
    IReadOnlyList<RestoreRecord> Changed,
    IReadOnlyList<IconBatchFailure> Failed);

/// <summary>Applies one icon to several targets, and takes those changes back together.</summary>
public sealed class IconBatchService
{
    private readonly IconApplyService _apply;
    private readonly IconRestoreService _restore;

    public IconBatchService(IconApplyService? apply = null, IconRestoreService? restore = null)
    {
        _apply = apply ?? new IconApplyService();
        _restore = restore ?? new IconRestoreService();
    }

    public IconBatchResult Apply(
        IReadOnlyList<TargetItem> targets,
        string iconPath,
        IconLibraryPaths paths) =>
        Apply(targets.ToDictionary(target => target, _ => iconPath), paths);

    public IconBatchResult Apply(IReadOnlyDictionary<TargetItem, string> icons, IconLibraryPaths paths) =>
        Run(icons.Keys.ToArray(), target =>
        {
            var applied = _apply.ApplyToShellSelection(
                target.FullPath, target.Kind == TargetKind.Folder, icons[target], paths);
            return (applied.Value?.RestoreRecord, applied.Error);
        });

    /// <summary>Returns each target to the state it had before its first recorded change.</summary>
    public IconBatchResult RestoreOriginal(IReadOnlyList<TargetItem> targets, IconLibraryPaths paths)
    {
        var records = new RestoreRecordStore(paths.RestoreStateFile).List();
        if (records.Value is null)
        {
            return new IconBatchResult([], targets.Select(target =>
                new IconBatchFailure(target, records.Error)).ToArray());
        }

        var changed = targets.Where(target => FirstChange(target, records.Value) is not null).ToArray();
        return Run(changed, target => Restore(FirstChange(target, records.Value)!, paths));
    }

    public IconBatchResult Undo(IReadOnlyList<RestoreRecord> changes, IconLibraryPaths paths) =>
        Run(changes.Select(change => change.Target).ToArray(), target =>
            Restore(changes.First(change => change.Target == target), paths));

    public static RestoreRecord? FirstChange(TargetItem target, IEnumerable<RestoreRecord> records) =>
        ActiveChanges(target, records).MinBy(record => record.CreatedAt);

    public static RestoreRecord? LastChange(TargetItem target, IEnumerable<RestoreRecord> records) =>
        ActiveChanges(target, records).MaxBy(record => record.CreatedAt);

    private static IEnumerable<RestoreRecord> ActiveChanges(TargetItem target, IEnumerable<RestoreRecord> records) =>
        records.Where(record => record.Status == RestoreRecordStatus.Applied &&
            string.Equals(record.Target.FullPath, target.FullPath, StringComparison.OrdinalIgnoreCase));

    private (RestoreRecord?, IconReplacerError) Restore(RestoreRecord record, IconLibraryPaths paths)
    {
        var restored = _restore.Restore(record.Id, paths);
        return (restored.Value?.RestoreRecord, restored.Error);
    }

    private static IconBatchResult Run(
        IReadOnlyList<TargetItem> targets,
        Func<TargetItem, (RestoreRecord? Record, IconReplacerError Error)> change)
    {
        var changed = new List<RestoreRecord>();
        var failed = new List<IconBatchFailure>();
        foreach (var target in targets)
        {
            var (record, error) = change(target);
            if (record is not null)
            {
                changed.Add(record);
            }
            else
            {
                failed.Add(new IconBatchFailure(target, error));
            }
        }

        return new IconBatchResult(changed, failed);
    }
}
