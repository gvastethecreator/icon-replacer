using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using IconReplacer.AppModel;
using IconReplacer.Core;
using Microsoft.UI.Xaml;

namespace IconReplacer.App.Views;

/// <summary>One cell of the grid. Without an icon it is the cell that brings the original back.</summary>
public sealed record IconTile(ShelfIcon? Icon, string Name, string Id)
{
    public string Path => Icon?.FullPath ?? string.Empty;

    public bool IsOriginal => Icon is null;

    public Visibility DamagedMark => Icon is { IsDamaged: true } ? Visibility.Visible : Visibility.Collapsed;

    public Visibility OriginalMark => IsOriginal ? Visibility.Visible : Visibility.Collapsed;
}

/// <param name="Folder">Name of its folder in the library. Null when it only gathers icons from other places.</param>
public sealed partial class CollectionItem(string key, string? folder, string name, int count, string firstIcon, string glyph) : ObservableObject
{
    public string Key { get; } = key;
    public string? Folder { get; } = folder;
    public string Glyph { get; } = glyph;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SpokenName))]
    public partial string Name { get; set; } = name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountText), nameof(SpokenName))]
    public partial int Count { get; set; } = count;

    [ObservableProperty]
    public partial string FirstIcon { get; set; } = firstIcon;

    public const string New = "?new";
    public const string All = "?all";
    public const string Duplicates = "?duplicates";
    public const string Damaged = "?damaged";

    public bool CanEdit => Folder is { Length: > 0 } && Folder != IconLibraryPaths.ImportedFolderName;

    public Thickness Gap { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Strength))]
    public partial bool Dimmed { get; set; }

    public double Strength => Dimmed ? 0.45 : 1;

    public string CountText => Key == New ? string.Empty : Count.ToString("N0");

    public string SpokenName => $"{Name}, {CountText}";
}

public sealed record LibrarySection(CollectionItem Collection, IReadOnlyList<IconTile> Tiles);

public sealed record ChangeRow(RestoreRecord Record, bool CanRestore, string Name, string Detail, string RestoreName)
{
    public string Path => Record.Target.FullPath;

    public string Icon => Record.AppliedIconPath;

    public string RestoreId => $"Restore-{Record.Id:N}";

    public Visibility RestoreMark => CanRestore ? Visibility.Visible : Visibility.Collapsed;

    public double Strength => CanRestore ? 1 : 0.5;
}

public sealed record Notice(Func<string> Message, Func<string>? Detail, bool IsProblem, bool CanUndo);

public sealed partial class IconPageModel : ObservableObject
{
    // Past this many differences, replacing the list is faster than moving its items one by one.
    private const int AnimatedChanges = 400;

    private readonly IconShelfService _shelf = new();
    private readonly IconBatchService _batch = new();
    private IconShelfSnapshot _snapshot = IconShelfSnapshot.Empty;
    private HashSet<TargetItem> _present = [];
    private Func<Task>? _undo;
    private Action? _undoLibrary;
    private int _loads;
    private IReadOnlyList<CollectionItem> _folders = [];

    [ObservableProperty]
    public partial IReadOnlyList<LibrarySection> Sections { get; private set; } = [];

    public ObservableCollection<CollectionItem> Chips { get; } = [];

    public IReadOnlyList<IReadOnlyList<ShelfIcon>> DuplicateGroups { get; private set; } = [];

    // The protected copy and its source share a cell when deleting or restoring the source.
    internal IReadOnlyDictionary<string, string>? Moves { get; private set; }
    internal IReadOnlyDictionary<string, string>? PreviousSources { get; private set; }
    internal IReadOnlyDictionary<string, string> ImportedSources => _snapshot.ImportedSources;

    // Keep the panel's realized cells while the library uses its own order and duplicate groups.
    public ObservableCollection<IconTile> PanelTiles { get; } = [];

    private IReadOnlyList<IconTile> _libraryTiles = [];

    public IReadOnlyList<IconTile> Tiles => Manages ? _libraryTiles : PanelTiles;

