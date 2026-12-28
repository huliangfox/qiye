using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Qiye
{
    internal sealed partial class Desk
    {
        private const string DragKey = "QiyeFolder";
        private Point dragPoint;
        private Favorite dragCandidate;

        // 6 curated Aurora jewel palettes: { lightBg, lightFront, lightBack, darkBg, darkFront, darkBack }
        private static readonly string[][] CardTones = new[] {
            new[] { "#E7F0FF", "#2563EB", "#93B7FA", "#1B2A4A", "#60A5FA", "#3B66A8" }, // Sapphire
            new[] { "#EEEBFF", "#6366F1", "#A5B4FC", "#262148", "#818CF8", "#4E52A8" }, // Indigo
            new[] { "#DFF6F2", "#0D9488", "#5EEAD4", "#123233", "#2DD4BF", "#1E746C" }, // Aurora Teal
            new[] { "#E0F2FE", "#0284C7", "#7DD3FC", "#132D42", "#38BDF8", "#236B94" }, // Sky Cyan
            new[] { "#FEF2D8", "#D97706", "#FCD34D", "#3B2B15", "#FBBF24", "#9A6B1D" }, // Warm Amber
            new[] { "#FCE7F3", "#DB2777", "#F9A8D4", "#3B1C31", "#F472B6", "#9A3A6D" }  // Rose Berry
        };

        private static int ToneIndex(string path)
        {
            if (String.IsNullOrEmpty(path)) return 0;
            uint h = 2166136261u;
            string s = path.ToUpperInvariant();
            for (int i = 0; i < s.Length; i++) h = (h ^ s[i]) * 16777619u;
            return (int)(h % (uint)CardTones.Length);
        }

        private static string DriveTag(string path)
        {
            if (String.IsNullOrEmpty(path)) return "";
            if (path.StartsWith(@"\\")) return "NET";
            if (path.Length >= 2 && path[1] == ':') return path.Substring(0, 2).ToUpperInvariant();
            return "";
        }

        private UIElement FolderBadge(string path, double boxSize, double iconSize, double radius)
        {
            var t = CardTones[ToneIndex(path)];
            int offset = darkTheme ? 3 : 0;
            var badge = new Border {
                Width = boxSize, Height = boxSize,
                CornerRadius = new CornerRadius(radius),
                Background = ColorOf(t[offset]),
                VerticalAlignment = VerticalAlignment.Center
            };
            badge.Child = FolderVector(iconSize, ColorOf(t[offset + 1]), ColorOf(t[offset + 2]));
            return badge;
        }

        private void RenderFavorites()
        {
            RenderCards();
            strip.Children.Clear();
            foreach (var f in Library.Items)
            {
                var t = CardTones[ToneIndex(f.path)];
                int offset = darkTheme ? 3 : 0;
                var line = new StackPanel { Orientation=Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center };
                var glyph = FolderVector(14, ColorOf(t[offset + 1]), ColorOf(t[offset + 2]));
                if (glyph is FrameworkElement) ((FrameworkElement)glyph).Margin = new Thickness(0,0,6,0);
                line.Children.Add(glyph);
                var label = Label(f.name, 12, Ink);
                label.MaxWidth = 152;
                label.FontWeight = FontWeights.Medium;
                line.Children.Add(label);
                var b = Make("Chip", line, delegate { Use(f); }, f.name + "\n" + f.path);
                BindDrag(b, f);
                strip.Children.Add(b);
            }
            var add = Make("Glyph", "\uE710", delegate { Edit(null,null); }, I18n.T("home.add"));
            add.Width = 29;
            add.Height = 29;
            add.Margin = new Thickness(0,0,0,5);
            strip.Children.Add(add);
            UpdateAddress();
            RenderTabs();
        }

        private void Use(Favorite f)
        {
            if (!Directory.Exists(f.path))
            {
                if (MessageBox.Show(Window,I18n.F("dlg.missingFavPrompt",f.path),
                    f.name,MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes) Edit(f,null);
                return;
            }
            if (Compact || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) OpenExternal(f.path);
            else Open(f.path);
        }
        private void SizeCards()
        {
            double width = cards.ActualWidth;
            if (width <= 0) return;
            int columns = width < 500 ? 1 : width < 820 ? 2 : width < 1340 ? 3 : 4;
            cards.ItemWidth = Math.Floor(width / columns);
        }
        private void RenderCards()
        {
            cards.Children.Clear();
            string[] keywords = search.Text.Split(new[] {' '},StringSplitOptions.RemoveEmptyEntries);
            foreach (var f in Library.Items)
            {
                string full = f.name+" "+f.path;
                if (keywords.Any(term=>full.IndexOf(term,StringComparison.OrdinalIgnoreCase)<0)) continue;
                var panel = new DockPanel { Margin=new Thickness(14,0,40,0), LastChildFill=true };
                var badge = (FrameworkElement)FolderBadge(f.path, 42, 22, 11);
                badge.Margin = new Thickness(0,0,13,0);
                DockPanel.SetDock(badge, Dock.Left);
                panel.Children.Add(badge);

                var text = new StackPanel { VerticalAlignment=VerticalAlignment.Center };
                var titleRow = new DockPanel { LastChildFill=true };
                string drive = DriveTag(f.path);
                if (!String.IsNullOrEmpty(drive))
                {
                    var pill = new Border {
                        Background = (Brush)Window.Resources["ChipBg"],
                        CornerRadius = new CornerRadius(5),
                        Padding = new Thickness(5,1,5,1),
                        Margin = new Thickness(7,0,0,0),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    pill.Child = new TextBlock { Text=drive, FontSize=10.5, FontWeight=FontWeights.SemiBold, Foreground=Muted };
                    DockPanel.SetDock(pill, Dock.Right);
                    titleRow.Children.Add(pill);
                }
                var title = Label(f.name, 14.5, Ink);
                title.FontWeight = FontWeights.SemiBold;
                titleRow.Children.Add(title);
                text.Children.Add(titleRow);

                var line = Label(f.path, 11.5, Muted);
                line.Margin = new Thickness(0,4,0,0);
                text.Children.Add(line);
                panel.Children.Add(text);

                var b = Make("Card", panel, delegate { Use(f); }, f.name + "\n" + f.path);
                BindDrag(b, f);

                var cell = new Grid { Tag=f, Height=78, Margin=new Thickness(6,6,6,6) };
                cell.Children.Add(b);

                var quickBar = new StackPanel {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0,0,8,0)
                };
                var favCopy = f;
                var termQuick = new Button {
                    Style = (Style)Window.Resources["Glyph"], Content = "\uE756",
                    Width = 26, Height = 26, FontSize = 11.5, Foreground = Muted,
                    ToolTip = I18n.T("menu.openTerminal"), IsTabStop = false, Visibility = Visibility.Collapsed
                };
                termQuick.Click += delegate { Guard(delegate { OpenTerminal(favCopy.path); }); };
                var more = new Button {
                    Style = (Style)Window.Resources["Glyph"], Content = "\uE712",
                    Width = 26, Height = 26, FontSize = 13, Foreground = Muted, Opacity = 0.55,
                    ToolTip = I18n.T("menu.manageFavTip"), IsTabStop = false
                };
                more.Click += delegate { Popup(more, Actions(favCopy)); };
                quickBar.Children.Add(termQuick);
                quickBar.Children.Add(more);
                cell.MouseEnter += delegate { termQuick.Visibility = Visibility.Visible; more.Opacity = 1.0; panel.Margin = new Thickness(14,0,66,0); };
                cell.MouseLeave += delegate { termQuick.Visibility = Visibility.Collapsed; more.Opacity = 0.55; panel.Margin = new Thickness(14,0,40,0); };
                cell.Children.Add(quickBar);
                cards.Children.Add(cell);
            }
            int count = cards.Children.Count;
            Get<TextBlock>("Count").Text = keywords.Length==0 ? count.ToString() : count+" / "+Library.Items.Count;
            Get<TextBlock>("Empty").Text = keywords.Length==0 ? I18n.T("home.empty") : I18n.T("home.noMatch");
            Show("Empty", count==0);
            SizeCards();
        }

        private ContextMenu Actions(Favorite f)
        {
            var menu=Menu();
            MenuItem(menu,I18n.T("menu.openInApp"),delegate { Guard(delegate {
                if (Compact) ToggleCompact();
                Open(f.path);
            }); });
            MenuItem(menu,I18n.T("menu.openExternal"),delegate { Guard(delegate { OpenExternal(f.path); }); });
            MenuItem(menu,I18n.T("menu.openTerminal"),delegate { Guard(delegate { OpenTerminal(f.path); }); });
            MenuItem(menu,I18n.T("menu.copyPath"),delegate { Guard(delegate { CopyPath(f.path); }); });
            menu.Items.Add(new Separator());
            MenuItem(menu,I18n.T("menu.editNamePath"),delegate { Guard(delegate { Edit(f,null); }); });
            if (Library.Items.IndexOf(f)>0)
                MenuItem(menu,I18n.T("menu.moveTop"),delegate { Guard(delegate { Move(f,0); }); });
            MenuItem(menu,I18n.T("menu.removeFavorite"),delegate { Guard(delegate { Remove(f); }); });
            return menu;
        }
        private void BindDrag(Button b, Favorite f)
        {
            b.Tag=f;
            b.ContextMenu=Menu();
            b.ContextMenuOpening+=delegate { b.ContextMenu=Actions(f); };
            b.PreviewMouseDown+=delegate(object s,MouseButtonEventArgs e) {
                if (e.ChangedButton!=MouseButton.Middle) return;
                e.Handled=true;
                Guard(delegate {
                    if (!Directory.Exists(f.path)) { Use(f); return; }
                    if (Compact) OpenExternal(f.path);
                    else Select(Insert(f.path, Pages.Count));
                });
            };
            b.PreviewMouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e) {
                dragCandidate=f;
                dragPoint=e.GetPosition(Window);
            };
            b.PreviewMouseLeftButtonUp+=delegate { dragCandidate=null; };
            b.PreviewMouseMove+=delegate(object s,MouseEventArgs e) {
                if (dragCandidate!=f || e.LeftButton!=MouseButtonState.Pressed || !b.IsMouseCaptured) return;
                var distance=e.GetPosition(Window)-dragPoint;
                if (Math.Abs(distance.X)<SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(distance.Y)<SystemParameters.MinimumVerticalDragDistance) return;
                dragCandidate=null;
                b.ReleaseMouseCapture();
                DragDrop.DoDragDrop(b,new DataObject(DragKey,Library.Items.IndexOf(f)),DragDropEffects.Move);
            };
            b.DragEnter+=delegate(object s,DragEventArgs e) {
                if (e.Data.GetDataPresent(DragKey)) b.Background=Pale;
            };
            b.DragLeave+=delegate { b.ClearValue(Control.BackgroundProperty); };
            b.Drop+=delegate(object s,DragEventArgs e) {
                b.ClearValue(Control.BackgroundProperty);
                if (!e.Data.GetDataPresent(DragKey)) return;
                int from=(int)e.Data.GetData(DragKey);
                Guard(delegate { Move(Library.Items[from],Library.Items.IndexOf(f)); });
                e.Handled=true;
            };
        }
        private void DragOver(object sender,DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DragKey)) e.Effects=DragDropEffects.Move;
            else if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effects=DragDropEffects.Link;
            else e.Effects=DragDropEffects.None;
            e.Handled=true;
        }
        private void Drop(object sender,DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            e.Handled=true;
            Guard(delegate {
                var next=Library.Items.ToList();
                foreach (string file in (string[])e.Data.GetData(DataFormats.FileDrop))
                {
                    if (!Directory.Exists(file)) continue;
                    var path=Library.Normalize(file);
                    if (!next.Any(x=>Library.Same(x.path,path))) next.Add(new Favorite {name=Library.ShortName(path),path=path});
                }
                int count=next.Count-Library.Items.Count;
                if (count>0) Apply(next,I18n.F("status.addedFolders",count));
                else MessageBox.Show(Window,I18n.T("dlg.dragHint"),I18n.T("app.shortName"));
            });
        }

        private void Apply(List<Favorite> next, string message)
        {
            Library.Commit(next);
            RenderFavorites();
            Status(message);
        }
        internal void Move(Favorite item,int destination)
        {
            var next=Library.Items.ToList();
            if (next.IndexOf(item)==destination || !next.Remove(item)) return;
            next.Insert(destination,item);
            Apply(next,I18n.T("status.orderSaved"));
        }
        private void Remove(Favorite item)
        {
            if (MessageBox.Show(Window,I18n.F("dlg.removePrompt",item.name),
                I18n.T("dlg.removeTitle"),MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK) return;
            var next=Library.Items.ToList();
            next.Remove(item);
            Apply(next,I18n.T("status.removed"));
        }
        private void CurrentFavorite()
        {
            if (Active==null || Active.IsBlank) { Edit(null,null); return; }
            var f=Library.Find(Active.Current);
            Edit(f,Active.Current);
        }

        private Border InputWrap(TextBox tb)
        {
            tb.Height = 36;
            tb.Padding = new Thickness(10,0,10,0);
            tb.FontSize = 13.5;
            tb.Foreground = Ink;
            var border = new Border {
                Background = PanelBg,
                BorderBrush = CardBorder,
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(9),
                Child = tb
            };
            tb.GotKeyboardFocus += delegate { border.BorderBrush = (Brush)Window.Resources["AccentBorder"]; };
            tb.LostKeyboardFocus += delegate { border.BorderBrush = CardBorder; };
            return border;
        }
        private void Edit(Favorite current,string initial)
        {
            var editor=new Window {
                Title = current==null ? I18n.T("dlg.addTitle") : I18n.T("dlg.editTitle"),
                Width = 530, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, Owner = Window,
                WindowStartupLocation = Compact ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
                FontFamily = Window.FontFamily, FontSize = 14,
                Background = (Brush)Window.Resources["ShellBg"], Foreground = Ink, Icon = Window.Icon
            };
            editor.Resources = Window.Resources;
            editor.SourceInitialized += delegate { ApplyDwm(editor, darkTheme); };
            var stack=new StackPanel { Margin=new Thickness(24,22,24,22) };
            editor.Content=stack;
            var editPath=new TextBox();
            var editName=new TextBox();
            editPath.Text=current==null ? initial ?? "" : current.path;
            editName.Text=current==null ? (initial==null ? "" : Library.ShortName(initial)) : current.name;
            stack.Children.Add(Label(I18n.T("dlg.folderPath"), 12.5, Muted));
            var row=new DockPanel { Margin=new Thickness(0,7,0,16) };
            var pick=Make("Quiet", I18n.T("dlg.browse"), delegate {
                using (var picker=new System.Windows.Forms.FolderBrowserDialog())
                {
                    picker.Description=I18n.T("dlg.browseDesc");
                    picker.ShowNewFolderButton=false;
                    if (Directory.Exists(editPath.Text)) picker.SelectedPath=editPath.Text;
                    if (picker.ShowDialog(new HandleOwner(editor))==System.Windows.Forms.DialogResult.OK)
                    {
                        if (String.IsNullOrWhiteSpace(editName.Text) || editName.Text==Library.ShortName(editPath.Text))
                            editName.Text=Library.ShortName(picker.SelectedPath);
                        editPath.Text=picker.SelectedPath;
                    }
                }
            }, I18n.T("dlg.browseTip"));
            pick.Background = SubtleBg;
            pick.Margin = new Thickness(8,0,0,0);
            pick.MinWidth = 86;
            pick.Height = 38;
            DockPanel.SetDock(pick, Dock.Right);
            row.Children.Add(pick);
            row.Children.Add(InputWrap(editPath));
            stack.Children.Add(row);
            stack.Children.Add(Label(I18n.T("dlg.favName"), 12.5, Muted));
            var nameWrap = InputWrap(editName);
            nameWrap.Margin = new Thickness(0,7,0,0);
            stack.Children.Add(nameWrap);
            var warning=Label("", 12, ColorOf("#EF4444"));
            warning.Margin=new Thickness(0,8,0,8);
            warning.Height=19;
            stack.Children.Add(warning);
            var controls=new StackPanel { Orientation=Orientation.Horizontal, HorizontalAlignment=HorizontalAlignment.Right };
            var cancel=Make("Quiet", I18n.T("dlg.cancel"), delegate { editor.DialogResult=false; }, null);
            cancel.IsCancel=true;
            cancel.MinWidth=80;
            cancel.Height=36;
            controls.Children.Add(cancel);
            var save=Make("Primary", I18n.T("dlg.save"), delegate {
                try
                {
                    var path=Library.Normalize(editPath.Text);
                    if (current==null || !Library.Same(current.path,path)) CheckFolder(path);
                    var duplicate=Library.Find(path);
                    if (duplicate!=null && duplicate!=current)
                        throw new InvalidOperationException(I18n.F("dlg.duplicateFav",duplicate.name));
                    var name=String.IsNullOrWhiteSpace(editName.Text) ? Library.ShortName(path) : editName.Text.Trim();
                    var updated=new Favorite {name=name,path=path};
                    var next=Library.Items.ToList();
                    if (current==null) next.Add(updated);
                    else next[next.IndexOf(current)]=updated;
                    Apply(next, I18n.F("status.saved",name));
                    search.Clear();
                    editor.DialogResult=true;
                }
                catch (Exception ex) { warning.Text=ex.Message; }
            }, null);
            save.IsDefault=true;
            save.MinWidth=96;
            save.Height=36;
            save.Margin=new Thickness(10,0,0,0);
            controls.Children.Add(save);
            stack.Children.Add(controls);
            editor.Loaded+=delegate {
                var field=String.IsNullOrEmpty(editPath.Text)?editPath:editName;
                field.Focus();
                field.SelectAll();
            };
            editor.ShowDialog();
        }
        private sealed class HandleOwner : System.Windows.Forms.IWin32Window
        {
            public IntPtr Handle { get; private set; }
            public HandleOwner(Window owner) { Handle=new System.Windows.Interop.WindowInteropHelper(owner).Handle; }
        }
    }
}
