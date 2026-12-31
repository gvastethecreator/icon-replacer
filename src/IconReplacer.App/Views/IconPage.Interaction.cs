using IconReplacer.AppModel;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;
using Windows.ApplicationModel.DataTransfer.DragDrop;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.System;
using Windows.UI.Core;

namespace IconReplacer.App.Views;

public sealed partial class IconPage
{
    private Point? _boxStart;
    private IReadOnlyList<ShelfIcon> _beforeBox = [];
    private bool _touch;
    private string? _jump;
    private Grid? _dropIndex;
    private Border? _dropHole;

    private void Index_Click(object sender, ItemClickEventArgs e)
    {
        if (!Model.Manages || e.ClickedItem is not CollectionItem row)
        {
            return;
        }
        if (row.Key == CollectionItem.New)
        {
            NewCollection_Click(sender, e);
        }
        else if (!row.Dimmed)
        {
            JumpTo(row.Key);
        }

        DispatcherQueue.TryEnqueue(() => ((ListView)sender).SelectedItem = Model.Collection);
    }

    private void JumpTo(string key, bool immediate = false)
    {
        if (_sections.FirstOrDefault(s => s.Row.Key == key) is not { } section)
        {
            return;
        }

        _jump = key;
        Model.Collection = section.Row;
        WallViewport.ChangeView(null, section.Top, null, immediate || !Motion.Enabled);
    }

    private static bool Down(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    private void Root_CharacterReceived(UIElement sender, CharacterReceivedRoutedEventArgs e)
    {
        if (_shape == WindowShape.Bar || e.Handled || char.IsControl(e.Character) || e.Character == ' ' ||
            Down(VirtualKey.Control) || Down(VirtualKey.Menu) || FindItem<TextBox>(e.OriginalSource) is not null ||
            ChangesView.Visibility == Visibility.Visible || SettingsView.Visibility == Visibility.Visible)
        {
            return;
        }
        FocusSearch();
        SearchBox.Text += e.Character;
        SearchBox.SelectionStart = SearchBox.Text.Length;
        e.Handled = true;
    }

    private async void Cell_Click(object sender, RoutedEventArgs e)
    {
        var tile = (IconTile)((Button)sender).DataContext;
        if (Organizes)
        {
            Choose(tile, _touch || Down(VirtualKey.Control), Down(VirtualKey.Shift));
        }
        else
        {
            await PickAsync(tile);
        }
        _touch = false;
    }

    private void Choose(IconTile tile, bool add, bool range)
    {
        _cursor = _slots.FindIndex(slot => slot.Tile.Id == tile.Id);
        if (_cursor < 0)
        {
            return;
        }
        var selection = add ? Model.Selection.ToList() : [];
        if (range)
        {
            var start = Math.Min(_cursor, _anchor);
            Model.Selection = selection.Concat(_slots.Skip(start).Take(Math.Abs(_cursor - _anchor) + 1)
                .Select(slot => slot.Tile.Icon!)).Distinct().ToArray();
        }
        else
        {
            _anchor = _cursor;
            if (!selection.Remove(tile.Icon!))
            {
                selection.Add(tile.Icon!);
            }
            Model.Selection = selection;
        }
    }

    // A transfer must not scroll to a distant collection just to give the transferred cell focus.
    private void FocusAfterMove(int destination, int previous)
    {
        var top = WallViewport.VerticalOffset;
        var bottom = top + WallViewport.ActualHeight - 84;
        bool Visible(int index) => index >= 0 && index < _slots.Count && _slots[index].Bounds.Top >= top &&
            _slots[index].Bounds.Bottom <= bottom && _cells.ContainsKey(_slots[index].Tile.Id);

        var next = Visible(destination) ? destination : Enumerable.Range(0, _slots.Count)
            .Where(Visible).OrderBy(i => Math.Abs(i - previous)).FirstOrDefault(-1);
        if (next < 0)
        {
            FocusSearch();
            return;
        }
        _cursor = next;
        _cells[_slots[next].Tile.Id].Button.Focus(FocusState.Keyboard);
    }

    private bool FocusWall(int index)
    {
        if (_slots.Count == 0)
        {
            FocusSearch();
            return true;
        }

        _cursor = Math.Clamp(index, 0, _slots.Count - 1);
        var slot = _slots[_cursor];
        var top = WallViewport.VerticalOffset;
        var bottom = top + WallViewport.ActualHeight - 84;
        if (slot.Bounds.Y < top + 40 || slot.Bounds.Bottom > bottom || !_cells.ContainsKey(slot.Tile.Id))
        {
            WallViewport.UpdateLayout();
            WallViewport.ChangeView(null, Math.Max(0, slot.Bounds.Y - 40), null, true);
            UpdateViewport(false);
        }
        return _cells.TryGetValue(slot.Tile.Id, out var cell) && cell.Button.Focus(FocusState.Keyboard);
    }

    private void Wall_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (FindItem<Button>(e.OriginalSource) is not { DataContext: IconTile tile })
        {
            return;
        }

        var i = _slots.FindIndex(slot => slot.Tile.Id == tile.Id);
        if (i < 0)
        {
            return;
        }
        var ctrl = Down(VirtualKey.Control);
        var shift = Down(VirtualKey.Shift);
        e.Handled = true;
        switch (e.Key)
        {
            case VirtualKey.Space when Organizes:
                Choose(tile, true, false);
                break;
            case VirtualKey.A when ctrl && Organizes:
                Model.Selection = _slots.Select(slot => slot.Tile.Icon!).ToArray();
                break;
            case VirtualKey.Up when i < _columns:
                SearchBox.Focus(FocusState.Keyboard);
                break;
            case VirtualKey.Up:
            case VirtualKey.Down:
            case VirtualKey.Left:
            case VirtualKey.Right:
            case VirtualKey.Home:
            case VirtualKey.End:
                var next = e.Key switch
                {
                    VirtualKey.Up => i - _columns,
                    VirtualKey.Down => i + _columns,
                    VirtualKey.Left => i - 1,
                    VirtualKey.Right => i + 1,
                    VirtualKey.Home => 0,
                    _ => _slots.Count - 1
                };
                FocusWall(next);
                if (Organizes && (shift || !ctrl))
                {
                    Choose(_slots[_cursor].Tile, ctrl, shift);
                }
                break;
            case VirtualKey.Enter when Organizes:
            case VirtualKey.F2 when Organizes:
            case VirtualKey.Delete when Organizes:
                if (!Model.Selection.Contains(tile.Icon!))
                {
                    Choose(tile, false, false);
                }
                if (e.Key == VirtualKey.Delete)
                {
                    Delete_Click(sender, e);
                }
                else if (e.Key == VirtualKey.F2)
                {
                    Rename_Click(sender, e);
                }
                else if (Model.SelectionIsSound)
                {
                    Use_Click(sender, e);
                }
                break;
            default:
                e.Handled = false;
                break;
        }
    }

