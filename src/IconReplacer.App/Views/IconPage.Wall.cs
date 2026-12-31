using IconReplacer.AppModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace IconReplacer.App.Views;

public sealed partial class IconPage
{
    private sealed record Section(CollectionItem Row, Grid Heading, double Top, double Bottom);
    private sealed record Slot(IconTile Tile, Rect Bounds);
    private sealed record Cell(Button Button, Image Picture, TextBlock Label)
    {
        public int Trip { get; set; }
    }

    private readonly List<Section> _sections = [];
    private readonly List<Slot> _slots = [];
    private readonly Dictionary<string, FrameworkElement> _decorations = [];
    private readonly Dictionary<string, Cell> _cells = new(StringComparer.OrdinalIgnoreCase);
    private int _columns;
    private int _cursor;
    private int _anchor;
    private bool _layingOut;

    private void Wall_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Model.Manages && _sections.Count > 0 && Math.Abs(Wall.Width - e.NewSize.Width) < 0.5)
        {
            UpdateViewport(relayout: false);
            return;
        }
        LayOutWall();
    }

    private static async void RaiseDuringMove(Cell cell)
    {
        if (!Motion.Enabled)
        {
            return;
        }
        var trip = ++cell.Trip;
        Canvas.SetZIndex(cell.Button, 3);
        await Task.Delay(240);
        if (trip == cell.Trip)
        {
            Canvas.SetZIndex(cell.Button, 1);
        }
    }

    private void RefreshWall()
    {
        if (Wall is null)
        {
            return;
        }

        if (!Model.Manages)
        {
            foreach (var cell in _cells.Values)
            {
                Wall.Children.Remove(cell.Button);
            }

            _cells.Clear();
            ClearSections();
            return;
        }

        var cursor = _cursor;
        var focused = _cells.FirstOrDefault(pair => pair.Value.Button.FocusState != FocusState.Unfocused).Key;
        var retained = Model.Tiles.Select(tile => tile.Icon).OfType<ShelfIcon>().ToHashSet();
        if (Model.Selection.Any(icon => !retained.Contains(icon)))
        {
            Model.Selection = Model.Selection.Where(retained.Contains).ToArray();
        }

        if (Model.PreviousSources is { } previous)
        {
            var paths = Model.Tiles.Select(tile => tile.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (Model.Moves is { } moves)
            {
                foreach (var (source, destination) in moves)
                {
                    Reuse(source, destination);
                }
            }
            foreach (var (copy, source) in previous)
            {
                Reuse(source, copy);
            }
            foreach (var (copy, source) in Model.ImportedSources)
            {
                Reuse(copy, source);
            }

            void Reuse(string oldId, string newId)
            {
                if (!paths.Contains(oldId) && paths.Contains(newId) && !_cells.ContainsKey(newId)
                    && _cells.Remove(oldId, out var cell))
                {
                    _cells.Add(newId, cell);
                    RaiseDuringMove(cell);
                    AutomationProperties.SetAutomationId(cell.Button, "Icon-" + newId);
                    if (focused == oldId)
                    {
                        focused = newId;
                    }
                }
            }
        }

        LayOutWall();
        if (focused is not null)
        {
            var index = _slots.FindIndex(slot => slot.Tile.Id == focused);
            if (Model.Moves is { Count: > 0 })
            {
                FocusAfterMove(index, cursor);
            }
            else
            {
                FocusWall(index >= 0 ? index : cursor);
            }
        }
    }

    private void ClearSections()
    {
        foreach (var element in _decorations.Values)
        {
            Wall.Children.Remove(element);
        }

        _decorations.Clear();
        _sections.Clear();
        _slots.Clear();
    }

    // Only rows near the viewport need image controls. The geometry of every row is known
    // even before the first thumbnail arrives, so jumping to an offscreen section is exact.
    private void LayOutWall()
    {
        if (_layingOut || !Model.Manages || WallViewport.ActualWidth <= 20)
        {
            return;
        }

        _layingOut = true;
        try
        {
            var origins = _decorations.ToDictionary(pair => pair.Key, pair => Canvas.GetTop(pair.Value));
            ClearSections();
            Wall.Width = WallViewport.ActualWidth;
            var width = Wall.Width - 20;
            var size = SizeSlider.Value;
            var step = size + 42;
            _columns = Math.Max(1, (int)((width + 4) / (size + (LayoutWidth < WideLayout ? 24 : 40))));
            var pitch = (width + 4) / _columns;
            double top = 0;
            foreach (var section in Model.Sections)
            {
                var row = section.Collection;
                var heading = Heading(row);
                Place("heading:" + row.Key, heading, 8, top, width, 40);
                Canvas.SetZIndex(heading, 2);
                var y = top + 40;
                if (row.Key == CollectionItem.Duplicates)
                {
                    foreach (var group in Model.DuplicateGroups)
                    {
                        var line = DuplicateLine(group, width);
                        line.Measure(new Size(width, double.PositiveInfinity));
                        var height = Math.Max(56, line.DesiredSize.Height);
                        Place("duplicate:" + group[0].FullPath, line, 8, y, width, height);
                        y += height;
                    }
                }
                else if (section.Tiles.Count == 0)
                {
                    var hole = new Border
                    {
                        Background = FieldTone.Background,
                        CornerRadius = new CornerRadius(10),
                        Child = new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                            Spacing = 8,
                            Children =
                            {
                                new FontIcon { Glyph = "\uE896", FontSize = 16, Foreground = NoMatches.Foreground },
                                new TextBlock { Text = T.EmptyCollection, Foreground = NoMatches.Foreground }
                            }
                        }
                    };
                    Place("empty:" + row.Key, hole, 8, y, width, 88);
                    y += 88;
                }
                else
                {
                    for (var i = 0; i < section.Tiles.Count; i++)
                    {
                        _slots.Add(new Slot(section.Tiles[i], new Rect(
                            8 + i % _columns * pitch, y + i / _columns * step, pitch - 4, step - 4)));
                    }
                    y += Math.Ceiling(section.Tiles.Count / (double)_columns) * step - 4;
                }

                _sections.Add(new Section(row, heading, top, y + 20));
                top = y + 20;
            }
            Wall.Height = top + 76;
            UpdateViewport(relayout: true);
            foreach (var (key, element) in _decorations)
            {
                if (origins.TryGetValue(key, out var y))
                {
                    Motion.Travel(element, 0, y - Canvas.GetTop(element));
                }
            }
        }
        finally
        {
            _layingOut = false;
        }
    }

    private void Place(string key, FrameworkElement element, double x, double y, double width, double height)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        element.Width = width;
        element.Height = height;
        _decorations.Add(key, element);
        Wall.Children.Add(element);
    }

    private Grid Heading(CollectionItem row)
    {
        var header = new Grid
        {
            Background = Background, Padding = new Thickness(8, 0, 0, 0), ColumnSpacing = 8,
            DataContext = row
        };
        AutomationProperties.SetName(header, row.SpokenName);
        var title = new TextBlock
        {
            Text = row.Name, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
        };
        ToolTipService.SetToolTip(title, row.Name);
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.Children.Add(title);
        var count = new TextBlock
        {
            Text = row.CountText, FontSize = 12, Foreground = NoMatches.Foreground, VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(count, 1);
        header.Children.Add(count);
        if (row.Key == CollectionItem.Duplicates)
        {
            var all = ActionButton(T.KeepOne, "KeepOneOfEach", async () =>
                await Model.DeleteAsync(Model.DuplicateGroups.SelectMany(group => group.Skip(1)).ToArray()));
            Grid.SetColumn(all, 2);
            header.Children.Add(all);
        }
        else if (row.Folder is not null)
        {
            var more = new Button
            {
                Style = (Style)Application.Current.Resources["GlyphButtonStyle"],
                Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Left,
                Content = new FontIcon { Glyph = "\uE712", FontSize = 18 }, Opacity = 0
            };
            AutomationProperties.SetName(more, $"{T.CollectionActions}: {row.Name}");
            AutomationProperties.SetAutomationId(more, "CollectionActions-" + row.Key);
            ToolTipService.SetToolTip(more, T.CollectionActions);
            more.Click += (_, _) => CollectionMenu(row, title).ShowAt(more);
            more.GotFocus += (_, _) => more.Opacity = 1;
            more.LostFocus += (_, _) => more.Opacity = 0;
            header.PointerEntered += (_, _) => more.Opacity = 1;
            header.PointerExited += (_, _) => more.Opacity = more.FocusState == FocusState.Unfocused ? 0 : 1;
            Grid.SetColumn(more, 2);
            header.Children.Add(more);
        }
        title.MaxWidth = Math.Max(36, Wall.Width - (row.Key == CollectionItem.Duplicates ? 224 : 116));
        return header;
    }

    private static Button ActionButton(string text, string id, Action action)
    {
        var button = new Button
        {
            Content = text, Height = 32, Padding = new Thickness(12, 0, 12, 0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetAutomationId(button, id);
        AutomationProperties.SetName(button, text);
        button.Click += (_, _) => action();
        return button;
    }

    private Grid DuplicateLine(IReadOnlyList<ShelfIcon> group, double width)
    {
        var first = group[0];
        var grid = new Grid { ColumnSpacing = 12, Padding = new Thickness(8, 6, 8, 6), RowSpacing = 6 };
        var image = new Image { Width = 40, Height = 40, DataContext = new IconTile(first, first.Name, first.FullPath) };
        image.Loaded += Icon_Loaded;
        grid.Children.Add(image);
        var label = new TextBlock
        {
            Text = string.Join(", ", group.Select(T.IconName).Distinct()),
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
        };
        ToolTipService.SetToolTip(label, label.Text);
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var actions = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(line);
        double total = 0;
        foreach (var icon in group)
        {
            var keep = ActionButton(T.KeepIn(T.CollectionName(icon.Collection)), "Keep-" + icon.FullPath,
                async () => await Model.DeleteAsync(group.Where(other => other != icon).ToArray()));
            ToolTipService.SetToolTip(keep, icon.FullPath);
            keep.MaxWidth = Math.Max(40, width - 16);
            keep.Measure(new Size(keep.MaxWidth, 32));
            if (total + keep.DesiredSize.Width > width - 16 && line.Children.Count > 0)
            {
                line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
                actions.Children.Add(line);
                total = 0;
            }
            line.Children.Add(keep);
            total += keep.DesiredSize.Width + 6;
        }

        if (total > width - 170 || actions.Children.Count > 1)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(actions, 1);
            Grid.SetColumnSpan(actions, 3);
        }
        else
        {
            Grid.SetColumn(actions, 2);
        }
        grid.Children.Add(actions);
        return grid;
    }

    private void Wall_ScrollInput(object sender, RoutedEventArgs e) => _jump = null;

    private void Wall_ViewChanged(object? sender, ScrollViewerViewChangedEventArgs args)
    {
        if (Model.Manages)
        {
            UpdateViewport(relayout: false);
        }
    }

    private void UpdateViewport(bool relayout)
    {
        var top = WallViewport.VerticalOffset;
        var bottom = top + WallViewport.ActualHeight;
        var scale = XamlRoot?.RasterizationScale ?? 1;
        foreach (var section in _sections)
        {
            // Cover the fractional pixel between a pinned heading and the scroll clip.
            var y = Math.Clamp(top, section.Top, section.Bottom - 40);
            Canvas.SetTop(section.Heading, y > section.Top ? (Math.Floor(y * scale) - 1) / scale : y);
        }

        var current = _sections.LastOrDefault(section => section.Top <= top + 1);
        if (_jump is not null && bottom >= Wall.Height - 2)
        {
            current = _sections.Find(section => section.Row.Key == _jump &&
                section.Bottom > top && section.Top < bottom) ?? current;
        }
        if (current is not null && Model.Collection != current.Row)
        {
            Model.Collection = current.Row;
        }

        var visible = _slots.Where(slot => slot.Bounds.Bottom >= top - 128 && slot.Bounds.Y <= bottom + 128).ToArray();
        var visibleKeys = visible.Select(slot => slot.Tile.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, cell) in _cells.ToArray())
        {
            if (visibleKeys.Contains(key))
            {
                continue;
            }
            if (!relayout && cell.Button.FocusState != FocusState.Unfocused)
            {
                continue;
            }
            _cells.Remove(key);
            if (relayout && cell.Button.IsLoaded && !_slots.Any(slot => slot.Tile.Id == key))
            {
                Retire(cell);
            }
            else
            {
                Wall.Children.Remove(cell.Button);
            }
        }

        var stagger = 0;
        foreach (var slot in visible)
        {
            var tile = slot.Tile;
            var rect = slot.Bounds;
            if (!_cells.TryGetValue(tile.Id, out var cell))
            {
                _cells[tile.Id] = cell = CreateCell(tile);
                Wall.Children.Add(cell.Button);
                if (relayout)
                {
                    Motion.Enter(cell.Button, delay: Math.Min(stagger++, 30) * 8);
                }
            }
            else if (relayout)
            {
                Motion.Travel(cell.Button, Canvas.GetLeft(cell.Button) - rect.X, Canvas.GetTop(cell.Button) - rect.Y);
            }
            else
            {
                continue;
            }
            cell.Button.DataContext = tile;
            cell.Button.Width = rect.Width;
            cell.Button.Height = rect.Height;
            Canvas.SetLeft(cell.Button, rect.X);
            Canvas.SetTop(cell.Button, rect.Y);
            cell.Picture.DataContext = tile;
            cell.Picture.Width = cell.Picture.Height = SizeSlider.Value;
            if (cell.Picture.IsLoaded)
            {
                _ = LoadIconAsync(cell.Picture);
            }
            cell.Label.Text = tile.Name;
            cell.Label.Width = Math.Max(1, rect.Width - 12);
            ToolTipService.SetToolTip(cell.Button, tile.Icon!.IsDamaged ? tile.Path : tile.Name);
            Paint(cell, false);
        }
    }

    private Cell CreateCell(IconTile tile)
    {
        var image = new Image { Stretch = Stretch.Uniform };
        image.Loaded += Icon_Loaded;
        var label = new TextBlock
        {
            TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
            FontSize = 12, Height = 16
        };
        var art = new Grid { Children = { image } };
        if (tile.Icon!.IsDamaged)
        {
            art.Children.Add(new FontIcon { Glyph = "\uE7BA", FontSize = 32, Foreground = WarningTone.Foreground });
        }
        var button = new Button
        {
            Style = (Style)Resources["LibraryButton"],
            Content = new StackPanel { Spacing = 6, Children = { art, label } },
            CanDrag = !tile.Icon.IsDamaged, DataContext = tile
        };
        Canvas.SetZIndex(button, 1);
        var cell = new Cell(button, image, label);
        AutomationProperties.SetAutomationId(button, "Icon-" + tile.Id);
        button.PointerEntered += Tile_PointerEntered;
        button.PointerEntered += (_, _) => Paint(cell, true);
        button.PointerExited += IconGrid_PointerExited;
        button.PointerExited += (_, _) => Paint(cell, false);
        button.AddHandler(PointerPressedEvent, new PointerEventHandler((_, e) =>
            _touch = e.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Touch), true);
        button.Click += Cell_Click;
        button.DoubleTapped += (_, e) =>
        {
            if (Organizes && Model.SelectionIsSound)
            {
                Use_Click(button, e);
            }
        };
        button.GotFocus += (_, _) =>
        {
            _cursor = _slots.FindIndex(slot => slot.Tile.Id == ((IconTile)button.DataContext).Id);
            if (button.FocusState == FocusState.Keyboard)
            {
                _ = PeekAsync((IconTile)button.DataContext);
            }
        };
        button.ContextRequested += Cell_ContextRequested;
        button.DragStarting += Cell_DragStarting;
        button.DropCompleted += (_, _) => ClearDrag();
        return cell;
    }

    private void Paint(Cell cell, bool hover)
    {
        var tile = (IconTile)cell.Button.DataContext;
        var selected = Model.Selection.Contains(tile.Icon!);
        cell.Button.Background = selected ? DropMark.Background : hover ? FieldTone.Background : Wall.Background;
        cell.Label.Foreground = selected ? SelectedInk.Foreground : hover ? Foreground : NoMatches.Foreground;
        AutomationProperties.SetName(cell.Button, tile.Name);
    }

    private async void Retire(Cell cell)
    {
        cell.Button.IsHitTestVisible = false;
        cell.Button.IsTabStop = false;
        await Motion.LeaveAsync(cell.Button);
        Wall.Children.Remove(cell.Button);
    }
}