    public Text T => Text.Current;

    public ObservableCollection<CollectionItem> Collections { get; } = [];

    [ObservableProperty]
    public partial CollectionItem? Collection { get; set; }

    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<TargetItem> Targets { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<ChangeRow> Changes { get; private set; } = [];

    [ObservableProperty]
    public partial Notice? Notice { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    /// <summary>The library window also shows what needs tidying: empty, repeated and damaged.</summary>
    [ObservableProperty]
    public partial bool Manages { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<ShelfIcon> Selection { get; set; } = [];

    [ObservableProperty]
    public partial bool IsLoaded { get; private set; }

    private AppUpdateSnapshot? _update;
    private bool _checking;

    public string UpdateText => _checking ? T.Checking : _update is null ? T.CheckUpdates : T.UpdateResult(_update);

    public Uri? DownloadUri => _update is { Status: AppUpdateStatus.UpdateAvailable } update
        ? update.LatestReleaseUri ?? update.ReleasesUri
        : null;

    public string UpdateTip => DownloadUri is null ? T.CheckUpdatesTip : T.Download;

    public bool LibraryIsEmpty => IsLoaded && _folders.Count == 0 && _snapshot.Icons.Count == 0 &&
        (!Manages || _snapshot.Damaged.Count == 0);

    public bool NothingMatches => IsLoaded && !LibraryIsEmpty && Tiles.Count == 0 && Search.Trim().Length > 0;

    public string SelectionName => Selection.Count == 1 ? T.IconName(Selection[0]) : T.IconCount(Selection.Count);

    public string SelectionDetail
    {
        get
        {
            var users = UsersOf(Selection);
            return users.Length > 0 ? T.UsedBy(users)
                : Selection.Count == 1 ? T.CollectionName(Selection[0].Collection)
                : string.Empty;
        }
    }

    public string SelectionTip => string.Join('\n', Selection.Take(8).Select(icon => icon.FullPath)
        .Concat(UsersOf(Selection).Take(8)).Concat(PreviousUsersOf(Selection).Take(8)));

    public bool SelectionIsSound => Selection.Count > 0 && Selection.All(icon => !icon.IsDamaged);

    public bool CanUndo => _undo is not null && !IsBusy;

    public string SearchHint => IsLoaded ? T.SearchHint(_snapshot.Icons.Count) : T.Reading;

    private IconReplacerError? _unavailable;

    public bool TargetUnavailable => _unavailable is not null;
    public bool CanPick => !TargetUnavailable;
    public bool HasTarget => Targets.Count > 0 || TargetUnavailable;
    public string TargetProblem => _unavailable is null ? string.Empty : T.Problem(_unavailable.Code);

    public string TargetName => Targets.Count switch
    {
        0 => _unavailable?.Detail is { } path ? Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) : string.Empty,
        1 => NameOf(Targets[0]),
        _ => T.Targets(Targets.Count)
    };

    public string TargetPlace => Targets.Count == 0
        ? string.Empty
        : Path.GetFileName(Path.GetDirectoryName(Targets[0].FullPath)) is { Length: > 0 } place
            ? place
            : Path.GetPathRoot(Targets[0].FullPath) ?? string.Empty;

    public string TargetDetail => string.Join('\n', Targets.Take(12).Select(target => target.FullPath)) +
        (Targets.Count > 12 ? "\n…" : string.Empty);

    /// <summary>The original cell previews the first target that can be restored.</summary>
    public RestoreRecord? FirstChange => Targets
        .Select(target => IconBatchService.FirstChange(target, _snapshot.Changes))
        .FirstOrDefault(change => change is not null);

    public void Start(ChangeIconRequest request)
    {
        Search = string.Empty;
        Collection = null;
        Notice = null;
        _undo = null;
        _undoLibrary = null;
        Targets = [];
        SetTargets(request);
    }

    public void SetTargets(ChangeIconRequest request)
    {
        _unavailable = null;
        if (request.Targets.Count > 0)
        {
            Targets = request.Targets;
        }
        else if (!Manages && request.Rejected.FirstOrDefault() is
            { Code: ErrorCode.PathNotFound or ErrorCode.RemotePathUnsupported } missing)
        {
            _unavailable = missing;
            Targets = [];
            OnPropertyChanged(string.Empty);
            return;
        }

        if (request.Rejected.Count > 0)
        {
            Notice = new Notice(
                () => T.Problem(request.Rejected[0].Code),
                () => string.Join('\n', request.Rejected.Select(error => error.Detail ?? error.Message)),
                IsProblem: true,
                CanUndo: false);
        }
    }

    public async Task LoadAsync()
    {
        var load = ++_loads;
        try
        {
            var loaded = await Task.Run(() =>
            {
                OfferStarters();
                return _shelf.Load(App.Paths);
            });
            if (load != _loads)
            {
                return;
            }

            if (loaded.Value is null)
            {
                IsLoaded = true;
                Fail(loaded.Error);
                return;
            }

            PreviousSources = _snapshot.ImportedSources;
            _snapshot = loaded.Value;
            IsLoaded = true;
            Refill();
            PreviousSources = null;

            // History can include sleeping disks. Make the grid usable first.
            _ = CheckTargetsAsync(load, loaded.Value.Changes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (load == _loads)
            {
                Fail(new IconReplacerError(ex is UnauthorizedAccessException
                    ? ErrorCode.PermissionDenied : ErrorCode.Unknown, ex.Message));
            }
        }
    }

    private async Task CheckTargetsAsync(int load, IReadOnlyList<RestoreRecord> changes)
    {
        var present = await Task.Run(() => changes
            .Select(change => change.Target)
            .Distinct()
            .Where(target => target.Kind == TargetKind.Folder
                ? Directory.Exists(target.FullPath)
                : File.Exists(target.FullPath))
            .ToHashSet());
        if (load == _loads)
        {
            _present = present;
            RefreshChanges();
        }
    }

    /// <summary>Rebuilds every list that carries words, for new data or a new language.</summary>
    public void Refill()
    {
        RefreshChanges();
        RebuildCollections();
        OnPropertyChanged(string.Empty);
    }

    private void RebuildCollections()
    {
        var byFolder = _snapshot.Icons.ToLookup(icon => icon.Collection, StringComparer.OrdinalIgnoreCase);
        CollectionItem Folder(string folder) => new(
            folder, folder, T.CollectionName(folder), byFolder[folder].Count(),
            byFolder[folder].FirstOrDefault()?.FullPath ?? string.Empty, "\uE8B7");

        var folders = _snapshot.Collections
            .Where(folder => folder != IconLibraryPaths.ImportedFolderName && (Manages || byFolder[folder].Any()))
            .Select(Folder)
            .OrderBy(collection => collection.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        foreach (var folder in new[] { IconLibraryPaths.ImportedFolderName, string.Empty })
        {
            if (byFolder[folder].Any())
            {
                folders.Add(Folder(folder));
            }
        }

        _folders = folders;
        if (!Manages)
        {
            SyncRows(Collections, (CollectionItem[])[new(CollectionItem.All, null, T.All, _snapshot.Icons.Count, string.Empty, "\uE8A9"), .. folders]);
            SyncRows(Chips, Collections);
            Collection = Collections.FirstOrDefault(item => item.Key == Collection?.Key) ?? Collections[0];
        }

        Filter();
    }

    private void RefreshChanges()
    {
        Changes = _snapshot.Changes.Select(change =>
        {
            var there = _present.Contains(change.Target);
            var name = NameOf(change.Target);
            return new ChangeRow(
                change,
                there && change.Status == RestoreRecordStatus.Applied,
                name,
                !there ? T.MissingTarget
                    : change.Status == RestoreRecordStatus.Applied ? T.When(change.CreatedAt)
                    : T.Restored,
                T.RestoreTarget(name));
        }).ToArray();
    }

    public void ClearTargets()
    {
        _unavailable = null;
        Targets = [];
        OnPropertyChanged(string.Empty);
        Notice = null;
    }

    public Task ApplyAsync(IconTile tile) => tile.Icon is { } icon
        ? ChangeAsync(
            () => _batch.Apply(Targets, icon.FullPath, App.Paths),
            result => () => _batch.Undo(result.Changed, App.Paths))
        : RestoreAsync(Targets, () => _batch.RestoreOriginal(Targets, App.Paths));

    public Task RestoreAsync(ChangeRow row) =>
        RestoreAsync(new[] { row.Record.Target }, () => _batch.Undo(new[] { row.Record }, App.Paths));

    public Task UndoAsync() => _undo?.Invoke() ?? Task.CompletedTask;

    /// <summary>Taking a restore back means applying the last icon again.</summary>
    private Task RestoreAsync(IReadOnlyList<TargetItem> targets, Func<IconBatchResult> restore)
    {
        var icons = targets
            .Select(target => IconBatchService.LastChange(target, _snapshot.Changes))
            .OfType<RestoreRecord>()
            .ToDictionary(change => change.Target, change => change.AppliedIconPath);
        return ChangeAsync(restore, result =>
        {
            var restored = result.Changed.Select(change => change.Target.FullPath)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var previous = icons.Where(pair => restored.Contains(pair.Key.FullPath)).ToDictionary();
            return () => _batch.Apply(previous, App.Paths);
        });
    }

    /// <summary>Adds icon files and folders of icons to the collection on screen.</summary>
    public Task ImportAsync(IReadOnlyList<string> sources, string? collection = null) => sources.Count == 0
        ? Task.CompletedTask
        : EditAsync(
            editor => editor.Import(sources, collection),
            edit => T.Added(edit.Changed, edit.Known, edit.Failed.Count));

    public Task<IconReplacerError> CreateCollectionAsync(string name) => EditAsync(
        editor => editor.CreateCollection(name), edit => T.CollectionName(edit.Collection!), asked: true);

    public Task<IconReplacerError> RenameCollectionAsync(CollectionItem collection, string name, bool fresh = false)
    {
        var create = fresh ? _undoLibrary : null;
        return EditAsync(editor =>
        {
            var rename = editor.RenameCollection(collection.Folder!, name);
            return create is not null && rename.Value is { Undo: { } undo } edit
                ? OperationResult<LibraryEdit>.Success(edit with { Undo = () => { undo(); create(); } })
                : rename;
        }, edit => T.CollectionName(edit.Collection!), asked: true);
    }

    public Task DeleteCollectionAsync(CollectionItem collection) =>
        EditAsync(editor => editor.DeleteCollection(collection.Folder!), _ => T.Deleted(collection.Name),
            deleted: _snapshot.Icons.Concat(_snapshot.Damaged).Where(icon => icon.Collection == collection.Folder).ToArray());

    public Task<IconReplacerError> RenameIconAsync(ShelfIcon icon, string name) =>
        EditAsync(editor => editor.RenameIcon(icon, name), _ => name.Trim(), asked: true);

    public Task DeleteAsync(IReadOnlyList<ShelfIcon> icons) =>
        EditAsync(editor => editor.Delete(icons), edit => T.Deleted(NameOf(icons, edit.Changed), edit.Changed), deleted: icons);

    /// <param name="icons">Icons from any collection.</param>
    /// <param name="collection">Folder of the collection.</param>
    /// <param name="copy">Leaves the icons where they are too.</param>
    /// <param name="create">Makes the collection first. One undo takes both back.</param>
    public Task<IconReplacerError> TransferAsync(
        IReadOnlyList<ShelfIcon> icons, string collection, bool copy, bool create = false) => EditAsync(
        editor =>
        {
            var created = create ? editor.CreateCollection(collection) : null;
            if (created is { Succeeded: false })
            {
                return created;
            }

            var folder = created?.Value?.Collection ?? collection;
            var transfer = copy ? editor.Copy(icons, folder) : editor.Move(icons, folder);
            if (created?.Value is { } empty && transfer.Value is null)
            {
                empty.Undo?.Invoke();
            }

            return created?.Value is { } made && transfer.Value is { } moved
                ? OperationResult<LibraryEdit>.Success(moved with { Undo = () => { moved.Undo?.Invoke(); made.Undo!(); } })
                : transfer;
        },
        edit => T.Moved(NameOf(icons, edit.Changed), T.CollectionName(edit.Collection!)),
        asked: create,
        follow: create);

    public string[] UsersOf(IEnumerable<ShelfIcon> icons) => icons
        .SelectMany(icon => _snapshot.UsedBy.GetValueOrDefault(icon.FullPath, []))
        .Select(NameOf)
        .Distinct()
        .ToArray();

    private string[] PreviousUsersOf(IEnumerable<ShelfIcon> icons) => icons
        .SelectMany(icon => _snapshot.RestorableBy.GetValueOrDefault(icon.FullPath, []))
        .Select(NameOf)
        .Distinct()
        .ToArray();

    private string NameOf(IReadOnlyList<ShelfIcon> icons, int changed) =>
        icons.Count == 1 ? T.IconName(icons[0]) : T.IconCount(changed);

    /// <param name="change">Runs on a worker thread.</param>
    /// <param name="message">What was done, in a few words.</param>
    /// <param name="asked">A box with the name is open and shows the problem itself.</param>
    /// <param name="deleted">Requested deletions, including icons that may be protected.</param>
    /// <param name="follow">Shows the collection that received the icons.</param>
    private async Task<IconReplacerError> EditAsync(
        Func<LibraryEditor, OperationResult<LibraryEdit>> change,
        Func<LibraryEdit, string> message,
        bool asked = false,
        bool follow = true,
        IReadOnlyList<ShelfIcon>? deleted = null)
    {
        if (IsBusy)
        {
            return IconReplacerError.None;
        }

        IsBusy = true;
        try
        {
            var result = await Task.Run(() => change(new LibraryEditor(App.Paths)));
            if (result.Value is not { } edit)
            {
                if (!asked)
                {
                    Fail(result.Error);
                }

                return result.Error;
            }

            var before = _snapshot;
            var users = deleted is null ? [] : UsersOf(deleted);
            var previous = deleted is null ? [] : PreviousUsersOf(deleted).Except(users).ToArray();
            _undoLibrary = edit.Undo;
            _undo = edit.Undo is { } undo ? () => UndoEditAsync(undo, edit.Moved) : null;
            Moves = edit.Moved;
            await LoadAsync();
            Moves = null;
            if (follow && edit.Collection is { } folder && Collection?.Key != CollectionItem.All)
            {
                Collection = Collections.FirstOrDefault(collection =>
                    string.Equals(collection.Folder, folder, StringComparison.OrdinalIgnoreCase)) ?? Collection;
            }

            var failed = edit.Failed.Select(failure => $"{Path.GetFileName(failure.Path)}: {T.Problem(failure.Error.Code)}");
            if (deleted is not null)
            {
                Selection = deleted.Where(icon => edit.Kept.Contains(icon) || edit.Failed.Any(failure =>
                    string.Equals(failure.Path, icon.FullPath, StringComparison.OrdinalIgnoreCase))).ToArray();
            }

            var paths = deleted?.Select(icon => icon.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var revealed = _snapshot.Icons.Where(icon => paths is not null &&
                before.ImportedSources.TryGetValue(icon.FullPath, out var source) && paths.Contains(source))
                .Select(icon => before.ImportedSources[icon.FullPath]).Distinct(StringComparer.OrdinalIgnoreCase).Count();

            string Kept() => string.Join(" · ", new[]
            {
                users.Length > 0 ? T.Keeps(users) : string.Empty,
                previous.Length > 0 ? T.CanRestoreIcon(previous) : string.Empty
            }.Where(detail => detail.Length > 0));

            string Summary()
            {
                if (edit.Changed == 0 && edit.Kept.Count > 0)
                {
                    return Kept();
                }
                if (revealed > 0 && deleted is not null)
                {
                    var removed = edit.Changed - revealed;
                    return removed > 0 ? T.Deleted(T.IconCount(removed), removed)
                        : T.Moved(NameOf(deleted, revealed), T.CollectionName(IconLibraryPaths.ImportedFolderName));
                }
                return message(edit);
            }

            Notice = new Notice(
                Summary,
                () => edit.Failed.Count > 0 ? string.Join('\n', failed) : edit.Changed > 0 ? Kept() : string.Empty,
                IsProblem: edit.Failed.Count > 0,
                CanUndo: _undo is not null);
            return IconReplacerError.None;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task UndoEditAsync(Action undo, IReadOnlyDictionary<string, string> moves)
    {
        IsBusy = true;
        _undo = null;
        _undoLibrary = null;
        try
        {
            await Task.Run(undo);
            Notice = new Notice(() => T.Undone, null, IsProblem: false, CanUndo: false);
        }
        catch (IOException ex)
        {
            Fail(new IconReplacerError(ErrorCode.PartialFailure, ex.Message));
        }
        finally
        {
            Moves = moves.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.OrdinalIgnoreCase);
            await LoadAsync();
            Moves = null;
            IsBusy = false;
        }
    }

    public async Task AddStartersAsync()
    {
        var added = await Task.Run(() => new StarterCollectionService().Add(StarterRoot, App.Paths));
        if (!added.Succeeded)
        {
            Fail(added.Error);
            return;
        }

        await LoadAsync();
        Notice = new Notice(
            () => added.Value > 0 ? T.Added(added.Value, 0, 0) : T.StartersPresent, null, false, false);
    }

    public async Task CheckUpdatesAsync(Version version)
    {
        _checking = true;
        OnPropertyChanged(nameof(UpdateText));
        try
        {
            _update = await new GitHubReleaseUpdateService().CheckAsync(version);
        }
        finally
        {
            _checking = false;
            OnPropertyChanged(nameof(UpdateText));
            OnPropertyChanged(nameof(UpdateTip));
        }
    }

    private static string StarterRoot => Path.Combine(AppContext.BaseDirectory, "Assets", "Starter");

    private static string NameOf(TargetItem target)
    {
        var name = target.Kind == TargetKind.Shortcut
            ? Path.GetFileNameWithoutExtension(target.FullPath)
            : Path.GetFileName(Path.TrimEndingDirectorySeparator(target.FullPath));
        return name.Length == 0 ? target.FullPath : name;
    }

    private static void OfferStarters()
    {
        if (App.Preferences.StarterIconsOffered)
        {
            return;
        }

        // Only an empty library gets them, and only once: deleting them is a decision to respect.
        if (StarterCollectionService.LibraryIsEmpty(App.Paths))
        {
            var added = new StarterCollectionService().Add(StarterRoot, App.Paths);
            if (!added.Succeeded)
            {
                throw new IOException(added.Error.Detail ?? added.Error.Message);
            }
        }

        App.MarkStartersOffered();
    }

    /// <param name="change">Runs on a worker thread.</param>
    /// <param name="undo">Builds the way back from what really changed. Null when the change is itself an undo.</param>
    private async Task ChangeAsync(
        Func<IconBatchResult> change,
        Func<IconBatchResult, Func<IconBatchResult>>? undo)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        Notice = null;
        try
        {
            var result = await Task.Run(change);
            var back = result.Changed.Count > 0 ? undo?.Invoke(result) : null;
            _undoLibrary = null;
            _undo = back is null ? null : () => ChangeAsync(back, undo: null);
            var total = result.Changed.Count + result.Failed.Count;
            string Name() => result.Changed.Count == 1 ? NameOf(result.Changed[0].Target) : T.Targets(result.Changed.Count);
            Notice = result.Failed.Count > 0
                ? new Notice(
                    () => result.Changed.Count > 0
                        ? T.Partly(result.Changed.Count, total)
                        : T.NothingChanged,
                    () => string.Join('\n', result.Failed.Select(failure =>
                        result.Failed.Count == 1 && result.Changed.Count == 0
                            ? T.Problem(failure.Error.Code)
                            : $"{NameOf(failure.Target)}: {T.Problem(failure.Error.Code)}")),
                    IsProblem: true,
                    CanUndo: _undo is not null)
                : new Notice(
                    () => result.Changed.All(changed => changed.Status == RestoreRecordStatus.Applied)
                        ? Name()
                        : $"{Name()} · {T.Restored}",
                    null,
                    IsProblem: false,
                    CanUndo: _undo is not null);
            await LoadAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Fail(new IconReplacerError(ErrorCode.Unknown, ex.Message));
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Fail(IconReplacerError error) =>
        Notice = new Notice(() => T.Problem(error.Code), () => error.Detail ?? error.Message, IsProblem: true, CanUndo: false);

    partial void OnSearchChanged(string value) => Filter();

    partial void OnCollectionChanged(CollectionItem? value)
    {
        if (!Manages)
        {
            Filter();
        }
    }

    partial void OnManagesChanged(bool value) => RebuildCollections();

    partial void OnSelectionChanged(IReadOnlyList<ShelfIcon> value)
    {
        OnPropertyChanged(nameof(SelectionName));
        OnPropertyChanged(nameof(SelectionDetail));
        OnPropertyChanged(nameof(SelectionTip));
        OnPropertyChanged(nameof(SelectionIsSound));
    }

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(CanUndo));

    partial void OnTargetsChanged(IReadOnlyList<TargetItem> value)
    {
        Filter();
        OnPropertyChanged(string.Empty);
    }

    // Keep the same item and container when only its label, picture or count changed.
    private static void SyncRows(ObservableCollection<CollectionItem> rows, IReadOnlyList<CollectionItem> next)
    {
        // Remove obsolete rows first. Dropping "All" should not move every collection.
        var remaining = next.Select(row => row.Key).ToHashSet();
        for (var i = rows.Count - 1; i >= 0; i--)
        {
            if (!remaining.Contains(rows[i].Key))
            {
                rows.RemoveAt(i);
            }
        }

        var byKey = rows.ToDictionary(row => row.Key);
        for (var i = 0; i < next.Count; i++)
        {
            var item = next[i];
            if (!byKey.TryGetValue(item.Key, out var row))
            {
                rows.Insert(i, item);
                continue;
            }

            if (rows[i] != row)
            {
                rows.Move(rows.IndexOf(row), i);
            }
            if (row.Gap != item.Gap)
            {
                rows[i] = item;
                continue;
            }
            row.Name = item.Name;
            row.Count = item.Count;
            row.FirstIcon = item.FirstIcon;
            row.Dimmed = item.Dimmed;
        }
    }

    private void Filter()
    {
        var words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Matches(ShelfIcon icon)
        {
            if (words.Length == 0)
            {
                return true;
            }

            var aliases = icon.Collection switch
            {
                "Colors" => "Colors Colores",
                "Symbols" => "Symbols Símbolos",
                IconLibraryPaths.ImportedFolderName => "Added Añadidos",
                _ => T.CollectionName(icon.Collection)
            };
            var text = $"{icon.Name} {Text.SpanishName(icon)} {icon.Collection} {aliases}";
            return words.All(word => text.Contains(word, StringComparison.CurrentCultureIgnoreCase));
        }

        IconTile Tile(ShelfIcon icon) => new(icon, T.IconName(icon), icon.FullPath);
        if (Manages)
        {
            var matches = _snapshot.Icons.Where(Matches).ToLookup(icon => icon.Collection, StringComparer.OrdinalIgnoreCase);
            var index = new List<CollectionItem>();
            var sections = new List<LibrarySection>();
            foreach (var folder in _folders)
            {
                var cells = matches[folder.Key].Select(Tile).OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
                var row = new CollectionItem(folder.Key, folder.Folder, folder.Name, cells.Length, folder.FirstIcon, folder.Glyph)
                {
                    Dimmed = cells.Length == 0 && words.Length > 0
                };
                index.Add(row);
                if (!row.Dimmed)
                {
                    sections.Add(new(row, cells));
                }
            }

            var add = new CollectionItem(CollectionItem.New, null, T.NewCollection, 0, "", "\uE710");
            index.Add(add);
            DuplicateGroups = _snapshot.Duplicates.Where(group => group.Any(Matches)).ToArray();
            if (DuplicateGroups.Count > 0)
            {
                var row = new CollectionItem(CollectionItem.Duplicates, null, T.Duplicates, DuplicateGroups.Count, "", "\uE8C8")
                {
                    Gap = new Thickness(0, 12, 0, 0)
                };
                index.Add(row);
                sections.Add(new(row, []));
            }

            var broken = _snapshot.Damaged.Where(Matches).Select(Tile).ToArray();
            if (broken.Length > 0)
            {
                var row = new CollectionItem(CollectionItem.Damaged, null, T.Damaged, broken.Length, "", "\uE7BA")
                {
                    Gap = new Thickness(0, DuplicateGroups.Count == 0 ? 12 : 0, 0, 0)
                };
                index.Add(row);
                sections.Add(new(row, broken));
            }

            SyncRows(Collections, index);
            SyncRows(Chips, Collections.Where(row => row.Key != CollectionItem.New).ToArray());
            var rows = Collections.ToDictionary(row => row.Key);
            sections = sections.Select(section => section with { Collection = rows[section.Collection.Key] }).ToList();
            Collection = Collections.FirstOrDefault(row => row.Key == Collection?.Key && !row.Dimmed)
                ?? sections.FirstOrDefault()?.Collection;
            _libraryTiles = sections.SelectMany(section => section.Tiles).ToArray();
            Sections = sections;
        }
        else
        {
            var folder = Collection?.Folder;
            var icons = _snapshot.Recents.Concat(_snapshot.Icons.Except(_snapshot.Recents))
                .Where(icon => (folder is null || icon.Collection == folder) && Matches(icon));
            var copies = _snapshot.Duplicates.SelectMany(group => group.Select(icon => (icon, group)))
                .ToDictionary(pair => pair.icon, pair => pair.group[0]);
            var tiles = icons.DistinctBy(icon => copies.GetValueOrDefault(icon, icon)).Select(Tile).ToList();
            if (words.Length == 0 && FirstChange is not null)
            {
                tiles.Insert(0, new IconTile(null, T.Original, "original"));
            }

            UpdatePanel(tiles);
        }

        OnPropertyChanged(nameof(NothingMatches));
        OnPropertyChanged(nameof(LibraryIsEmpty));
    }

    /// <summary>Touches only the cells that differ, so the grid animates those and leaves the rest still.</summary>
    private void UpdatePanel(List<IconTile> next)
    {
        // A language change updates the labels without removing and reinserting the same icons.
        if (PanelTiles.Count == next.Count && PanelTiles.Select(tile => tile.Id).SequenceEqual(next.Select(tile => tile.Id)))
        {
            for (var i = 0; i < next.Count; i++)
            {
                if (PanelTiles[i] != next[i])
                {
                    PanelTiles[i] = next[i];
                }
            }

            return;
        }

        var wanted = next.ToHashSet();
        var leaving = PanelTiles.Count(tile => !wanted.Contains(tile));
        if (leaving + Math.Abs(next.Count - PanelTiles.Count + leaving) > AnimatedChanges)
        {
            PanelTiles.Clear();
            foreach (var tile in next)
            {
                PanelTiles.Add(tile);
            }

            return;
        }

        for (var i = PanelTiles.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(PanelTiles[i]))
            {
                PanelTiles.RemoveAt(i);
            }
        }

        for (var i = 0; i < next.Count; i++)
        {
            if (i < PanelTiles.Count && PanelTiles[i] == next[i])
            {
                continue;
            }

            var from = PanelTiles.IndexOf(next[i]);
            if (from > i)
            {
                PanelTiles.Move(from, i);
            }
            else
            {
                PanelTiles.Insert(i, next[i]);
            }
        }
    }
}