    private void UpdateSelectionPictures()
    {
        foreach (var cell in _cells.Values)
        {
            Paint(cell, false);
        }
        SelectionPictures.Children.Clear();
        foreach (var (icon, i) in Model.Selection.Take(3).Select((icon, i) => (icon, i)).Reverse())
        {
            if (icon.IsDamaged)
            {
                SelectionPictures.Children.Add(new FontIcon { Glyph = "\uE7BA", Foreground = WarningTone.Foreground });
                continue;
            }
            var image = new Image
            {
                DataContext = new IconTile(icon, icon.Name, icon.FullPath),
                Width = 36 * (1 - 0.08 * i), Height = 36 * (1 - 0.08 * i),
                Opacity = 1 - 0.25 * i,
                RenderTransform = new TranslateTransform { X = -3 * i, Y = -3 * i }
            };
            image.Loaded += Icon_Loaded;
            SelectionPictures.Children.Add(image);
        }
    }

    private void Wall_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!Organizes || FindItem<Button>(e.OriginalSource) is not null ||
            e.Pointer.PointerDeviceType != PointerDeviceType.Mouse ||
            !e.GetCurrentPoint(Wall).Properties.IsLeftButtonPressed)
        {
            return;
        }
        _boxStart = e.GetCurrentPoint(Wall).Position;
        _beforeBox = Down(VirtualKey.Control) ? Model.Selection : [];
        Model.Selection = _beforeBox;
        Wall.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void Wall_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_boxStart is not { } start)
        {
            return;
        }

        var bounds = new Rect(start, e.GetCurrentPoint(Wall).Position);
        Canvas.SetLeft(SelectionBox, bounds.X);
        Canvas.SetTop(SelectionBox, bounds.Y);
        SelectionBox.Width = bounds.Width;
        SelectionBox.Height = bounds.Height;
        SelectionBox.Visibility = Visibility.Visible;
        var selected = _beforeBox.Concat(_slots.Where(slot =>
            slot.Bounds.X < bounds.Right && slot.Bounds.Right > bounds.X &&
            slot.Bounds.Y < bounds.Bottom && slot.Bounds.Bottom > bounds.Y).Select(slot => slot.Tile.Icon!)).Distinct().ToArray();
        if (!Model.Selection.SequenceEqual(selected))
        {
            Model.Selection = selected;
        }
        ScrollAtEdge(e.GetCurrentPoint(WallViewport).Position.Y);
    }

    private void Wall_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_boxStart.HasValue)
        {
            _boxStart = null;
            SelectionBox.Visibility = Visibility.Collapsed;
            Wall.ReleasePointerCapture(e.Pointer);
        }
    }

    private async void Cell_DragStarting(UIElement sender, DragStartingEventArgs args)
    {
        var tile = (IconTile)((Button)sender).DataContext;
        if (!Model.Selection.Contains(tile.Icon!))
        {
            Choose(tile, false, false);
        }
        if (!Model.SelectionIsSound)
        {
            args.Cancel = true;
            return;
        }
        _dragged = Model.Selection;
        args.Data.RequestedOperation = DataPackageOperation.Copy | DataPackageOperation.Move;
        args.Data.SetText(T.IconCount(_dragged.Count));
        var deferral = args.GetDeferral();
        try
        {
            var stack = new RenderTargetBitmap();
            await stack.RenderAsync(SelectionPictures);
            using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(await stack.GetPixelsAsync(),
                BitmapPixelFormat.Bgra8, stack.PixelWidth, stack.PixelHeight, BitmapAlphaMode.Premultiplied);
            args.DragUI.SetContentFromSoftwareBitmap(bitmap);
        }
        finally
        {
            deferral.Complete();
        }
    }

    private void ScrollAtEdge(double y)
    {
        var amount = y < 40 ? -16 : y > WallViewport.ActualHeight - 40 ? 16 : 0;
        if (amount != 0)
        {
            WallViewport.ChangeView(null, WallViewport.VerticalOffset + amount, null, true);
        }
    }

    private Section? Under(DragEventArgs e)
    {
        var y = e.GetPosition(Wall).Y;
        return _sections.Find(section => y >= section.Top && y < section.Bottom);
    }

    private void Wall_DragOver(object sender, DragEventArgs e)
    {
        ClearDropMark();
        ScrollAtEdge(e.GetPosition(WallViewport).Y);
        if (Under(e) is { Row.Folder: not null } section)
        {
            AcceptCollection(section.Row, e);
            if (e.AcceptedOperation != DataPackageOperation.None)
            {
                MarkSection(section);
            }
        }
    }

    private void MarkSection(Section section)
    {
        if (_decorations.GetValueOrDefault("empty:" + section.Row.Key) is Border hole)
        {
            _dropHole = hole;
            hole.Background = DropMark.Background;
            return;
        }
        Canvas.SetLeft(DropMark, 8);
        Canvas.SetTop(DropMark, section.Top + 40);
        DropMark.Width = Wall.Width - 20;
        DropMark.Height = section.Bottom - section.Top - 60;
        DropMark.Visibility = Visibility.Visible;
    }

    private void Collection_DragOver(object sender, DragEventArgs e)
    {
        ClearDropMark();
        if (sender is FrameworkElement { DataContext: CollectionItem row } element)
        {
            AcceptCollection(row, e);
            if (e.AcceptedOperation != DataPackageOperation.None && FindItem<ListViewItem>(element) is { } index)
            {
                MarkIndex(index);
            }
        }
    }

    private void MarkIndex(ListViewItem index)
    {
        if (index.ContentTemplateRoot is Grid row)
        {
            _dropIndex = row;
            row.Background = DropMark.Background;
        }
    }

    private void AcceptCollection(CollectionItem row, DragEventArgs e)
    {
        if (_dragged.Count > 0 && (row.Folder is not null || row.Key == CollectionItem.New))
        {
            var copies = e.Modifiers.HasFlag(DragDropModifiers.Control);
            e.AcceptedOperation = _dragged.All(icon => icon.Collection == row.Folder)
                ? DataPackageOperation.None
                : copies ? DataPackageOperation.Copy : DataPackageOperation.Move;
            e.DragUIOverride.Caption = $"{_dragged.Count} · {(copies ? T.CopyTo : T.MoveTo)} {row.Name}";
            e.Handled = true;
        }
        else
        {
            AcceptFiles(e, _dropAddsIcons);
        }
    }

    private void Collection_DragLeave(object sender, DragEventArgs e) => ClearDropMark();

    private void ClearDropMark()
    {
        DropMark.Visibility = Visibility.Collapsed;
        if (_dropHole is not null)
        {
            _dropHole.Background = FieldTone.Background;
            _dropHole = null;
        }
        if (_dropIndex is not null)
        {
            _dropIndex.Background = Wall.Background;
        }
        _dropIndex = null;
    }

    private void ClearDrag()
    {
        _dragged = [];
        ClearDropMark();
    }

    private async void Wall_Drop(object sender, DragEventArgs e)
    {
        var point = e.GetPosition(Wall);
        await DropOnAsync(e, Under(e)?.Row, _slots.Find(slot => slot.Bounds.Contains(point))?.Tile);
    }

    private async void Collection_Drop(object sender, DragEventArgs e) =>
        await DropOnAsync(e, ((FrameworkElement)sender).DataContext as CollectionItem, null);

    private async Task DropOnAsync(DragEventArgs e, CollectionItem? row, IconTile? tile)
    {
        e.Handled = true;
        var icons = _dragged;
        ClearDrag();
        var deferral = e.GetDeferral();
        try
        {
            if (icons.Count == 0)
            {
                await DropAsync(e, tile, row?.Folder);
                return;
            }

            var copy = e.Modifiers.HasFlag(DragDropModifiers.Control);
            if (row?.Key == CollectionItem.New)
            {
                await CreateAndEditAsync(icons, copy);
            }
            else if (row?.Folder is { } folder)
            {
                await TransferAsync(icons, folder, copy);
            }
        }
        finally
        {
            deferral.Complete();
        }
    }

    private async Task<Core.IconReplacerError> TransferAsync(
        IReadOnlyList<ShelfIcon> icons, string folder, bool copy, bool create = false)
    {
        var previous = _cursor;
        var destination = -1;
        var origin = _cells.Where(pair => icons.Any(icon => icon.FullPath == pair.Key))
            .ToDictionary(pair => pair.Key, pair => (Start: pair.Value.Button.TransformToVisual(Root).TransformPoint(default), pair.Value.Picture.Source));
        var result = await Model.TransferAsync(icons, folder, copy, create);
        if (result.Code == Core.ErrorCode.None)
        {
            Wall.UpdateLayout();
            var target = Model.Collections.FirstOrDefault(row => row.Folder == folder);
            foreach (var icon in icons)
            {
                if (!origin.TryGetValue(icon.FullPath, out var from))
                {
                    continue;
                }
                var moved = _slots.FindIndex(s => s.Tile.Icon?.Collection == folder && s.Tile.Icon.Name == icon.Name);
                if (moved >= 0 && _slots[moved].Bounds.Bottom > WallViewport.VerticalOffset &&
                    _slots[moved].Bounds.Y < WallViewport.VerticalOffset + WallViewport.ActualHeight &&
                    _cells.TryGetValue(_slots[moved].Tile.Id, out var cell))
                {
                    if (copy)
                    {
                        var to = cell.Button.TransformToVisual(Root).TransformPoint(default);
                        RaiseDuringMove(cell);
                        Motion.Travel(cell.Button, from.Start.X - to.X, from.Start.Y - to.Y);
                    }
                    destination = moved;
                }
                else if (target is not null && CollectionsList.ContainerFromItem(target) is ListViewItem item)
                {
                    _ = FlyToIndexAsync(from.Source, from.Start, item);
                }
            }
            Model.Selection = [];
            FocusAfterMove(destination, previous);
        }
        return result;
    }

    private async Task FlyToIndexAsync(ImageSource source, Point from, FrameworkElement row)
    {
        if (!Motion.Enabled)
        {
            return;
        }
        var to = row.TransformToVisual(Root).TransformPoint(default);
        var image = new Image
        {
            Width = SizeSlider.Value, Height = SizeSlider.Value,
            Source = source
        };
        Canvas.SetLeft(image, from.X);
        Canvas.SetTop(image, from.Y);
        Flights.Children.Add(image);
        Motion.Travel(image, to.X + 8 - from.X, to.Y + 8 - from.Y, outbound: true);
        await Task.Delay(260);
        Flights.Children.Remove(image);
    }
}
